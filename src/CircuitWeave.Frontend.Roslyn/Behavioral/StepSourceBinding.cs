using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>
/// Binds the exact Cpu.Step caller and its ProcessOp edge without lowering any opcode.
/// The interrupt and halt paths remain explicit refusals for this bounded slice.
/// </summary>
internal static class StepSourceBinding
{
    internal static PinnedStep Bind(Compilation compilation, IMethodSymbol method,
        IReadOnlyDictionary<string, string> pins, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(pins);
        token.ThrowIfCancellationRequested();

        if (method.GetDocumentationCommentId() != PinnedStep.StepDocumentationId ||
            method.IsStatic || method.IsGenericMethod || method.IsVararg || method.IsExtern ||
            method.ReturnType.SpecialType != SpecialType.System_Int32 ||
            method.Parameters is not [{ RefKind: RefKind.None } parameter] ||
            parameter.Type.ToDisplayString() != "emu8080.Core.Memory" ||
            method.DeclaringSyntaxReferences is not [var declaration])
            throw Invalid("Expected the pinned Cpu.Step(Memory) method body.");

        if (declaration.GetSyntax(token) is not Microsoft.CodeAnalysis.CSharp.Syntax.MethodDeclarationSyntax syntax ||
            compilation.GetSemanticModel(syntax.SyntaxTree).GetOperation(syntax, token)
                is not IMethodBodyOperation body)
            throw Invalid("Expected the pinned Cpu.Step(Memory) method body.");

        string stepPath = Normalize(declaration.SyntaxTree.FilePath);
        string stepPin = RequirePin(pins, stepPath, "Cpu.Step source pin");
        IInvocationOperation[] invocations = body.DescendantsAndSelf()
            .OfType<IInvocationOperation>().ToArray();
        IInvocationOperation[] processCalls = invocations.Where(call =>
            call.TargetMethod.Name == PinnedStep.ProcessOpName &&
            call.TargetMethod.GetDocumentationCommentId() is { } id &&
            id.StartsWith("M:emu8080.Core.Cpu.ProcessOp(", StringComparison.Ordinal)).ToArray();
        if (processCalls is not [var processCall])
            throw Invalid("Cpu.Step must contain exactly one normal ProcessOp call.");

        IMethodSymbol process = processCall.TargetMethod;
        if (process.IsStatic || process.IsGenericMethod || process.ReturnType.SpecialType != SpecialType.System_Int32 ||
            process.DeclaredAccessibility != Accessibility.Private ||
            process.Parameters is not [{ RefKind: RefKind.None } memory, { RefKind: RefKind.None } location] ||
            memory.Type.ToDisplayString() != "emu8080.Core.Memory" ||
            location.Type.SpecialType != SpecialType.System_UInt16 ||
            process.DeclaringSyntaxReferences is not [var processDeclaration])
            throw Invalid("ProcessOp is not the exact private bounded dispatch helper.");

        if (processCall.Arguments is not [
                { Value: IParameterReferenceOperation { Parameter.Ordinal: 0 } },
                { Value: IPropertyReferenceOperation { Property.Name: "ProgramCounter",
                    Instance: IPropertyReferenceOperation { Property.Name: "Registers",
                        Instance: IInstanceReferenceOperation } } }])
            throw Invalid("ProcessOp must receive Memory and Cpu.Registers.ProgramCounter.");

        // Keep the normal retirement boundary structural. The existing bounded
        // ProcessOp binder verifies the accepted 0x32 -> STA edge, while opcode
        // execution and state publication remain owned by the evaluator.
        ProcessOpSourceBinding.Bind(compilation, process, token);

        IReturnOperation[] returns = body.DescendantsAndSelf().OfType<IReturnOperation>().ToArray();
        IReturnOperation normalReturn = returns.SingleOrDefault(item =>
            item.ReturnedValue is ILocalReferenceOperation local && local.Local.Name == "cycles")
            ?? throw Invalid("Cpu.Step must commit the ProcessOp result through local cycles.");

        bool hasInterruptQueue = invocations.Any(call => call.TargetMethod.Name == "TryDequeue");
        bool hasHaltGuard = body.DescendantsAndSelf().OfType<IReturnOperation>().Any(item =>
            item.ReturnedValue?.ConstantValue is { HasValue: true, Value: 4 });
        string processPath = Normalize(processDeclaration.SyntaxTree.FilePath);
        string processPin = RequirePin(pins, processPath, "Cpu.ProcessOp source pin");
        string digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            string.Join("|", stepPin, processPin).ToLowerInvariant())));

        return new PinnedStep(method, process, processCall, normalReturn, stepPath, stepPin,
            processPath, processPin, digest,
            hasInterruptQueue
                ? "Cpu.Step interrupt delivery is outside the bounded ProcessOp retirement contract."
                : "Cpu.Step interrupt state is not present in the pinned source.",
            hasHaltGuard
                ? "Cpu.Step halted-state return is outside the bounded ProcessOp retirement contract."
                : "Cpu.Step halted-state guard is not present in the pinned source.");
    }

    private static InvalidDataException Invalid(string message) => new(message);

    private static string RequirePin(IReadOnlyDictionary<string, string> pins, string path, string label)
    {
        if (!pins.TryGetValue(path, out string? pin) ||
            pin is not { Length: 64 } || !pin.All(Uri.IsHexDigit))
            throw Invalid($"{label} is absent or not a SHA-256 digest.");
        return pin.ToLowerInvariant();
    }

    private static string Normalize(string path) => path.Replace('\\', '/');
}
