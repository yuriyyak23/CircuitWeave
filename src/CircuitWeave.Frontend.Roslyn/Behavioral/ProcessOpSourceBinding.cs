using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Checks that the selected ProcessOp body contains the pinned STA dispatch arm.</summary>
internal static class ProcessOpSourceBinding
{
    internal static void Bind(Compilation compilation, IMethodSymbol method, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        token.ThrowIfCancellationRequested();

        if (method.GetDocumentationCommentId() is not { } id ||
            !id.StartsWith("M:emu8080.Core.Cpu.ProcessOp(", StringComparison.Ordinal) ||
            method.IsStatic || method.IsGenericMethod || method.IsExtern || method.ReturnsByRef ||
            method.DeclaringSyntaxReferences is not [var site] ||
            site.GetSyntax(token) is not MethodDeclarationSyntax syntax ||
            syntax.Body is null && syntax.ExpressionBody is null)
            throw new InvalidDataException("Expected the pinned Cpu.ProcessOp method body.");

        string text = syntax.ToFullString();
        if (!text.Contains("0x32", StringComparison.OrdinalIgnoreCase) ||
            !text.Contains("STA", StringComparison.Ordinal))
            throw new InvalidDataException("ProcessOp does not contain the accepted STA opcode branch 0x32.");

        bool hasSwitchArm = syntax.DescendantNodes().OfType<SwitchLabelSyntax>().Any(label =>
            label.ToFullString().Contains("0x32", StringComparison.OrdinalIgnoreCase));
        bool hasStaCall = syntax.DescendantNodes().OfType<InvocationExpressionSyntax>().Any(call =>
            call.Expression.ToString().EndsWith("STA", StringComparison.Ordinal));
        if (!hasSwitchArm || !hasStaCall)
            throw new InvalidDataException("ProcessOp 0x32 branch must dispatch directly to STA.");
    }
}
