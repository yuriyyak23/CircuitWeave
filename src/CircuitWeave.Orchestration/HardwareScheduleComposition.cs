using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

public sealed record ScheduledOutput(string RootId, string OutputPort, string ResetBits);
public sealed record ScheduledRootBinding(string RootId, IReadOnlyList<HwPortContract> Inputs, HwPortContract Output);
public sealed record ScheduleRootSource(HardwareSourceRequest Request, HardwareBindingEntry Binding);
public sealed record HardwareScheduleRequest(string RequestSha256, string ClockPort, string ResetPort,
    string EnablePort, string OutputResetBits, long PeriodPicoseconds,
    ImmutableArray<ScheduleOperationTimingBinding> Timing, ImmutableArray<ScheduleResourceCapacity> Resources,
    ImmutableArray<ScheduledOutput> AdditionalResults);

public sealed record PreparedHardwareSchedule(HwDesign Design, BehavioralScheduleProjectionV1 Projection,
    ScheduleProblemInput Problem, ImmutableHashSet<string> Names, ImmutableDictionary<string, string> Resets,
    ImmutableArray<ScheduledRootBinding> Roots)
{
    public ImmutableArray<ConditionalUnitBinding> ConditionalUnits { get; internal init; } = [];
}

public sealed partial class HardwareSchedulingStages
{
    public async Task<PreparedHardwareSchedule> PrepareAsync(ImmutableArray<ScheduleRootSource> roots,
        HardwareScheduleRequest schedule, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(schedule);
        if (roots.IsDefaultOrEmpty || roots.Length > 16 || schedule.AdditionalResults.IsDefault ||
            roots.Length != schedule.AdditionalResults.Length + 1 ||
            roots.Any(root => string.IsNullOrWhiteSpace(root.Binding.BindingId)) ||
            roots.Select(root => root.Binding.BindingId).Distinct(StringComparer.Ordinal).Count() != roots.Length ||
            !roots.Skip(1).Select(root => root.Binding.BindingId)
                .SequenceEqual(schedule.AdditionalResults.Select(output => output.RootId), StringComparer.Ordinal))
            throw new InvalidDataException("Expected one distinct bound source per scheduled result, in output order.");

        var graph = await AnalyzeAsync(roots, token).ConfigureAwait(false);
        return await PrepareAsync(graph, schedule, token).ConfigureAwait(false);
    }

    public async Task<HardwareSemanticGraph> AnalyzeAsync(ImmutableArray<ScheduleRootSource> roots,
        CancellationToken token = default)
    {
        if (roots.IsDefaultOrEmpty || roots.Length > 16 ||
            roots.Any(r => string.IsNullOrWhiteSpace(r.Binding.BindingId)) ||
            roots.Select(r => r.Binding.BindingId).Distinct(StringComparer.Ordinal).Count() != roots.Length)
            throw new InvalidDataException("Expected distinct bound sources.");
        string? inputs = roots[0].Request.SourceInputsDigest;
        if (string.IsNullOrWhiteSpace(inputs) ||
            roots.Any(r => r.Request.SourceInputsDigest != inputs || r.Request.Toolchain != roots[0].Request.Toolchain))
            throw new InvalidDataException("Joint scheduling requires one pinned compiler input set and toolchain.");
        var sources = ImmutableArray.CreateBuilder<BehavioralScheduleProjectionResult>(roots.Length);
        foreach (var root in roots)
        {
            token.ThrowIfCancellationRequested();
            var source = await ProjectAsync(root.Request, root.Binding, token).ConfigureAwait(false);
            if (source.Projection is null || source.Candidate is not { Modules: [_] })
                throw new InvalidDataException(source.Refusal ?? "Missing admitted scheduling candidate.");
            sources.Add(source);
        }
        return new(inputs, roots[0].Request.Toolchain, roots,
            sources.MoveToImmutable());
    }

    internal Task<PreparedHardwareSchedule> PrepareAsync(HardwareSemanticGraph graph,
        HardwareScheduleRequest schedule, CancellationToken token)
    {
        if (schedule.AdditionalResults.IsDefault ||
            !graph.Roots.Skip(1).SequenceEqual(schedule.AdditionalResults.Select(r => r.RootId), StringComparer.Ordinal))
            throw new InvalidDataException("Architecture outputs differ from the analyzed roots.");
        return managedWork.RunCpuBoundAsync(ct => Compose(graph.Sources, schedule, graph.Roots[0], ct), token);
    }
    private static PreparedHardwareSchedule Compose(IReadOnlyList<BehavioralScheduleProjectionResult> sources,
        HardwareScheduleRequest schedule, string selectedRootId, CancellationToken token)
    {
        static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        token.ThrowIfCancellationRequested();
        var ports = new List<HwPortContract>();
        var nodes = new List<HwNode>();
        var resets = new Dictionary<string,string>(StringComparer.Ordinal);
        var names = new HashSet<string>(StringComparer.Ordinal);
        var operations = new List<BehavioralScheduleOperationV1>();
        var inputs = new List<string>();
        var returns = new List<string>();
        var rootBindings = new List<ScheduledRootBinding>();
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
            token.ThrowIfCancellationRequested();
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
        var prepared = new PreparedHardwareSchedule(design, projection,
            built.Problem ?? throw new InvalidDataException(built.Refusal), names.ToImmutableHashSet(StringComparer.Ordinal),
            resets.ToImmutableDictionary(StringComparer.Ordinal), rootBindings.ToImmutableArray());
        return ConditionalUnitAllocation.Allocate(prepared, schedule, token);
    }
}
