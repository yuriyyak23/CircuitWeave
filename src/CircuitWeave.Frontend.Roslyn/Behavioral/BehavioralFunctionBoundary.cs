namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>
/// Ordered scalar input to an internal behavioral function.
/// </summary>
internal sealed record BehavioralFunctionParameter(int Ordinal, BehavioralScalarType Type);

internal sealed record BehavioralFunctionResult(int Ordinal, string Name, BehavioralScalarType Type);

/// <summary>
/// Identifies the exact BIR value that supplies one result. A non-null block ID identifies
/// a CFG return site; null is used for expression bodies with one value per result.
/// </summary>
internal sealed record BehavioralFunctionResultSelector(int ResultOrdinal, string? BlockId, string Value)
{
    /// <summary>Optional local event order for an edge-selected state write.</summary>
    public int? EffectOrder { get; init; }
}

/// <summary>One projected body block. ReturnValues holds the complete ordered result tuple at that site.</summary>
internal sealed record BehavioralFunctionBodyBlock(string Id, IReadOnlyList<BehavioralInstruction> Instructions,
    BehavioralTerminatorKind TerminatorKind, string? Condition, string? TrueTarget, string? FalseTarget,
    IReadOnlyList<string> ReturnValues);

/// <summary>Effect knowledge established by the producer.</summary>
internal enum BehavioralFunctionEffectStatus
{
    NotEstablished,
    ProvenPure,
    ExplicitStateTransition
}

internal sealed record BehavioralReadState(string State, int Version, string Value,
    BehavioralScalarType Type, BehavioralOrigin Origin)
{
    /// <summary>Optional local event order. It orders diagnostic effects only and carries no cycle latency.</summary>
    public int? EffectOrder { get; init; }
}
internal sealed record BehavioralWriteState(string State, int Version, BehavioralScalarType Type,
    IReadOnlyList<BehavioralFunctionResultSelector> Incoming);
/// <summary>Typed identity and current SSA version for one explicitly bound state location.</summary>
internal sealed record BehavioralStateTarget(string Id, BehavioralScalarType Type, int CurrentVersion)
{
    public ulong? InitialBits { get; init; }
    public int NextVersion => checked(CurrentVersion + 1);
}
internal sealed record BehavioralStateEffects(IReadOnlyList<BehavioralReadState> Reads, BehavioralWriteState Write)
{
    public BehavioralStateTarget? Target { get; init; }
}

internal enum BehavioralMemoryAliasDisposition { ProvenDisjoint, MustAlias, MayAlias, Unknown }
internal sealed record BehavioralMemoryRegionTarget(string Id, string BackingRegionId,
    BehavioralScalarType ElementType, int ElementCount, int ElementOffset, int CurrentVersion)
{
    /// <summary>Immutable logical-region image at the input snapshot.</summary>
    public System.Collections.Immutable.ImmutableArray<ulong> InitialElements { get; init; } = [];
    public CircuitWeave.Contracts.HwReadDuringWrite ReadDuringWrite { get; init; } =
        CircuitWeave.Contracts.HwReadDuringWrite.OldData;
}
internal sealed record BehavioralMemoryAliasProof(string LeftTargetId, string RightTargetId,
    BehavioralMemoryAliasDisposition Disposition);
internal sealed record BehavioralMemoryPhi(string BlockId, string TargetId, int OutputVersion,
    System.Collections.Immutable.ImmutableDictionary<string, int> IncomingByPredecessor);

internal sealed record BehavioralMemoryBlockVersion(string BlockId, string TargetId, int EntryVersion, int ExitVersion);
internal sealed record BehavioralMemoryVersionIdentity(string TargetId, int Version, string SourceVersionId);

internal sealed record BehavioralMemoryOrigin(string Path, int Start, int Length, string SourceSha256);
internal abstract record BehavioralMemoryOperation(int Order, string BlockId, string TargetId,
    string IndexValueId, int InputVersion)
{
    public BehavioralMemoryOrigin? Origin { get; init; }
}
internal sealed record BehavioralMemoryReadOperation(int Order, string BlockId, string TargetId,
    string IndexValueId, int InputVersion, string ResultValueId)
    : BehavioralMemoryOperation(Order, BlockId, TargetId, IndexValueId, InputVersion)
{
    public string? GuardValueId { get; init; }
    /// <summary>Explicit previous-output SSA value selected when GuardValueId is false.</summary>
    public string? HoldValueId { get; init; }
}
internal sealed record BehavioralMemoryWriteOperation(int Order, string BlockId, string TargetId,
    string IndexValueId, int InputVersion, int OutputVersion, string ValueId)
    : BehavioralMemoryOperation(Order, BlockId, TargetId, IndexValueId, InputVersion)
{
    public string? GuardValueId { get; init; }
}

