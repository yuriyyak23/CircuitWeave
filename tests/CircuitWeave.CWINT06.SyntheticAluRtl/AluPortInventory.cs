using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

internal static class AluPortInventory
{
    private const string ModuleName = "synthetic_selected_carry_alu";
    private static readonly (string Name, string Direction, int Width)[] ExpectedPorts =
    [
        ("a", "input", 8),
        ("b", "input", 8),
        ("choose_carry", "input", 1),
        ("result", "output", 8),
        ("cy", "output", 1),
        ("ac", "output", 1),
        ("z", "output", 1),
        ("s", "output", 1),
        ("p", "output", 1)
    ];

    private static readonly Regex ModuleStart = new(
        @"\bmodule\s+([A-Za-z_$][A-Za-z0-9_$]*)\s*\(",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    private static readonly Regex PortDeclaration = new(
        @"^(?:(input|output|inout)\s+)?(?:(wire|tri|reg|logic|bit)\s+)?(?:(signed|unsigned)\s+)?(?:\[\s*(-?\d+)\s*:\s*(-?\d+)\s*\]\s*)?([A-Za-z_$][A-Za-z0-9_$]*)$",
        RegexOptions.CultureInvariant | RegexOptions.Compiled);

    public static void Validate(string rtl)
    {
        ArgumentNullException.ThrowIfNull(rtl);
        string masked = MaskComments(rtl);
        MatchCollection modules = ModuleStart.Matches(masked);
        if (modules.Count != 1)
            Reject($"Expected exactly one module, found {modules.Count}.");

        Match module = modules[0];
        if (!string.Equals(module.Groups[1].Value, ModuleName, StringComparison.Ordinal))
            Reject($"Expected module '{ModuleName}', found '{module.Groups[1].Value}'.");

        MatchCollection endModules = Regex.Matches(masked, @"\bendmodule\b", RegexOptions.CultureInvariant);
        if (endModules.Count != 1)
            Reject($"Expected exactly one module terminator, found {endModules.Count}.");
        int contentEnd = endModules[0].Index + endModules[0].Length;
        if (!string.IsNullOrWhiteSpace(masked[..module.Index]) ||
            !string.IsNullOrWhiteSpace(masked[contentEnd..]))
            Reject("Found non-comment text outside the module.");

        int open = masked.IndexOf('(', module.Index + module.Length - 1);
        int close = FindClosingParenthesis(masked, open);
        if (close < 0)
            Reject("Module port list is not closed.");

        string headerTail = masked[(close + 1)..];
        if (!Regex.IsMatch(headerTail, @"^\s*;", RegexOptions.CultureInvariant))
            Reject("Expected an ANSI module port list followed by a semicolon.");

        string portText = masked[(open + 1)..close];
        if (string.IsNullOrWhiteSpace(portText))
            Reject("The module has no ANSI ports.");

        List<(string Name, string Direction, int Width, bool Signed, string? Range)> ports = ParsePorts(portText);
        if (ports.Count != ExpectedPorts.Length)
            Reject($"Expected {ExpectedPorts.Length} ports, found {ports.Count}.");

        for (int i = 0; i < ExpectedPorts.Length; i++)
        {
            var expected = ExpectedPorts[i];
            var actual = ports[i];
            if (!string.Equals(actual.Name, expected.Name, StringComparison.Ordinal) ||
                !string.Equals(actual.Direction, expected.Direction, StringComparison.Ordinal) ||
                actual.Width != expected.Width || actual.Signed ||
                (expected.Width == 8 ? actual.Range != "7:0" : actual.Range is not null))
            {
                Reject($"Port {i} must be {expected.Direction} {expected.Name} with width {expected.Width}; " +
                       $"found {actual.Direction} {actual.Name} with width {actual.Width}" +
                       (actual.Signed ? " and signed type." : "."));
            }
        }
    }

    public static void SelfTest(string rtl)
    {
        Validate(rtl);

        ExpectRejected(RewritePorts(rtl, parts => Swap(parts, 0, 1)), "reordered ports");
        ExpectRejected(RewritePorts(rtl, parts =>
        {
            int p = parts.FindIndex(part => Regex.IsMatch(part.Trim(), @"(?:^|\s)p$", RegexOptions.CultureInvariant));
            if (p < 0) throw new InvalidDataException("Self-test could not locate port p.");
            parts.RemoveAt(p);
        }), "missing port");
        ExpectRejected(RewritePorts(rtl, parts =>
        {
            int result = parts.FindIndex(part => Regex.IsMatch(part.Trim(), @"(?:^|\s)result$", RegexOptions.CultureInvariant));
            if (result < 0) throw new InvalidDataException("Self-test could not locate port result.");
            parts[result] = Regex.Replace(parts[result], @"\[\s*7\s*:\s*0\s*\]", "[6:0]", RegexOptions.CultureInvariant);
            if (parts[result].Contains("[6:0]", StringComparison.Ordinal) == false)
                throw new InvalidDataException("Self-test could not mutate result width.");
        }), "wrong result width");
        ExpectRejected(RewritePorts(rtl, parts => parts.Add("input extra")), "extra port");
        ExpectRejected(rtl + Environment.NewLine + "module unexpected(); endmodule" + Environment.NewLine,
            "extra module");
    }

    private static List<(string Name, string Direction, int Width, bool Signed, string? Range)> ParsePorts(string portText)
    {
        string[] declarations = portText.Split(',');
        List<(string Name, string Direction, int Width, bool Signed, string? Range)> result = new(declarations.Length);
        string? inheritedDirection = null;
        int inheritedWidth = 1;
        bool inheritedSigned = false;
        string? inheritedRange = null;

        foreach (string declaration in declarations)
        {
            string item = declaration.Trim();
            Match match = PortDeclaration.Match(item);
            if (!match.Success)
                Reject($"Unsupported or non-ANSI port declaration '{item}'.");

            string direction = match.Groups[1].Value.ToLowerInvariant();
            bool hasDirection = direction.Length != 0;
            if (hasDirection)
            {
                inheritedDirection = direction;
                inheritedWidth = 1;
                inheritedSigned = false;
                inheritedRange = null;
            }
            else
            {
                direction = inheritedDirection ?? string.Empty;
            }

            bool hasRange = match.Groups[4].Success;
            bool signed = match.Groups[3].Success && match.Groups[3].Value == "signed";
            int width = 1;
            string? range = null;
            if (hasRange)
            {
                int left = int.Parse(match.Groups[4].Value, System.Globalization.CultureInfo.InvariantCulture);
                int right = int.Parse(match.Groups[5].Value, System.Globalization.CultureInfo.InvariantCulture);
                width = checked(Math.Abs(left - right) + 1);
                range = $"{left}:{right}";
            }

            // ANSI comma groups inherit their direction and packed range when the next
            // item is a bare port name, as emitted by CIRCT for grouped declarations.
            if (!hasDirection && !hasRange && !match.Groups[2].Success && !match.Groups[3].Success)
            {
                width = inheritedWidth;
                signed = inheritedSigned;
                range = inheritedRange;
            }
            else
            {
                inheritedWidth = width;
                inheritedSigned = signed;
                inheritedRange = range;
            }

            if (direction.Length == 0)
                Reject($"Port '{match.Groups[6].Value}' has no ANSI direction.");
            result.Add((match.Groups[6].Value, direction, width, signed, range));
        }

        return result;
    }

    private static string RewritePorts(string rtl, Action<List<string>> rewrite)
    {
        string masked = MaskComments(rtl);
        MatchCollection modules = ModuleStart.Matches(masked);
        if (modules.Count != 1)
            throw new InvalidDataException("Self-test requires one module in its input.");
        int open = masked.IndexOf('(', modules[0].Index + modules[0].Length - 1);
        int close = FindClosingParenthesis(masked, open);
        if (close < 0)
            throw new InvalidDataException("Self-test could not find the end of the port list.");

        List<string> parts = masked[(open + 1)..close].Split(',').Select(part => part.Trim()).ToList();
        rewrite(parts);
        string replacement = string.Join(", ", parts);
        return rtl[..(open + 1)] + replacement + rtl[close..];
    }

    private static void Swap(List<string> parts, int first, int second)
    {
        (parts[first], parts[second]) = (parts[second], parts[first]);
    }

    private static void ExpectRejected(string rtl, string mutation)
    {
        try
        {
            Validate(rtl);
        }
        catch (InvalidDataException)
        {
            return;
        }

        throw new InvalidDataException($"Port inventory accepted the {mutation} mutation.");
    }

    private static int FindClosingParenthesis(string text, int open)
    {
        if (open < 0)
            return -1;
        int depth = 0;
        for (int i = open; i < text.Length; i++)
        {
            if (text[i] == '(') depth++;
            else if (text[i] == ')' && --depth == 0) return i;
        }
        return -1;
    }

    private static string MaskComments(string text)
    {
        StringBuilder masked = new(text);
        bool lineComment = false;
        bool blockComment = false;
        for (int i = 0; i < text.Length; i++)
        {
            if (lineComment)
            {
                if (text[i] is '\r' or '\n') lineComment = false;
                else masked[i] = ' ';
                continue;
            }
            if (blockComment)
            {
                if (text[i] == '*' && i + 1 < text.Length && text[i + 1] == '/')
                {
                    masked[i] = masked[i + 1] = ' ';
                    i++;
                    blockComment = false;
                }
                else if (text[i] is not ('\r' or '\n')) masked[i] = ' ';
                continue;
            }
            if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '/')
            {
                masked[i] = masked[i + 1] = ' ';
                i++;
                lineComment = true;
            }
            else if (text[i] == '/' && i + 1 < text.Length && text[i + 1] == '*')
            {
                masked[i] = masked[i + 1] = ' ';
                i++;
                blockComment = true;
            }
        }
        return masked.ToString();
    }

    private static void Reject(string message) => throw new InvalidDataException(message);
}
