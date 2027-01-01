using System.Security.Cryptography;
using System.Text;
using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>Candidate wrapper for a globally stalled fixed pipeline.</summary>
public sealed record ElasticPipelineCandidate(string WrapperSystemVerilog, string CoreRtlSha256,
    string CoreHwirDigest, string WrapperSha256, Guid Invocation, string RequestSha256,
    string SnapshotSha256, string CoreHwirSha256)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public ElasticHandshakePlan? HandshakePlan { get; internal init; }
}

/// <summary>One field of an output tuple and its registered destination.</summary>
public sealed record ElasticBufferField(string Port, HwBitVectorType Type, string Input, string Output);

/// <summary>A tuple slot. Ready is combinational, Full is registered, and reset dominates ready.</summary>
public sealed record ElasticBufferSlot(int Index, string Full, string Ready, string InputValid,
    string DownstreamReady, string Clock, string Reset, ImmutableArray<ElasticBufferField> Fields);
/// <summary>Physical contract for the supported globally enabled pipeline.</summary>
public sealed class ElasticHandshakePlan
{
    internal ElasticHandshakePlan(Guid invocation, string request, string snapshot, string hwir,
        string canonicalHwir, string rtl, string module, string wrapper, string enable,
        string reset, ImmutableArray<string> validStages, ImmutableArray<HwPortContract> ports)
    {
        Invocation = invocation;
        RequestSha256 = request;
        SnapshotSha256 = snapshot;
        HwirSha256 = hwir;
        CanonicalHwirDigest = canonicalHwir;
        RtlSha256 = rtl;
        CoreModule = module;
        WrapperModule = wrapper;
        EnablePort = enable;
        ResetPort = reset;
        ValidStages = validStages;
        Ports = ports;
    }

    public Guid Invocation { get; }
    public string RequestSha256 { get; }
    public string SnapshotSha256 { get; }
    public string HwirSha256 { get; }
    public string CanonicalHwirDigest { get; }
    public string RtlSha256 { get; }
    public string CoreModule { get; }
    public string WrapperModule { get; }
    public string EnablePort { get; }
    public string ResetPort { get; }
    public ImmutableArray<HwPortContract> Ports { get; }

    /// <summary>Input-to-output registered tuple slots following the globally stalled core.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public ImmutableArray<ElasticBufferSlot> BufferTopology { get; internal init; } = [];

    /// <summary>Canonical SDK sidecar for this exact emission. Structural counts
    /// describe the output wrapper and do not assert measured latency or II.</summary>
    public byte[] EncodeCheckpoint() => EncodeCheckpointForInvocation(Invocation);

    /// <summary>Checks an earlier invocation's exact descriptive sidecar against this plan.</summary>
    public bool MatchesCheckpoint(Guid invocation, ReadOnlySpan<byte> bytes) =>
        invocation != Guid.Empty && bytes.SequenceEqual(EncodeCheckpointForInvocation(invocation));

    internal byte[] EncodeCheckpointForInvocation(Guid invocation) => System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
    {
        schema = "circuitweave.fixed-pipeline-elastic/v1",
        architectureSha256 = ArchitectureSha256,
        invocation = invocation.ToString("D"), requestSha256 = RequestSha256, snapshotSha256 = SnapshotSha256,
        coreHwirSha256 = HwirSha256, canonicalHwirDigest = CanonicalHwirDigest,
        coreRtlSha256 = RtlSha256, wrapperSha256 = WrapperSha256,
        coreModule = CoreModule, wrapperModule = WrapperModule, enablePort = EnablePort, resetPort = ResetPort,
        validStages = ValidStages, ports = Ports, outputStages = OutputStages,
        outputRegisterBits = OutputRegisterBits, unstalledEdges = LatencyEnabledEdges, maximumInflight = MaximumInflight
    });

    public required string WrapperSha256 { get; init; }
    /// <summary>Number of independently stalled result tuple registers after the core.</summary>
    public int OutputStages { get; internal init; }
    // The architecture key excludes the run, request transport and emitted bytes.
    // The persisted record below binds both emissions and the exact invocation.
    public string ArchitectureSha256 => CompilerStageGraph.Hash("fixed-pipeline-elastic/v1", new
    {
        CanonicalHwirDigest, CoreModule, WrapperModule, EnablePort, ResetPort, ValidStages, Ports, OutputStages
    });

    public long OutputRegisterBits => checked(OutputStages * Ports
        .Where(p => p.Direction == HwPortDirection.Output && p.Name != "in_ready")
        .Sum(p => (long)p.Type.Width));

    /// <summary>Compare independently captured ready/valid edges and tuple expectations with this issued wrapper.</summary>
    public ElasticTransferReplayResult ReplayTransfers(ElasticTransferInputs input, CancellationToken token = default) =>
        ElasticTransferReplay.Replay(this, input, token);

    /// <summary>Replay transfers and derive post-edge handshake and valid payload from occupancy.</summary>
    public ElasticTransferReplayWithPostEdges ReplayTransfersWithPostEdges(ElasticTransferInputs input,
        CancellationToken token = default) => ElasticTransferReplay.ReplayWithPostEdges(this, input, token);

    public bool RegisteredOutput => OutputStages != 0;
    public int LatencyEnabledEdges => ValidStages.Length + OutputStages;
    public int MaximumInflight => LatencyEnabledEdges;
    /// <summary>Register identifiers in input-to-output order.</summary>
    public ImmutableArray<string> ValidStages { get; }
}

