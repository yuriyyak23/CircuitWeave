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
public sealed record ScheduledArgumentBinding(string ValueId, int Ordinal, string InputPort);
public sealed record ScheduledOperationBinding(string SourceOperationId, string SourceValueId,
    string ScheduledOperationId, string PhysicalNode, string? Selector, bool? SelectedWhen)
{
    [System.Text.Json.Serialization.JsonIgnore]
    internal FixedSourceOrigin? MappingOrigin { get; init; }
}
public sealed record ScheduledRootImplementation(ScheduledRootBinding Interface, string BehavioralDigest,
    ImmutableArray<ScheduledArgumentBinding> Arguments, ImmutableArray<ScheduledOperationBinding> Operations,
    string ReturnValueId, string OutputDriver, string OutputSignal);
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
    private static string Scope(int count, int index) =>
        count == 1 ? "" : FormattableString.Invariant($"res{index}_");

    // Recover source operation identities before joint numbering, conditional
    // steering and common-subexpression elimination erased their local names.
    internal static ImmutableArray<ScheduledRootImplementation> DescribeRoots(HardwareSemanticGraph graph,
        PreparedHardwareSchedule prepared, FixedPipelinePlan plan, CancellationToken token)
    {
        Dictionary<string, BehavioralScheduleOperationV1> physical = prepared.Projection.Operations.ToDictionary(op => op.ResultValueId, StringComparer.Ordinal);
        Dictionary<string, (ConditionalUnitBinding Unit, bool Side)> arms = new Dictionary<string, (ConditionalUnitBinding Unit, bool Side)>(StringComparer.Ordinal);
        foreach (ConditionalUnitBinding unit in prepared.ConditionalUnits)
        {
            arms.Add(unit.TrueValue, (unit, true));
            arms.Add(unit.FalseValue, (unit, false));
        }
        ImmutableArray<ScheduledRootImplementation>.Builder result = ImmutableArray.CreateBuilder<ScheduledRootImplementation>(graph.Roots.Length);
        if (prepared.Roots.Length != graph.Roots.Length || plan.Outputs.Length != graph.Roots.Length)
            throw new InvalidDataException("Scheduled root count differs from the physical interface.");
        for (int i = 0; i < graph.Roots.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            BehavioralScheduleProjectionV1 source = graph.Sources[i].Projection!;
            Dictionary<string, HwNode> sourceNodes = graph.Sources[i].Candidate!.Modules.Single().Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
            HardwareBindingSource admittedSource = graph.RootBindings[i].Binding.Source;
            ScheduledRootBinding root = prepared.Roots[i];
            HwOutputDriveNode driver = plan.Outputs[i];
            if (root.RootId != graph.Roots[i] || root.Output.Name != driver.OutputPort)
                throw new InvalidDataException("Scheduled output differs from the admitted root.");
            IEnumerable<ScheduledArgumentBinding> arguments = source.InputArgumentOrdinals.OrderBy(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new ScheduledArgumentBinding(pair.Key, pair.Value, root.Inputs[pair.Value].Name));
            ImmutableArray<ScheduledOperationBinding>.Builder operations = ImmutableArray.CreateBuilder<ScheduledOperationBinding>(source.Operations.Count);
            string scope = Scope(graph.Roots.Length, i);
            foreach (BehavioralScheduleOperationV1 op in source.Operations)
            {
                token.ThrowIfCancellationRequested();
                string value = scope + op.ResultValueId;
                bool steered = arms.TryGetValue(value, out (ConditionalUnitBinding Unit, bool Side) arm);
                if (steered) value = arm.Unit.ResultValue;
                if (!physical.TryGetValue(value, out BehavioralScheduleOperationV1? scheduled))
                    throw new InvalidDataException("Missing physical assignment for a scheduled source operation.");
                HwSourceOrigin? origin = sourceNodes.GetValueOrDefault(op.ResultValueId)?.Origin;
                FixedSourceOrigin? mappingOrigin = origin is not null &&
                    origin.Repository == admittedSource.Repository && origin.Commit == admittedSource.Commit &&
                    origin.Path.Replace('\\', '/') == admittedSource.Path.Replace('\\', '/') &&
                    origin.IdentityDigest == admittedSource.SymbolDigest &&
                    origin.SpanStart is >= 0 && origin.SpanLength is > 0 && IsDigest(admittedSource.SourceDigest)
                    ? new(origin.Path.Replace('\\', '/'), origin.SpanStart.Value, origin.SpanLength.Value,
                        admittedSource.SourceDigest!.ToLowerInvariant()) : null;
                operations.Add(new(op.OperationId, op.ResultValueId, scheduled.OperationId, plan.PhysicalNode(value),
                    steered ? arm.Unit.SelectorValue : null, steered ? arm.Side : null) { MappingOrigin = mappingOrigin });
            }
            result.Add(new(root, source.BehavioralDigest, [.. arguments], operations.MoveToImmutable(),
                source.ReturnValueId, driver.Id, driver.Value));
        }
        return result.MoveToImmutable();
    }

    private static bool IsDigest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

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

        HardwareSemanticGraph graph = await AnalyzeAsync(roots, token).ConfigureAwait(false);
        return await PrepareAsync(graph, schedule, token).ConfigureAwait(false);
    }

    public async Task<HardwareSemanticGraph> AnalyzeAsync(ImmutableArray<ScheduleRootSource> roots,
        CancellationToken token = default)
    {
        if (roots.IsDefaultOrEmpty || roots.Length > 16 ||
            roots.Any(r => r is null || r.Request is null || r.Binding is null || string.IsNullOrWhiteSpace(r.Binding.BindingId)) ||
            roots.Select(r => r.Binding.BindingId).Distinct(StringComparer.Ordinal).Count() != roots.Length)
            throw new InvalidDataException("Expected distinct bound sources.");
        // Freeze mutable request/binding lists before the first frontend projection. The same owned
        // roots are retained on HardwareSemanticGraph for checkpoint digests and replay.
        roots = roots.Select(root => SnapshotRoot(root, token)).ToImmutableArray();
        string? inputs = roots[0].Request.SourceInputsDigest;
        if (string.IsNullOrWhiteSpace(inputs) ||
            roots.Any(r => r.Request.SourceInputsDigest != inputs || r.Request.Toolchain != roots[0].Request.Toolchain))
            throw new InvalidDataException("Joint scheduling requires one pinned compiler input set and toolchain.");
        ImmutableArray<BehavioralScheduleProjectionResult>.Builder sources = ImmutableArray.CreateBuilder<BehavioralScheduleProjectionResult>(roots.Length);
        foreach (ScheduleRootSource root in roots)
        {
            token.ThrowIfCancellationRequested();
            BehavioralScheduleProjectionResult source = await ProjectAsync(root.Request, root.Binding, token).ConfigureAwait(false);
            if (source.Projection is null || source.Candidate is not { Modules: [_] })
                throw new InvalidDataException(source.Refusal ?? "Missing admitted scheduling candidate.");
            ValidateRoot(source.Projection, source.Candidate, token);
            sources.Add(source);
        }
        return new(inputs, roots[0].Request.Toolchain, roots,
            sources.MoveToImmutable());
    }

    private static ScheduleRootSource SnapshotRoot(ScheduleRootSource root, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(root);
        ArgumentNullException.ThrowIfNull(root.Request);
        ArgumentNullException.ThrowIfNull(root.Binding);
        HardwareSourceRequest request = SnapshotRequest(root.Request, token);
        HardwareBindingEntry binding = SnapshotBinding(root.Binding, token);
        return root with { Request = request, Binding = binding };
    }

    private static HardwareSourceRequest SnapshotRequest(HardwareSourceRequest request, CancellationToken token)
    {
        HardwareSourceRequest snapshot = request;
        if (request.SourcePaths is { } sourcePaths)
            snapshot = snapshot with { SourcePaths = SnapshotList(sourcePaths, token) };
        if (request.OwnedBodyReferences is { } ownedReferences)
            snapshot = snapshot with { OwnedBodyReferences = SnapshotList(ownedReferences, token) };
        if (request.MetadataOnlyReferences is { } metadataReferences)
            snapshot = snapshot with { MetadataOnlyReferences = SnapshotList(metadataReferences, token) };
        if (request.RootSelectors is { } selectors)
            snapshot = snapshot with { RootSelectors = SnapshotList(selectors, token) };
        return snapshot;
    }

    private static ImmutableArray<T> SnapshotList<T>(IReadOnlyList<T> values, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        int count = values.Count;
        if (count < 0) throw new InvalidDataException("Invalid semantic request collection count.");
        ImmutableArray<T>.Builder snapshot = ImmutableArray.CreateBuilder<T>(count);
        try
        {
            for (int i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                snapshot.Add(values[i]);
            }
            if (values.Count != count)
                throw new InvalidDataException("Semantic request collection changed during snapshot.");
        }
        catch (ArgumentOutOfRangeException exception)
        {
            throw new InvalidDataException("Semantic request collection changed during snapshot.", exception);
        }
        return snapshot.MoveToImmutable();
    }
    private static HardwareBindingEntry SnapshotBinding(HardwareBindingEntry binding, CancellationToken token)
    {
        HardwareBindingEntry snapshot = binding;
        if (binding.Source is { ParameterTypes: { } parameters } source)
            snapshot = snapshot with { Source = source with { ParameterTypes = SnapshotList(parameters, token) } };
        if (binding.Policy is { RequiredLadder: { } ladder } policy)
            snapshot = snapshot with { Policy = policy with { RequiredLadder = SnapshotList(ladder, token) } };
        if (binding.Evidence is { } evidence)
            snapshot = snapshot with { Evidence = SnapshotList(evidence, token) };
        return snapshot;
    }

    // Validate original SSA names before joint composition replaces operation ids.
    internal static void ValidateRoot(BehavioralScheduleProjectionV1 projection, HwDesign candidate, CancellationToken token)
    {
        static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigit);
        if (projection.InputValueIds is null || projection.Operations is null ||
            projection.InputArgumentOrdinals is null || projection.ReturnValueIds is not [var result] ||
            result != projection.ReturnValueId || string.IsNullOrWhiteSpace(projection.ExactSymbol) ||
            !Digest(projection.SymbolDigest) || !Digest(projection.TypedBodyDigest) || !Digest(projection.BehavioralDigest))
            throw new InvalidDataException("Missing scalar BIR root identity or result.");
        token.ThrowIfCancellationRequested();
        if (candidate.Modules is not [var module] || module.Contract?.Kind != HwModuleKind.Combinational ||
            module.Instances.Count != 0 || module.Nodes.OfType<HwOutputDriveNode>().ToArray() is not [var drive] ||
            module.Ports.Where(p => p.Direction == HwPortDirection.Output).ToArray() is not [var output] ||
            drive.OutputPort != output.Name)
            throw new InvalidDataException("A scalar projection requires a standalone combinational root with one output.");
        HwPortContract[] inputs = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
        Dictionary<string, HwNode> nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        HashSet<string> known = new HashSet<string>(StringComparer.Ordinal);
        foreach (string value in projection.InputValueIds)
            if (string.IsNullOrWhiteSpace(value) || !known.Add(value))
                throw new InvalidDataException("Duplicate or missing BIR input.");
        HashSet<int> ordinals = new HashSet<int>();
        foreach ((string? value, int ordinal) in projection.InputArgumentOrdinals)
            if (!known.Contains(value) || (uint)ordinal >= inputs.Length || !ordinals.Add(ordinal))
                throw new InvalidDataException("BIR formal differs from the scalar interface.");
        foreach (string value in projection.InputValueIds)
            if (!projection.InputArgumentOrdinals.ContainsKey(value) && nodes.GetValueOrDefault(value) is not HwConstantNode)
                throw new InvalidDataException("Scalar BIR input has no argument or constant binding.");
        string prefix = BehavioralScheduleProjectionV1.OperationPrefix(projection.SymbolDigest,
            projection.TypedBodyDigest, projection.BehavioralDigest);
        int index = 0;
        foreach (BehavioralScheduleOperationV1? op in projection.Operations)
        {
            token.ThrowIfCancellationRequested();
            if (op is null || op.OperationId != prefix + (index++).ToString("D4", System.Globalization.CultureInfo.InvariantCulture) ||
                string.IsNullOrWhiteSpace(op.Signature) || string.IsNullOrWhiteSpace(op.ResultValueId) ||
                op.OperandValueIds is null || op.OperandValueIds.Any(value => !known.Contains(value)) ||
                !known.Add(op.ResultValueId) || nodes.GetValueOrDefault(op.ResultValueId) is not (HwOperationNode or HwMuxNode or HwRomReadNode))
                throw new InvalidDataException("Invalid scalar BIR operation identity or def-use order.");
        }
        if (!known.Contains(result))
            throw new InvalidDataException("Undefined scalar BIR return value.");
        string physical = projection.InputArgumentOrdinals.TryGetValue(result, out int position)
            ? inputs[position].Name : result;
        if (drive.Value != physical)
            throw new InvalidDataException("Scalar BIR return differs from its HWIR output drive.");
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
        List<HwPortContract> ports = new List<HwPortContract>();
        List<HwNode> nodes = new List<HwNode>();
        Dictionary<string, string> resets = new Dictionary<string,string>(StringComparer.Ordinal);
        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        List<BehavioralScheduleOperationV1> operations = new List<BehavioralScheduleOperationV1>();
        List<string> inputs = new List<string>();
        List<string> returns = new List<string>();
        List<ScheduledRootBinding> rootBindings = new List<ScheduledRootBinding>();
        foreach (BehavioralScheduleProjectionResult source in sources)
            if (source.Projection is null || source.Candidate is not { Modules: [_] })
                throw new InvalidDataException(source.Refusal ?? "Missing admitted scheduling candidate.");
        HwDesign design = sources[0].Candidate!;
        HwModule primary = design.Modules.Single();
        BehavioralScheduleProjectionV1 projection = sources[0].Projection!;
        HwPortContract[][] rootInputs = sources.Select(source => source.Candidate!.Modules.Single().Ports
            .Where(p => p.Direction == HwPortDirection.Input).ToArray()).ToArray();
        Dictionary<string, HwPortContract> shared = new Dictionary<string, HwPortContract>(StringComparer.Ordinal);
        foreach (HwPortContract[]? formals in rootInputs)
        {
            HashSet<string> local = new HashSet<string>(StringComparer.Ordinal);
            foreach (HwPortContract? input in formals)
            {
                if (!local.Add(input.Name) ||
                    shared.TryGetValue(input.Name, out HwPortContract? previous) && previous != input)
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
        var inputLiterals = ImmutableDictionary.CreateBuilder<string, BehavioralScheduleLiteral>(StringComparer.Ordinal);
        var inputArgumentTypes = ImmutableDictionary.CreateBuilder<string, HwBitVectorType>(StringComparer.Ordinal);
        var returnTypes = ImmutableArray.CreateBuilder<HwBitVectorType>(sources.Count);
        for (int i = 0; i < sources.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            HwModule module = sources[i].Candidate!.Modules.Single();
            BehavioralScheduleProjectionV1 bir = sources[i].Projection!;
            if (module.Contract is not { Kind: HwModuleKind.Combinational, Faults: HwFaultSemantics.None } ||
                module.Origin is null || module.Instances.Count != 0 ||
                module.Ports.Where(p => p.Direction == HwPortDirection.Output).ToArray() is not [var output] ||
                module.Nodes.OfType<HwOutputDriveNode>().ToArray() is not [var drive] || drive.OutputPort != output.Name)
                throw new InvalidDataException("Scheduling requires pure scalar roots with a unique output drive.");
            ScheduledOutput? extra = i == 0 ? null : schedule.AdditionalResults![i - 1];
            string port = extra?.OutputPort ?? output.Name;
            string reset = extra?.ResetBits ?? schedule.OutputResetBits;
            if (reset.Length != output.Type.Width || !names.Add(port))
                throw new InvalidDataException("Conflicting output name or reset width.");
            HwPortContract outputPort = output with { Name = port };
            ports.Add(outputPort);
            rootBindings.Add(new(extra?.RootId ?? selectedRootId, Array.AsReadOnly(rootInputs[i]), outputPort));
            resets.Add(port, reset);
            string scope = Scope(sources.Count, i);
            string Ssa(string id) => scope + id;
            // A local signal can have the same name as another root's formal.
            // Only ports declared by this root escape its SSA namespace.
            Dictionary<string, string> inputBindings = rootInputs[i].ToDictionary(p => p.Name, p => shared[p.Name].Name, StringComparer.Ordinal);
            string Signal(string id) => inputBindings.TryGetValue(id, out string? portName) ? portName : Ssa(id);
            inputs.AddRange(bir.InputValueIds.Select(Ssa));
            foreach (var (value, literal) in bir.InputLiterals)
                inputLiterals.Add(Ssa(value), literal);
            returns.Add(Ssa(bir.ReturnValueId));
            if (bir.ReturnTypes is not [var returnType])
                throw new InvalidDataException("A scheduled scalar root requires one admitted BIR return type.");
            returnTypes.Add(returnType);
            foreach (BehavioralScheduleOperationV1 op in bir.Operations)
                operations.Add(op with { OperationId = prefix + operations.Count.ToString("D4", System.Globalization.CultureInfo.InvariantCulture),
                    ResultValueId = Ssa(op.ResultValueId), OperandValueIds = op.OperandValueIds.Select(Ssa).ToArray() });
            foreach (HwNode node in module.Nodes)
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
            Dictionary<string, int> inputOrdinals = new Dictionary<string, int>(StringComparer.Ordinal);
            Dictionary<string, int> portOrdinals = ports.Where(p => p.Direction == HwPortDirection.Input)
                .Select((port, index) => (port.Name, index))
                .ToDictionary(item => item.Name, item => item.index, StringComparer.Ordinal);
            for (int i = 0; i < sources.Count; i++)
            {
                string scope = Scope(sources.Count, i);
                foreach ((string argumentId, int ordinal) in sources[i].Projection!.InputArgumentOrdinals)
                {
                    if (ordinal < 0 || ordinal >= rootInputs[i].Length ||
                        !sources[i].Projection!.InputArgumentTypes.TryGetValue(argumentId, out var type))
                        throw new InvalidDataException("Root argument lacks an admitted type or maps outside its formal input list.");
                    string portName = shared[rootInputs[i][ordinal].Name].Name;
                    inputOrdinals.Add(scope + argumentId, portOrdinals[portName]);
                    inputArgumentTypes.Add(scope + argumentId, type);
                }
            }
            projection = projection with { Operations = operations.ToArray(), InputValueIds = inputs.ToArray(),
                InputArgumentOrdinals = inputOrdinals.ToImmutableDictionary(StringComparer.Ordinal),
                InputArgumentTypes = inputArgumentTypes.ToImmutable(),
                InputLiterals = inputLiterals.ToImmutable() };
            design = design with { Modules = [primary with { Nodes = nodes.ToArray(), Ports = ports.ToArray(),
                Contract = primary.Contract! with { Ports = ports.ToArray() } }] };
        }
        projection = projection with
        {
            ReturnValueId = returns[0],
            ReturnValueIds = returns.ToArray(),
            ReturnTypes = returnTypes.MoveToImmutable()
        };
        ScheduleProblemBuildResult built = ScheduleProblemBuilder.BuildStraightLinePure(projection, schedule.ClockPort,
            schedule.PeriodPicoseconds, schedule.Timing, schedule.Resources);
        PreparedHardwareSchedule prepared = new PreparedHardwareSchedule(design, projection,
            built.Problem ?? throw new InvalidDataException(built.Refusal), names.ToImmutableHashSet(StringComparer.Ordinal),
            resets.ToImmutableDictionary(StringComparer.Ordinal), rootBindings.ToImmutableArray());
        return ConditionalUnitAllocation.Allocate(prepared, schedule, token);
    }
}
