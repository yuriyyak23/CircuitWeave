using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal enum BehavioralHelperFault { Unknown, TotalNonThrowing, MayThrow }

internal sealed record BehavioralHelperCall(int Order, string Symbol, string SemanticTextSha256,
    BehavioralHelperFault Fault, string ResultValueId, IReadOnlyList<string> OperandValueIds)
    : BehavioralEffectOperation(Order);

// A closed diagnostic refinement of one straight-line scalar BIR shape. No user-supplied
// purity flag, arbitrary delegate, or inference about the enclosing stateful method.
internal sealed class BehavioralHelperBinding
{
    private BehavioralHelperBinding(string symbol, string hash) =>
        (Symbol, SemanticTextSha256) = (symbol, hash);

    public string Symbol { get; }
    public string SemanticTextSha256 { get; }

    public static BehavioralHelperBinding? Bind(Compilation compilation, IMethodSymbol method)
    {
        if (compilation.Options.CheckOverflow || !method.IsStatic ||
            method.GetDocumentationCommentId() is not string symbol ||
            method.ContainingType.GetMembers().Any(member => member is IFieldSymbol ||
                member is IMethodSymbol { MethodKind: MethodKind.StaticConstructor }) ||
            compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            return null;

        var body = new RoslynBehavioralScalarBuilder().Build(compilation, method).Function;
        BehavioralScalarType word = new("ushort", 16, false, false);
        BehavioralScalarType integer = new("int", 32, true, false);
        if (body is null || body.Parameters is not [var parameter] || parameter != word ||
            body.ReturnType != word || body.Instructions is not
            [
                { Opcode: BehavioralOpcode.Argument, ArgumentOrdinal: 0 } arg,
                { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.ZeroExtend } wide,
                { Opcode: BehavioralOpcode.Constant } one,
                { Opcode: BehavioralOpcode.Add } add,
                { Opcode: BehavioralOpcode.Convert, ConversionKind: BehavioralConversionKind.Truncate } narrow
            ] || arg.Type != word || wide.Type != integer || one.Type != integer ||
            one.ConstantBits != 1 || add.Type != integer || narrow.Type != word ||
            !wide.Operands.SequenceEqual([arg.Result]) ||
            !add.Operands.SequenceEqual([wide.Result, one.Result]) ||
            !narrow.Operands.SequenceEqual([add.Result]) || body.ReturnValue != narrow.Result)
            return null;

        // Zero-extended u16 + 1 fits i32 for every input. Only the final conversion wraps.
        return new(symbol, body.SemanticTextSha256);
    }

    public BehavioralEffectCompute? Resolve(BehavioralHelperCall call) =>
        call.Symbol == Symbol && call.SemanticTextSha256 == SemanticTextSha256 &&
        call.Fault == BehavioralHelperFault.TotalNonThrowing
            ? new(call.Order, BehavioralEffectComputeOpcode.IncrementU16Unchecked,
                call.ResultValueId, call.OperandValueIds)
            : null;
}