internal static class FixedPipelineElastic
{
    /// <summary>Wrap the exact RTL emitted by the supplied trusted backend for this validated design.
    /// All stages advance together. The caller owns storage and publication of both RTL files.</summary>
    internal static ElasticPipelineCandidate Wrap<T>(CompilationResult<T> compilation,
        string request, string snapshot, string wrapperModule, Func<HwValidatedDesign, string> emitCore,
        CancellationToken token = default, int outputStages = 0)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        token.ThrowIfCancellationRequested();
        if (outputStages is < 0 or > 16) throw new ArgumentOutOfRangeException(nameof(outputStages));
        ClockedCandidate candidate;
        HwValidatedDesign design;
        if (compilation.Profile is HardwareVariantResult { StopAfter: CompilerStep.Rtl } stopped)
        {
            compilation.RequireStageStop(CompilerStep.Rtl, request, snapshot, false);
            design = compilation.RequireCandidateDesign(_ => stopped.Candidate);
            candidate = stopped.Candidate
                ?? throw new InvalidDataException("Missing RTL stage candidate.");
        }
        else
            (candidate, design) = compilation.OpenClockedPublication(request, snapshot);
        if (candidate.CopyRtl() is not { Length: > 0 } bytes || candidate.RtlSha256 is not { } coreRtlSha256)
            throw new InvalidDataException("Elastic lowering requires a complete emitted pipeline candidate.");
        ReadOnlySpan<byte> coreRtl = bytes;
        ArgumentNullException.ThrowIfNull(emitCore);
        token.ThrowIfCancellationRequested();
        HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(design.Design, token);
        if (!validation.Accepted || validation.Validated?.CanonicalDigest != design.CanonicalDigest ||
            design.Design.Toolchain.HardwareLanguageProfile != HwClockedProfiles.FixedPipeline ||
            design.Design.Modules.Count != 1)
            throw new InvalidDataException("Expected an unchanged validated fixed pipeline.");
        HwModule module = design.Design.Modules[0];
        static bool Identifier(string? s) => !string.IsNullOrEmpty(s) &&
            (char.IsAsciiLetter(s[0]) || s[0] == '_') &&
            s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        if (!Identifier(wrapperModule) || !Identifier(module.Name) || wrapperModule == module.Name ||
            module.Ports.Any(p => !Identifier(p.Name)) ||
            module.Ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != module.Ports.Count)
            throw new InvalidDataException("Invalid wrapper or core identifiers.");
        if (validation.Validated.FixedPipeline is not { } pipeline)
            throw new InvalidDataException("Missing fixed-pipeline control mapping.");
        HwRegisterNode[] registers = module.Nodes.OfType<HwRegisterNode>().ToArray();
        string enable = pipeline.EnablePort;
        Dictionary<string, HwPortContract> port = module.Ports.ToDictionary(p => p.Name, StringComparer.Ordinal);
        if (port.ContainsKey("in_ready") || port.ContainsKey("out_ready") || port.ContainsKey("core_instance") ||
            registers.Any(r => r.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold))
            throw new InvalidDataException("Pipeline handshake conflicts with the global stall contract.");
        // Replacing the external enable is sound only when it is purely
        // control. A payload operand would observe the wrapper's stall logic.
        if (module.Nodes.Any(node => node switch
        {
            HwOperationNode op => op.Operands.Contains(enable),
            HwMuxNode mux => mux.Condition == enable || mux.WhenTrue == enable || mux.WhenFalse == enable,
            HwRomReadNode rom => rom.Address == enable,
            HwRegisterNode register => register.NextValue == enable,
            HwOutputDriveNode drive => drive.Value == enable,
            _ => false
        })) throw new InvalidDataException("Pipeline enable also contributes to payload logic.");
        HwPortContract[] resetPorts = module.Ports.Where(p => p.Kind == HwSignalKind.Reset && p.Direction == HwPortDirection.Input && p.Type.Width == 1).ToArray();
        if (resetPorts is not [var resetPort] || registers.Any(r => r.Reset is null || r.Reset.Signal != resetPort.Name ||
            r.Reset.Kind != HwResetKind.Synchronous || r.Reset.Polarity != HwResetPolarity.ActiveHigh))
            throw new InvalidDataException("Expected a common synchronous active-high reset.");
        string digest = Convert.ToHexStringLower(SHA256.HashData(coreRtl));
        if (!string.Equals(digest, coreRtlSha256, StringComparison.Ordinal))
            throw new InvalidDataException("Core RTL digest mismatch.");
        string emitted = emitCore(validation.Validated!);
        token.ThrowIfCancellationRequested();
        if (!coreRtl.SequenceEqual(Encoding.UTF8.GetBytes(emitted)))
            throw new InvalidDataException("Core RTL differs from the validated backend emission.");