/// <summary>Shared expression and CFG representation with explicit effect status.</summary>
internal sealed record BehavioralFunctionBody(string EntryBlock,
    IReadOnlyList<BehavioralFunctionBodyBlock> Blocks, IReadOnlyList<BehavioralBlockArgument> BlockArguments,
    BehavioralFunctionEffectStatus EffectStatus);

internal sealed record BehavioralFunctionBoundary(
    string ExactSymbol,
    string SemanticTextSha256,
    IReadOnlyList<BehavioralFunctionParameter> Parameters,
    IReadOnlyList<BehavioralFunctionResult> Results,
    IReadOnlyList<BehavioralFunctionResultSelector> Selectors,
    BehavioralFunctionBody Body)
{
    // Only the explicit state binder can turn a pure next-value computation into an edge commit.
    public IReadOnlyList<BehavioralStateEffects> StateCommits { get; init; } = [];
    // Complete typed identity/version map for every state location referenced by reads or writes.
    public IReadOnlyList<BehavioralStateTarget> StateTargets { get; init; } = [];
    public IReadOnlyList<BehavioralMemoryRegionTarget> MemoryTargets { get; init; } = [];
    public IReadOnlyList<BehavioralMemoryAliasProof> MemoryAliasProofs { get; init; } = [];
    public IReadOnlyList<BehavioralMemoryPhi> MemoryPhis { get; init; } = [];
    public IReadOnlyList<BehavioralMemoryOperation> MemoryOperations { get; init; } = [];
    public IReadOnlyList<BehavioralMemoryBlockVersion> MemoryBlockVersions { get; init; } = [];
    public IReadOnlyList<BehavioralMemoryVersionIdentity> MemoryVersionIdentities { get; init; } = [];
    public BehavioralStateEffects? StateEffects => StateCommits is [var single] ? single : null;
}

internal sealed record BehavioralFunctionBoundaryBuildResult(BehavioralFunctionBoundary? Boundary,
    string? RefusalCode, string? RefusalReason)
{
    public bool Accepted => Boundary is not null;

    public static BehavioralFunctionBoundaryBuildResult Refuse(string code, string reason) =>
        new(null, code, reason);
}

/// <summary>
/// Adapts the existing diagnostic BIR shapes to one ordered result boundary. The source
/// expression/CFG models remain unchanged; callers must validate those models before adapting.
/// </summary>
internal static class BehavioralFunctionBoundaryAdapter
{
    public static BehavioralFunctionBoundary FromScalarExpression(BehavioralScalarFunction function)
    {
        ArgumentNullException.ThrowIfNull(function);
        ArgumentNullException.ThrowIfNull(function.Parameters);
        ArgumentNullException.ThrowIfNull(function.Instructions);
        ArgumentNullException.ThrowIfNull(function.ReturnType);
        ArgumentNullException.ThrowIfNull(function.ReturnValue);
        return new(
            function.ExactSymbol,
            function.SemanticTextSha256,
            Parameters(function.Parameters),
            Array.AsReadOnly(new[] { new BehavioralFunctionResult(0, "return", function.ReturnType) }),
            Array.AsReadOnly(new[] { new BehavioralFunctionResultSelector(0, null, function.ReturnValue) }),
            ExpressionBody(function.Instructions, [function.ReturnValue]));
    }

