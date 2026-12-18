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
    public ElasticHandshakePlan? HandshakePlan { get; internal init; }
}

/// <summary>Physical contract for the supported single-flight, globally enabled pipeline.</summary>
public sealed class ElasticHandshakePlan
{
    internal ElasticHandshakePlan(Guid invocation, string request, string snapshot, string hwir,
        string canonicalHwir, string rtl, string module, string wrapper, string enable,
        string reset, ImmutableArray<string> validStages)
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
    /// <summary>Register identifiers in input-to-output order.</summary>
    public ImmutableArray<string> ValidStages { get; }
}

internal static class FixedPipelineElastic
{
    /// <summary>Wrap the exact RTL emitted by the supplied trusted backend for this validated design.
    /// All stages advance together. The caller owns storage and publication of both RTL files.</summary>
    internal static ElasticPipelineCandidate Wrap<T>(CompilationResult<T> compilation,
        string request, string snapshot, string wrapperModule, Func<HwValidatedDesign, string> emitCore,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        token.ThrowIfCancellationRequested();
        var (candidate, design) = compilation.OpenClockedPublication(request, snapshot);
        if (candidate.CopyRtl() is not { Length: > 0 } bytes || candidate.RtlSha256 is not { } coreRtlSha256)
            throw new InvalidDataException("Elastic lowering requires a complete emitted pipeline candidate.");
        ReadOnlySpan<byte> coreRtl = bytes;
        ArgumentNullException.ThrowIfNull(emitCore);
        token.ThrowIfCancellationRequested();
        var validation = new FailClosedHardwareIrValidator().Validate(design.Design, token);
        if (!validation.Accepted || validation.Validated?.CanonicalDigest != design.CanonicalDigest ||
            design.Design.Toolchain.HardwareLanguageProfile != HwClockedProfiles.FixedPipeline ||
            design.Design.Modules.Count != 1)
            throw new InvalidDataException("Expected an unchanged validated fixed pipeline.");
        var module = design.Design.Modules[0];
        static bool Identifier(string? s) => !string.IsNullOrEmpty(s) &&
            (char.IsAsciiLetter(s[0]) || s[0] == '_') &&
            s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        if (!Identifier(wrapperModule) || !Identifier(module.Name) || wrapperModule == module.Name ||
            module.Ports.Any(p => !Identifier(p.Name)) ||
            module.Ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != module.Ports.Count)
            throw new InvalidDataException("Invalid wrapper or core identifiers.");
        var registers = module.Nodes.OfType<HwRegisterNode>().ToArray();
        if (module.Nodes.Any(n => n is not (HwRegisterNode or HwOperationNode or HwMuxNode or
            HwRomReadNode or HwConstantNode or HwOutputDriveNode)))
            throw new InvalidDataException("Elastic lowering does not support additional state or effects.");
        if (registers.Length == 0 || registers[0].Enable is not { } enable ||
            registers.Any(r => r.Enable != enable || r.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold))
            throw new InvalidDataException("Expected a common reset-dominant stage enable.");
        var port = module.Ports.ToDictionary(p => p.Name, StringComparer.Ordinal);
        bool BitInput(string name) => port.TryGetValue(name, out var p) && p.Direction == HwPortDirection.Input &&
            p.Kind == HwSignalKind.Data && p.Type.Width == 1;
        if (!BitInput(enable) || !BitInput(HwClockedProfiles.ValidInput) ||
            !port.TryGetValue(HwClockedProfiles.ValidOutput, out var valid) ||
            valid.Direction != HwPortDirection.Output || valid.Type.Width != 1 ||
            enable == HwClockedProfiles.ValidInput || port.ContainsKey("in_ready") || port.ContainsKey("out_ready") || port.ContainsKey("core_instance"))
            throw new InvalidDataException("Pipeline handshake ports conflict or have invalid types.");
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
        var resetPorts = module.Ports.Where(p => p.Kind == HwSignalKind.Reset && p.Direction == HwPortDirection.Input && p.Type.Width == 1).ToArray();
        if (resetPorts is not [var resetPort] || registers.Any(r => r.Reset is null || r.Reset.Signal != resetPort.Name ||
            r.Reset.Kind != HwResetKind.Synchronous || r.Reset.Polarity != HwResetPolarity.ActiveHigh))
            throw new InvalidDataException("Expected a common synchronous active-high reset.");
        // The global stall protocol requires a reset-cleared valid shift chain
        // controlled by the same enable as every payload stage.
        var validDrives = module.Nodes.OfType<HwOutputDriveNode>()
            .Where(d => d.OutputPort == HwClockedProfiles.ValidOutput).ToArray();
        if (validDrives is not [var validDrive])
            throw new InvalidDataException("Expected one pipeline valid driver.");
        var byId = registers.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var validStages = new Stack<string>();
        string cursor = validDrive.Value;
        while (cursor != HwClockedProfiles.ValidInput)
        {
            if (!visited.Add(cursor) || !byId.TryGetValue(cursor, out var stage) ||
                stage.Type.Width != 1 || stage.Reset?.Value != "0")
                throw new InvalidDataException("Valid must traverse reset-cleared pipeline registers.");
            validStages.Push(stage.Id);
            cursor = stage.NextValue;
        }
        if (visited.Count == 0)
            throw new InvalidDataException("A stalled pipeline requires registered valid state.");
        var digest = Convert.ToHexStringLower(SHA256.HashData(coreRtl));
        if (!string.Equals(digest, coreRtlSha256, StringComparison.Ordinal))
            throw new InvalidDataException("Core RTL digest mismatch.");
        string emitted = emitCore(validation.Validated!);
        token.ThrowIfCancellationRequested();
        if (!coreRtl.SequenceEqual(Encoding.UTF8.GetBytes(emitted)))
            throw new InvalidDataException("Core RTL differs from the validated backend emission.");

        var plan = new ElasticHandshakePlan(compilation.Invocation, request, snapshot,
            candidate.HwirSha256, design.CanonicalDigest, digest, module.Name, wrapperModule,
            enable, resetPort.Name, [.. validStages]);

        var external = module.Ports.Where(p => p.Name != enable).ToArray();
        static string Escape(string id) => "\\" + id + " ";
        string Declaration(HwPortContract p) =>
            $"{(p.Direction == HwPortDirection.Input ? "input" : "output")} logic {(p.Type.Width == 1 ? "" : $"[{p.Type.Width - 1}:0] ")}{Escape(p.Name)}";
        var declarations = external.Select(Declaration).Concat(["input logic out_ready", "output logic in_ready"]);
        string internalEnable = "cw_elastic_enable";
        while (port.ContainsKey(internalEnable)) internalEnable += "_";
        string internalValid = "cw_elastic_valid";
        while (port.ContainsKey(internalValid) || internalValid == internalEnable) internalValid += "_";
        var text = new StringBuilder();
        text.AppendLine("// Candidate only. Global stall preserves all pipeline stages.");
        text.AppendLine("// core-rtl-sha256: " + digest);
        text.AppendLine($"module {Escape(wrapperModule)}({string.Join(", ", declarations.Select(d => d))});");
        text.AppendLine($"  logic {internalEnable};");
        text.AppendLine($"  logic {internalValid};");
        text.AppendLine($"  assign {Escape(HwClockedProfiles.ValidOutput)} = {internalValid} && !{Escape(plan.ResetPort)};");
        text.AppendLine($"  assign {internalEnable} = !{internalValid} || out_ready;");
        text.AppendLine($"  assign in_ready = {internalEnable} && !{Escape(plan.ResetPort)};");
        text.AppendLine($"  {Escape(plan.CoreModule)}core_instance (");
        text.AppendLine(string.Join(",\n", module.Ports.Select(p =>
            $"    .{Escape(p.Name)}({(p.Name == plan.EnablePort ? internalEnable : p.Name == HwClockedProfiles.ValidOutput ? internalValid : Escape(p.Name))})")));
        text.AppendLine("  );");
        text.AppendLine("endmodule");
        string wrapper = text.ToString().ReplaceLineEndings("\n");
        return new(wrapper, digest, design.CanonicalDigest,
            Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(wrapper))),
            compilation.Invocation, request, snapshot, candidate.HwirSha256) { HandshakePlan = plan };
    }
}