        ImmutableArray<HwPortContract> wrapperPorts = [.. module.Ports.Where(p => p.Name != enable),
                new HwPortContract("out_ready", HwPortDirection.Input, new(1),
                    ClockDomain: port[HwClockedProfiles.ValidOutput].ClockDomain),
                new HwPortContract("in_ready", HwPortDirection.Output, new(1),
                    ClockDomain: port[HwClockedProfiles.ValidInput].ClockDomain)];

        static string Escape(string id) => "\\" + id + " ";
        string Declaration(HwPortContract p) =>
            $"{(p.Direction == HwPortDirection.Input ? "input" : "output")} logic {(p.Type.Signedness == HwSignedness.Signed ? "signed " : "")}{(p.Type.Width == 1 ? "" : $"[{p.Type.Width - 1}:0] ")}{Escape(p.Name)}";
        IEnumerable<string> declarations = wrapperPorts.Select(Declaration);
        string internalEnable = "cw_elastic_enable";
        while (port.ContainsKey(internalEnable)) internalEnable += "_";
        string internalValid = "cw_elastic_valid";
        while (port.ContainsKey(internalValid) || internalValid == internalEnable) internalValid += "_";
        StringBuilder text = new StringBuilder();
        text.AppendLine("// Candidate only. Global stall preserves all pipeline stages.");
        text.AppendLine("// core-rtl-sha256: " + digest);
        text.AppendLine($"module {Escape(wrapperModule)}({string.Join(", ", declarations)});");
        text.AppendLine($"  logic {internalEnable};");
        text.AppendLine($"  logic {internalValid};");
        Dictionary<string, string> wires = new Dictionary<string, string>(StringComparer.Ordinal);
        string outputValid = internalValid, downstream = "out_ready";
        ImmutableArray<ElasticBufferSlot> topology = [];
        if (outputStages != 0)
        {
            if (module.Ports.Where(p => p.Kind == HwSignalKind.Clock && p.Direction == HwPortDirection.Input)
                    .ToArray() is not [var clock] || clock.Type.Width != 1 ||
                registers.Any(r => r.Clock != clock.Name))
                throw new InvalidDataException("A registered elastic output requires one common clock.");
            string prefix = "cw_buffer_";
            while (port.Keys.Any(name => name.StartsWith(prefix, StringComparison.Ordinal))) prefix += "_";
            HwPortContract[] payload = module.Ports.Where(p => p.Direction == HwPortDirection.Output &&
                p.Name != HwClockedProfiles.ValidOutput).ToArray();
            if (payload.Length == 0) throw new InvalidDataException("Missing pipeline payload.");
            string Stage(int index) => index == 0 ? prefix : prefix + "s" + index + "_";
            string Full(int index) => Stage(index) + "full";
            string Ready(int index) => Stage(index) + "ready";
            string Data(int index, int field) => index == outputStages ? Escape(payload[field].Name) : Stage(index) + field;
            ImmutableArray<ElasticBufferSlot>.Builder slots = ImmutableArray.CreateBuilder<ElasticBufferSlot>(outputStages);
            for (int stage = 0; stage < outputStages; stage++)
            {
                token.ThrowIfCancellationRequested();
                slots.Add(new(stage, Full(stage), Ready(stage), stage == 0 ? internalValid : Full(stage - 1),
                    stage + 1 == outputStages ? "out_ready" : Ready(stage + 1), Escape(clock.Name),
                    Escape(resetPort.Name), [.. payload.Select((p, field) =>
                        new ElasticBufferField(p.Name, p.Type, Data(stage, field), Data(stage + 1, field)))]));
            }
            topology = slots.MoveToImmutable();
            downstream = topology[0].Ready;
            outputValid = topology[^1].Full;
            foreach (ElasticBufferSlot slot in topology)
            {
                token.ThrowIfCancellationRequested();
                text.AppendLine($"  logic {slot.Full}, {slot.Ready};");
                if (outputStages == 1)
                    text.AppendLine($"  assign {slot.Ready} = !{slot.Full} || {slot.DownstreamReady};");
                foreach (ElasticBufferField field in slot.Fields)
                {
                    if (slot.Index == 0) wires.Add(field.Port, field.Input);
                    text.AppendLine($"  logic [{field.Type.Width - 1}:0] {field.Input};");
                }
            }
            foreach (ElasticBufferSlot slot in topology)
            {
                token.ThrowIfCancellationRequested();
                if (outputStages > 1) text.AppendLine($"  assign {slot.Ready} = !{slot.Full} || {slot.DownstreamReady};");
                text.AppendLine($"  always_ff @(posedge {slot.Clock}) begin");
                text.AppendLine($"    if ({slot.Reset}) begin");
                text.AppendLine($"      {slot.Full} <= 1'b0;");
                foreach (ElasticBufferField field in slot.Fields)
                    text.AppendLine($"      {field.Output} <= '0;");
                text.AppendLine($"    end else if ({slot.Ready}) begin");
                text.AppendLine($"      {slot.Full} <= {slot.InputValid};");
                text.AppendLine($"      if ({slot.InputValid}) begin");
                foreach (ElasticBufferField field in slot.Fields)
                    text.AppendLine($"        {field.Output} <= {field.Input};");
                text.AppendLine("      end");
                text.AppendLine("    end");
                text.AppendLine("  end");
            }
        }
        text.AppendLine($"  assign {Escape(HwClockedProfiles.ValidOutput)} = {outputValid} && !{Escape(resetPort.Name)};");
        text.AppendLine($"  assign {internalEnable} = !{internalValid} || {downstream};");
        text.AppendLine($"  assign in_ready = {internalEnable} && !{Escape(resetPort.Name)};");
        text.AppendLine($"  {Escape(module.Name)}core_instance (");
        text.AppendLine(string.Join(",\n", module.Ports.Select(p =>
            $"    .{Escape(p.Name)}({(p.Name == enable ? internalEnable : p.Name == HwClockedProfiles.ValidOutput ? internalValid : wires.GetValueOrDefault(p.Name, Escape(p.Name)))})")));
        text.AppendLine("  );");
        text.AppendLine("endmodule");
        string wrapper = text.ToString().ReplaceLineEndings("\n");
        ElasticHandshakePlan plan = new ElasticHandshakePlan(compilation.Invocation, request, snapshot,
            candidate.HwirSha256, design.CanonicalDigest, digest, module.Name, wrapperModule,
            enable, resetPort.Name, pipeline.ValidStages, wrapperPorts)
        {
            OutputStages = outputStages,
            BufferTopology = topology,
            WrapperSha256 = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(wrapper)))
        };
        return new(wrapper, digest, design.CanonicalDigest, plan.WrapperSha256,
            compilation.Invocation, request, snapshot, candidate.HwirSha256) { HandshakePlan = plan };
    }
}