    public static BehavioralFunctionBoundary FromScalarControlFlow(
        BehavioralScalarControlFlowFunction function)
    {
        ArgumentNullException.ThrowIfNull(function);
        ArgumentNullException.ThrowIfNull(function.Parameters);
        ArgumentNullException.ThrowIfNull(function.Blocks);
        ArgumentNullException.ThrowIfNull(function.BlockArguments);
        ArgumentNullException.ThrowIfNull(function.ReturnType);
        BehavioralBasicBlock[] returnBlocks = function.Blocks
            .Where(block => block.Terminator.Kind == BehavioralTerminatorKind.Return)
            .ToArray();
        if (returnBlocks.Length == 0 || returnBlocks.Any(block =>
                string.IsNullOrWhiteSpace(block.Id) ||
                string.IsNullOrWhiteSpace(block.Terminator.ReturnValue)))
            throw new InvalidDataException("CFG result boundary requires a value at every return block.");

        return new(
            function.ExactSymbol,
            function.SemanticTextSha256,
            Parameters(function.Parameters),
            Array.AsReadOnly(new[] { new BehavioralFunctionResult(0, "return", function.ReturnType) }),
            Array.AsReadOnly(returnBlocks.Select(block => new BehavioralFunctionResultSelector(
                0, block.Id, block.Terminator.ReturnValue!)).ToArray()),
            new BehavioralFunctionBody(function.EntryBlock,
                Array.AsReadOnly(function.Blocks.Select(Project).ToArray()),
                FreezeBlockArguments(function.BlockArguments), BehavioralFunctionEffectStatus.NotEstablished));
    }

    public static BehavioralFunctionBoundary FromMultiResult(BehavioralMultiResultFunction function)
    {
        ArgumentNullException.ThrowIfNull(function);
        ArgumentNullException.ThrowIfNull(function.Parameters);
        ArgumentNullException.ThrowIfNull(function.Instructions);
        ArgumentNullException.ThrowIfNull(function.Outputs);
        return new(
            function.ExactSymbol,
            function.SemanticTextSha256,
            Parameters(function.Parameters),
            Array.AsReadOnly(function.Outputs.Select(output => new BehavioralFunctionResult(
                output.Ordinal, output.Name, output.Type)).ToArray()),
            Array.AsReadOnly(function.Outputs.Select(output => new BehavioralFunctionResultSelector(
                output.Ordinal, null, output.Value)).ToArray()),
            ExpressionBody(function.Instructions, function.Outputs.OrderBy(output => output.Ordinal)
                .Select(output => output.Value).ToArray()));
    }

    private static BehavioralFunctionBody ExpressionBody(IReadOnlyList<BehavioralInstruction> instructions,
        IReadOnlyList<string> returnValues) => new("entry",
        Array.AsReadOnly([new BehavioralFunctionBodyBlock("entry", FreezeInstructions(instructions),
            BehavioralTerminatorKind.Return, null, null, null, Array.AsReadOnly(returnValues.ToArray()))]),
        Array.AsReadOnly(Array.Empty<BehavioralBlockArgument>()), BehavioralFunctionEffectStatus.NotEstablished);

    private static BehavioralFunctionBodyBlock Project(BehavioralBasicBlock block) =>
        new(block.Id, FreezeInstructions(block.Instructions), block.Terminator.Kind, block.Terminator.Condition,
            block.Terminator.TrueTarget, block.Terminator.FalseTarget,
            Array.AsReadOnly(block.Terminator.Kind == BehavioralTerminatorKind.Return && block.Terminator.ReturnValue is not null
                ? [block.Terminator.ReturnValue] : Array.Empty<string>()));

    private static IReadOnlyList<BehavioralFunctionParameter> Parameters(
        IReadOnlyList<BehavioralScalarType> parameters) => Array.AsReadOnly(parameters
        .Select((type, ordinal) => new BehavioralFunctionParameter(ordinal, type))
        .ToArray());

    private static IReadOnlyList<BehavioralInstruction> FreezeInstructions(
        IReadOnlyList<BehavioralInstruction> instructions) => Array.AsReadOnly(instructions
        .Select(instruction => instruction with
        {
            Operands = Array.AsReadOnly(instruction.Operands.ToArray())
        })
        .ToArray());

    private static IReadOnlyList<BehavioralBlockArgument> FreezeBlockArguments(
        IReadOnlyList<BehavioralBlockArgument> arguments) => Array.AsReadOnly(arguments
        .Select(argument => argument with
        {
            IncomingByPredecessor = new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
                argument.IncomingByPredecessor.ToDictionary(pair => pair.Key, pair => pair.Value,
                    StringComparer.Ordinal))
        })
        .ToArray());
}
