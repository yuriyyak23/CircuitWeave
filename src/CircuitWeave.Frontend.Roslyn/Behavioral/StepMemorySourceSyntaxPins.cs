using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CircuitWeave.Frontend.Roslyn;

// Syntax evidence only; this does not establish symbol identity.
internal static class StepMemorySourceSyntaxPins
{
    internal static bool Matches(IReadOnlyList<StepMemorySourceFilePin> pins,
        ImmutableArray<StepMemoryBirEffect> effects, CancellationToken token)
    {
        if (pins.Count is < 1 or > 4) return false;
        var files = new Dictionary<string, (string Sha, SyntaxNode Root)>(StringComparer.Ordinal);
        try
        {
            foreach (var pin in pins)
            {
                token.ThrowIfCancellationRequested();
                if (pin is null || string.IsNullOrEmpty(pin.Path) || pin.Path.Contains('\\') ||
                    pin.Path.Contains('\0') || pin.Path.Split('/').Any(p => p is "" or "." or "..") ||
                    pin.Bytes.IsDefaultOrEmpty || pin.Bytes.Length > 65536 || pin.Sha256 is not { Length: 64 } ||
                    pin.Sha256.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')) ||
                    Convert.ToHexStringLower(SHA256.HashData(pin.Bytes.AsSpan())) != pin.Sha256) return false;
                var bytes = pin.Bytes.AsSpan();
                if (bytes.Length >= 3 && bytes[0] == 0xef && bytes[1] == 0xbb && bytes[2] == 0xbf) bytes = bytes[3..];
                string text = new UTF8Encoding(false, true).GetString(bytes);
                var tree = CSharpSyntaxTree.ParseText(text, path: pin.Path, cancellationToken: token);
                if (tree.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error) ||
                    !files.TryAdd(pin.Path, (pin.Sha256, tree.GetRoot(token)))) return false;
            }
            for (int i = 0; i < effects.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var effect = effects[i];
                if (!files.TryGetValue(effect.SourcePath, out var file) || file.Sha != effect.SourceSha256 ||
                    effect.SourceStart < 0 || effect.SourceLength <= 0 ||
                    effect.SourceStart > file.Root.FullSpan.End - effect.SourceLength) return false;
                var nodes = file.Root.DescendantNodesAndSelf().Where(n => n.Span.Start == effect.SourceStart && n.Span.Length == effect.SourceLength &&
                    (i < 3 ? n is ElementAccessExpressionSyntax : n is AssignmentExpressionSyntax a &&
                        a.IsKind(SyntaxKind.SimpleAssignmentExpression) && a.Left is ElementAccessExpressionSyntax)).Take(2).ToArray();
                if (nodes.Length != 1) return false;
                if (i < 3 && nodes[0].Parent is AssignmentExpressionSyntax assignment && assignment.Left == nodes[0]) return false;
            }
            return true;
        }
        catch (DecoderFallbackException) { return false; }
    }
}
