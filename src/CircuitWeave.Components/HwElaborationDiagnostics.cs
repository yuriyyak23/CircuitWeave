using CircuitWeave.Contracts;

namespace CircuitWeave.Components;

/// <summary>Stable bounded elaboration refusal codes. None of these codes grants RTL admission.</summary>
public static class HwElaborationCodes
{
    public const string Context = "CWP0401";
    public const string InvalidName = "CWP0402";
    public const string DuplicateSymbol = "CWP0403";
    public const string TypeMismatch = "CWP0404";
    public const string DuplicateDriver = "CWP0405";
    public const string DanglingSignal = "CWP0406";
    public const string CombinationalCycle = "CWP0407";
    public const string InstanceTopology = "CWP0408";
    public const string Frozen = "CWP0409";
    public const string Budget = "CWP0410";
    public const string UnsupportedTemporal = "CWP0411";
    public const string UnsupportedConversion = "CWP0412";
    public const string SemanticRefused = "CWP0413";
}

public sealed class HwElaborationException : InvalidOperationException
{
    public string Code { get; }
    public IReadOnlyList<HwDiagnostic> Diagnostics { get; }

    public HwElaborationException(string code, string reason, IReadOnlyList<HwDiagnostic>? diagnostics = null)
        : base(code + ": " + reason)
    {
        Code = code;
        // Never expose a mutable upstream diagnostic list through a refusal.
        // The scalar validator/structural preflight may hand us a List or array.
        HwDiagnostic[]? snapshot = diagnostics?.ToArray();
        if (snapshot is null || snapshot.Length == 0)
            snapshot = new[] { new HwDiagnostic(code, HwDiagnosticSeverity.Error, reason) };
        Diagnostics = Array.AsReadOnly(snapshot);
    }
}
