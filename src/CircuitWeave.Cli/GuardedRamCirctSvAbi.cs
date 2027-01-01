using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Checks the bounded ANSI interface emitted for a guarded RAM probe.</summary>
internal static class GuardedRamCirctSvAbi
{
    private static readonly Regex ModuleHeader = new(
        @"(?m)^[ \t]*module[ \t]+(?<name>[A-Za-z_][A-Za-z0-9_$]*)[ \t]*\(",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    private static readonly Regex PortDeclaration = new(
        @"\A\s*(?:(?<direction>input|output)\s+(?:(?:wire|logic)\s+)?(?:(?:signed|unsigned)\s+)?(?:\[\s*(?<msb>[0-9]{1,3})\s*:\s*(?<lsb>[0-9]{1,3})\s*\]\s*)?)?(?<name>[A-Za-z_][A-Za-z0-9_$]*)\s*\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal static void RequireMatch(string text, string top, IReadOnlyList<ExternalSimulationPort> expected)
    {
        static InvalidDataException Invalid() => new("Invalid CIRCT write probe SystemVerilog interface.");

        if (text.Length is < 1 or > 1_048_576 || expected.Count is < 1 or > 64)
            throw Invalid();

        string source = RemoveComments(text);
        MatchCollection headers = ModuleHeader.Matches(source);
        if (headers.Count != 1 || headers[0].Groups["name"].Value != top)
            throw Invalid();

        int start = headers[0].Index + headers[0].Length;
        int end = source.IndexOf(')', start);
        if (end < 0 || end - start > 16_384 ||
            !source.AsSpan(end + 1).TrimStart().StartsWith(";", StringComparison.Ordinal))
            throw Invalid();

        string[] declarations = source[start..end].Split(',');
        if (declarations.Length != expected.Count)
            throw Invalid();

        var remaining = new Dictionary<string, ExternalSimulationPort>(StringComparer.Ordinal);
        foreach (var port in expected)
            if (!remaining.TryAdd(port.Name, port)) throw Invalid();

        ExternalSimulationDirection? direction = null;
        int width = 0;
        foreach (string declaration in declarations)
        {
            Match match = PortDeclaration.Match(declaration);
            if (!match.Success) throw Invalid();
            if (match.Groups["direction"].Success)
            {
                direction = match.Groups["direction"].Value == "input"
                    ? ExternalSimulationDirection.Input : ExternalSimulationDirection.Output;
                width = 1;
                if (match.Groups["msb"].Success)
                {
                    if (!int.TryParse(match.Groups["msb"].Value, out int msb) ||
                        !int.TryParse(match.Groups["lsb"].Value, out int lsb) || lsb != 0 || msb >= 64)
                        throw Invalid();
                    width = msb + 1;
                }
            }
            // A bare identifier inherits the preceding ANSI declaration's direction and width.
            if (direction is null || !remaining.Remove(match.Groups["name"].Value, out var port) ||
                port.Direction != direction || port.Width != width)
                throw Invalid();
        }
        if (remaining.Count != 0) throw Invalid();
    }

    private static string RemoveComments(string text)
    {
        var source = new StringBuilder(text.Length);
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] != '/' || i + 1 >= text.Length)
            {
                source.Append(text[i]);
                continue;
            }
            if (text[i + 1] == '/')
            {
                while (i + 1 < text.Length && text[i + 1] is not ('\r' or '\n')) i++;
                source.Append(' ');
            }
            else if (text[i + 1] == '*')
            {
                int end = text.IndexOf("*/", i + 2, StringComparison.Ordinal);
                if (end < 0) throw new InvalidDataException("Unterminated SystemVerilog comment.");
                source.Append(' ');
                for (int j = i + 2; j < end; j++)
                    if (text[j] is '\r' or '\n') source.Append(text[j]);
                i = end + 1;
            }
            else source.Append(text[i]);
        }
        return source.ToString();
    }
}
