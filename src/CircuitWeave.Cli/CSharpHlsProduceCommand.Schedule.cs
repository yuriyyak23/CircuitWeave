using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

namespace CircuitWeave.Cli;

internal sealed partial class CSharpHlsCompileService
{
    private sealed record AdditionalResult(string RootId, string OutputPort, string ResetBits);
    private sealed record RetainedSchedule(string Schema, string RequestSha256,
        string ModuleName, string ClockPort, string ResetPort, string EnablePort, string OutputResetBits,
        long PeriodPicoseconds, ScheduleOperationTimingBinding[] Timing,
        ScheduleResourceCapacity[] Resources, ScheduleCertificate? Certificate = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        AdditionalResult[]? AdditionalResults = null)
    {
        [JsonIgnore]
        internal HwSequentialClockIntent Clock => new(ModuleName, ClockPort, HwClockEdge.Rising,
            new(ResetPort, HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, OutputResetBits), EnablePort, null);
    }

    private sealed record PreparedSchedule(HwDesign Design, BehavioralScheduleProjectionV1 Projection,
        ScheduleProblemInput Problem, HashSet<string> Names, Dictionary<string,string> Resets,
        IReadOnlyList<CSharpHlsScheduledRootBinding> Roots);

    private static PreparedSchedule PrepareSchedule(List<BehavioralScheduleProjectionResult> sources,
        RetainedSchedule schedule, string selectedRootId)
    {
        var ports = new List<HwPortContract>();
        var nodes = new List<HwNode>();
        var resets = new Dictionary<string,string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var operations = new List<BehavioralScheduleOperationV1>();
        var inputs = new List<string>();
        var returns = new List<string>();
        var rootBindings = new List<CSharpHlsScheduledRootBinding>();
        foreach (var source in sources)
            if (source.Projection is null || source.Candidate is not { Modules: [_] })
                throw new InvalidDataException(source.Refusal ?? "Missing admitted scheduling candidate.");
        var design = sources[0].Candidate!;
        var primary = design.Modules.Single();
        var projection = sources[0].Projection!;
        var rootInputs = sources.Select(source => source.Candidate!.Modules.Single().Ports
            .Where(p => p.Direction == HwPortDirection.Input).ToArray()).ToArray();
        var shared = new Dictionary<string, HwPortContract>(StringComparer.Ordinal);
        foreach (var formals in rootInputs)
        {
            var local = new HashSet<string>(StringComparer.Ordinal);
            foreach (var input in formals)
            {
                if (!local.Add(input.Name) ||
                    shared.TryGetValue(input.Name, out var previous) && previous != input)
                    throw new InvalidDataException("A scheduled input is duplicated or has conflicting port contracts.");
                if (!shared.TryAdd(input.Name, input)) continue;
                names.Add(input.Name);
                ports.Add(input);
            }
        }
        if (sources.Count > 1)
        {
            string identity = Sha(JsonSerializer.SerializeToUtf8Bytes(new
            {
                Domain = "cw-joint-results/v1", schedule.RequestSha256, schedule.OutputResetBits,
                schedule.AdditionalResults, Functions = sources.Select(s =>
                    new { s.Projection!.SymbolDigest, s.Projection.TypedBodyDigest, s.Projection.BehavioralDigest })
            }));
            // Preserve existing certificates for identical signatures. Otherwise bind the
            // ordered formal-to-port mapping, including every port's complete type.
            if (rootInputs.Skip(1).Any(formals => !formals.SequenceEqual(rootInputs[0])))
                identity = Sha(JsonSerializer.SerializeToUtf8Bytes(new
                {
                    Domain = "cw-joint-inputs/v1", Results = identity, Inputs = rootInputs
                }));
            projection = projection with { BehavioralDigest = identity };
        }
        string prefix = BehavioralScheduleProjectionV1.OperationPrefix(projection.SymbolDigest,
            projection.TypedBodyDigest, projection.BehavioralDigest);
        for (int i = 0; i < sources.Count; i++)
        {
            var module = sources[i].Candidate!.Modules.Single();
            var bir = sources[i].Projection!;
            if (module.Contract is not { Kind: HwModuleKind.Combinational, Faults: HwFaultSemantics.None } ||
                module.Origin is null || module.Instances.Count != 0 ||
                module.Ports.Where(p => p.Direction == HwPortDirection.Output).ToArray() is not [var output] ||
                module.Nodes.OfType<HwOutputDriveNode>().ToArray() is not [var drive] || drive.OutputPort != output.Name)
                throw new InvalidDataException("Scheduling requires pure scalar roots with a unique output drive.");
            var extra = i == 0 ? null : schedule.AdditionalResults![i - 1];
            string port = extra?.OutputPort ?? output.Name;
            string reset = extra?.ResetBits ?? schedule.OutputResetBits;
            if (reset.Length != output.Type.Width || !names.Add(port))
                throw new InvalidDataException("Conflicting output name or reset width.");
            var outputPort = output with { Name = port };
            ports.Add(outputPort);
            rootBindings.Add(new(extra?.RootId ?? selectedRootId, Array.AsReadOnly(rootInputs[i]), outputPort));
            resets.Add(port, reset);
            string scope = sources.Count == 1 ? "" : FormattableString.Invariant($"res{i}_");
            string Ssa(string id) => scope + id;
            // A local signal can have the same name as another root's formal.
            // Only ports declared by this root escape its SSA namespace.
            var inputBindings = rootInputs[i].ToDictionary(p => p.Name, p => shared[p.Name].Name, StringComparer.Ordinal);
            string Signal(string id) => inputBindings.TryGetValue(id, out var portName) ? portName : Ssa(id);
            inputs.AddRange(bir.InputValueIds.Select(Ssa));
            returns.Add(Ssa(bir.ReturnValueId));
            foreach (var op in bir.Operations)
                operations.Add(op with { OperationId = prefix + operations.Count.ToString("D4", System.Globalization.CultureInfo.InvariantCulture),
                    ResultValueId = Ssa(op.ResultValueId), OperandValueIds = op.OperandValueIds.Select(Ssa).ToArray() });
            foreach (var node in module.Nodes)
            {
                string id = Ssa(node.Id);
                if (!names.Add(id)) throw new InvalidDataException("Conflicting scheduled signal.");
                nodes.Add(node switch
                {
                    HwOperationNode o => o with { Id = id, Operands = o.Operands.Select(Signal).ToArray() },
                    HwConstantNode c => c with { Id = id },
                    HwRomReadNode r => r with { Id = id, Address = Signal(r.Address) },
                    HwMuxNode m => m with { Id = id, Condition = Signal(m.Condition),
                        WhenTrue = Signal(m.WhenTrue), WhenFalse = Signal(m.WhenFalse) },
                    HwOutputDriveNode d => d with { Id = id, OutputPort = port, Value = Signal(d.Value) },
                    _ => throw new InvalidDataException("Unsupported scheduled logic.")
                });
            }
        }
        if (!names.Add(schedule.ClockPort) || !names.Add(schedule.ResetPort) || !names.Add(schedule.EnablePort))
            throw new InvalidDataException("Scheduled control ports must be distinct.");
        if (sources.Count > 1)
        {
            var inputOrdinals = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < sources.Count; i++)
            {
                string scope = FormattableString.Invariant($"res{i}_");
                foreach ((string argumentId, int ordinal) in sources[i].Projection!.InputArgumentOrdinals)
                {
                    if (ordinal < 0 || ordinal >= rootInputs[i].Length)
                        throw new InvalidDataException("Root argument ordinal is outside its formal input list.");
                    string portName = shared[rootInputs[i][ordinal].Name].Name;
                    inputOrdinals.Add(scope + argumentId,
                        ports.Where(port => port.Direction == HwPortDirection.Input)
                            .ToList().FindIndex(port => port.Name == portName));
                }
            }
            projection = projection with { Operations = operations.ToArray(), InputValueIds = inputs.ToArray(),
                InputArgumentOrdinals = inputOrdinals.ToImmutableDictionary(StringComparer.Ordinal) };
            design = design with { Modules = [primary with { Nodes = nodes.ToArray(), Ports = ports.ToArray(),
                Contract = primary.Contract! with { Ports = ports.ToArray() } }] };
        }
        projection = projection with { ReturnValueId = returns[0], ReturnValueIds = returns.ToArray() };
        var built = ScheduleProblemBuilder.BuildStraightLinePure(projection, schedule.ClockPort,
            schedule.PeriodPicoseconds, schedule.Timing, schedule.Resources);
        return new(design, projection, built.Problem ?? throw new InvalidDataException(built.Refusal), names, resets, rootBindings.AsReadOnly());
    }

    private static RetainedSchedule? ReadSchedule(Dictionary<string, string> options, string requestSha256,
        out StudioSupplementArtifact? artifact)
    {
        artifact = null;
        bool supplied = options.TryGetValue("--schedule", out var path);
        bool automatic = options.ContainsKey("--schedule-circt");
        if (automatic && !supplied)
            throw new InvalidDataException("Automatic scheduling requires pinned constraints.");
        if (!options.TryGetValue("--schedule-sha256", out var pin) && !supplied) return null;
        if (path is null || !Path.IsPathFullyQualified(path) || !Digest(pin))
            throw new InvalidDataException("A retained schedule requires an absolute path and SHA-256 pin.");
        using var stream = File.OpenRead(path);
        if (stream.Length is < 1 or > 1024 * 1024)
            throw new InvalidDataException("Retained schedule exceeds the wire budget.");
        byte[] bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        string hash = Sha(bytes);
        if (stream.ReadByte() != -1 || !StringComparer.OrdinalIgnoreCase.Equals(hash, pin))
            throw new InvalidDataException("Retained schedule pin mismatch.");
        var schedule = JsonSerializer.Deserialize<RetainedSchedule>(bytes, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 12,
            AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        });
        static bool Name(string? value) => value is { Length: > 0 and <= 128 } &&
            (char.IsAsciiLetter(value[0]) || value[0] == '_') &&
            value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        if (schedule is null || schedule.Schema != (automatic ? "circuitweave.schedule-constraints/v1" :
                "circuitweave.retained-schedule/v1") ||
            schedule.RequestSha256 != requestSha256 || schedule.PeriodPicoseconds <= 0 ||
            !Name(schedule.ModuleName) || !Name(schedule.ClockPort) || !Name(schedule.ResetPort) ||
            !Name(schedule.EnablePort) || schedule.OutputResetBits is not { Length: > 0 and <= 64 } ||
            schedule.OutputResetBits.Any(c => c is not ('0' or '1')) ||
            schedule.AdditionalResults is { } extra && (extra.Length is < 1 or > 15 ||
                extra.Any(r => r is null || string.IsNullOrWhiteSpace(r.RootId) || !Name(r.OutputPort) ||
                    r.ResetBits is not { Length: > 0 and <= 64 } || r.ResetBits.Any(b => b is not ('0' or '1')))) ||
            schedule.Timing is not { Length: >= 1 and <= 128 } || schedule.Timing.Any(x => x is null) ||
            schedule.Resources is not { Length: >= 1 and <= 32 } || schedule.Resources.Any(x => x is null) ||
            (automatic ? schedule.Certificate is not null :
                schedule.Certificate is null || schedule.Certificate.Assignments.IsDefaultOrEmpty ||
                schedule.Certificate.Assignments.Length > 128 || schedule.Certificate.Assignments.Any(x => x is null)))
            throw new InvalidDataException("Invalid retained schedule or request pin.");
        string role = automatic ? "schedule-constraints" : "retained-schedule";
        artifact = new(role, StudioArtifactKind.CandidateRunProvenance, role + ".json", bytes, hash);
        return schedule;
    }
}
