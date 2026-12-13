namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>
/// Diagnostic view of a function's ordered input and result boundary.
/// This is not a serialized contract and does not change any builder or production route.
/// </summary>
internal sealed record BehavioralFunctionParameter(int Ordinal, BehavioralScalarType Type);

internal sealed record BehavioralFunctionResult(int Ordinal, string Name, BehavioralScalarType Type);

/// <summary>
/// Identifies the exact BIR value that supplies one result. A non-null block ID identifies
/// a CFG return site; null is used for expression bodies with one value per result.
/// </summary>
internal sealed record BehavioralFunctionResultSelector(int ResultOrdinal, string? BlockId, string Value);

/// <summary>One projected body block. ReturnValues holds the complete ordered result tuple at that site.</summary>
internal sealed record BehavioralFunctionBodyBlock(string Id, IReadOnlyList<BehavioralInstruction> Instructions,
    BehavioralTerminatorKind TerminatorKind, string? Condition, string? TrueTarget, string? FalseTarget,
    IReadOnlyList<string> ReturnValues);

/// <summary>Effect knowledge represented by this diagnostic projection.</summary>
internal enum BehavioralFunctionEffectStatus
{
    NotEstablished,
    ProvenPure
}

/// <summary>Diagnostic shared view over current BIR forms; it does not attest source bytes or complete effects.</summary>
internal sealed record BehavioralFunctionBody(string EntryBlock,
    IReadOnlyList<BehavioralFunctionBodyBlock> Blocks, IReadOnlyList<BehavioralBlockArgument> BlockArguments,
    BehavioralFunctionEffectStatus EffectStatus);

internal sealed record BehavioralFunctionBoundary(
    string ExactSymbol,
    string SemanticTextSha256,
    IReadOnlyList<BehavioralFunctionParameter> Parameters,
    IReadOnlyList<BehavioralFunctionResult> Results,
    IReadOnlyList<BehavioralFunctionResultSelector> Selectors,
    BehavioralFunctionBody Body);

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
        return new(
            function.ExactSymbol,
            function.SemanticTextSha256,
            Parameters(function.Parameters),
            [new BehavioralFunctionResult(0, "return", function.ReturnType)],
            [new BehavioralFunctionResultSelector(0, null, function.ReturnValue)],
            ExpressionBody(function.Instructions, [function.ReturnValue]));
    }

    public static BehavioralFunctionBoundary FromScalarControlFlow(
        BehavioralScalarControlFlowFunction function)
    {
        ArgumentNullException.ThrowIfNull(function);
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
            [new BehavioralFunctionResult(0, "return", function.ReturnType)],
            returnBlocks.Select(block => new BehavioralFunctionResultSelector(
                0, block.Id, block.Terminator.ReturnValue!)).ToArray(),
            new BehavioralFunctionBody(function.EntryBlock, function.Blocks.Select(Project).ToArray(),
                function.BlockArguments, BehavioralFunctionEffectStatus.NotEstablished));
    }

    public static BehavioralFunctionBoundary FromMultiResult(BehavioralMultiResultFunction function)
    {
        ArgumentNullException.ThrowIfNull(function);
        return new(
            function.ExactSymbol,
            function.SemanticTextSha256,
            Parameters(function.Parameters),
            function.Outputs.Select(output => new BehavioralFunctionResult(
                output.Ordinal, output.Name, output.Type)).ToArray(),
            function.Outputs.Select(output => new BehavioralFunctionResultSelector(
                output.Ordinal, null, output.Value)).ToArray(),
            ExpressionBody(function.Instructions, function.Outputs.OrderBy(output => output.Ordinal)
                .Select(output => output.Value).ToArray()));
    }

    private static BehavioralFunctionBody ExpressionBody(IReadOnlyList<BehavioralInstruction> instructions,
        IReadOnlyList<string> returnValues) => new("entry",
        [new BehavioralFunctionBodyBlock("entry", instructions, BehavioralTerminatorKind.Return,
            null, null, null, returnValues)], [], BehavioralFunctionEffectStatus.NotEstablished);

    private static BehavioralFunctionBodyBlock Project(BehavioralBasicBlock block) =>
        new(block.Id, block.Instructions, block.Terminator.Kind, block.Terminator.Condition,
            block.Terminator.TrueTarget, block.Terminator.FalseTarget,
            block.Terminator.Kind == BehavioralTerminatorKind.Return && block.Terminator.ReturnValue is not null
                ? [block.Terminator.ReturnValue] : []);

    private static IReadOnlyList<BehavioralFunctionParameter> Parameters(
        IReadOnlyList<BehavioralScalarType> parameters) => parameters
        .Select((type, ordinal) => new BehavioralFunctionParameter(ordinal, type))
        .ToArray();
}
