using System.Text;
using Microsoft.CodeAnalysis.Text;

namespace CircuitWeave.Cli;

/// <summary>Maps a captured C# source UTF-16 offset to Roslyn-compatible one-based coordinates.</summary>
public static class CSharpHlsSourcePositionV1
{
    /// <summary>Returns the one-based line and UTF-16 column at a source offset.</summary>
    public static (int Line, int Column) At(string sourceText, int sourceSpanStart)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        return At(SourceText.From(sourceText, Encoding.UTF8), sourceSpanStart);
    }

    /// <summary>Returns one-based coordinates using an already-created immutable Roslyn source text.</summary>
    public static (int Line, int Column) At(SourceText sourceText, int sourceSpanStart)
    {
        ArgumentNullException.ThrowIfNull(sourceText);
        if ((uint)sourceSpanStart > (uint)sourceText.Length)
            throw new ArgumentOutOfRangeException(nameof(sourceSpanStart));

        Microsoft.CodeAnalysis.Text.LinePosition position = sourceText.Lines.GetLinePosition(sourceSpanStart);
        return (position.Line + 1, position.Character + 1);
    }

    /// <summary>Returns whether coordinates match the Roslyn source position at the given offset.</summary>
    public static bool Matches(string sourceText, int sourceSpanStart, int line, int column)
    {
        if (string.IsNullOrEmpty(sourceText) || line < 1 || column < 1 ||
            (uint)sourceSpanStart > (uint)sourceText.Length)
            return false;

        (int expectedLine, int expectedColumn) = At(sourceText, sourceSpanStart);
        return line == expectedLine && column == expectedColumn;
    }

    /// <summary>Returns whether coordinates match an already-created immutable Roslyn source text.</summary>
    public static bool Matches(SourceText sourceText, int sourceSpanStart, int line, int column)
    {
        if (sourceText is null || line < 1 || column < 1 ||
            (uint)sourceSpanStart > (uint)sourceText.Length)
            return false;

        (int expectedLine, int expectedColumn) = At(sourceText, sourceSpanStart);
        return line == expectedLine && column == expectedColumn;
    }
}
