namespace CircuitWeave.Contracts;

/// <summary>One scalar next-state method, its current-state formal and its registered output.</summary>
public sealed record CSharpHlsStateResultV1(string RootId, string StateParameter, string OutputPort);

/// <summary>Every equation reads the same pre-edge state. Reset dominates enable on the rising edge.</summary>
public sealed record CSharpHlsTransitionV1(string ModuleName, string SemanticId, string ClockPort,
    string ResetPort, string ResetBits, string EnablePort, IReadOnlyList<CSharpHlsStateResultV1> Results)
{
    public const string Schema = "circuitweave.csharp-hls-transition-request/v1";
    public const string Profile = "hwp-clocked-sync-enable-v1";

    public void Validate(CSharpHlsCompanionSetV1 companions, string selectedRootId)
    {
        static bool Name(string? s) => s is { Length: > 0 and <= 128 } &&
            (char.IsAsciiLetter(s[0]) || s[0] == '_') &&
            s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        bool Reserve(string s) => Name(s) && names.Add(s);
        if (!Name(ModuleName) || SemanticId is not { Length: > 0 and <= 128 } ||
            SemanticId.Any(c => !char.IsAsciiLetterOrDigit(c) && c is not ('_' or '-' or '.')) ||
            !Reserve(ClockPort) || !Reserve(ResetPort) || !Reserve(EnablePort) ||
            ResetBits is not { Length: > 0 and <= 64 } || ResetBits.Any(c => c is not ('0' or '1')) ||
            Results is not { Count: >= 1 and <= 16 } || Results[0]?.RootId != selectedRootId)
            throw new InvalidDataException("Invalid synchronous transition or selected first equation.");
        HashSet<string> ids = new HashSet<string>(StringComparer.Ordinal);
        CSharpHlsCompanionRootV1? first = null;
        foreach (CSharpHlsStateResultV1? row in Results)
        {
            if (row is null || !Reserve(row.StateParameter) || !Reserve(row.OutputPort) ||
                string.IsNullOrWhiteSpace(row.RootId) || !ids.Add(row.RootId))
                throw new InvalidDataException("Duplicate or missing transition root, state, control or output.");
            CSharpHlsCompanionRootV1[] matches = companions.Roots.Where(r => r.RootId == row.RootId).ToArray();
            if (matches is not [var root] || root.ResultWidth != ResetBits.Length ||
                root.LatencyCycles != 0 || root.InitiationInterval != 1 || root.Overflow != "wrap" ||
                first is not null && (root.AssemblyName != first.AssemblyName ||
                    !root.ParameterTypes.SequenceEqual(first.ParameterTypes)))
                throw new InvalidDataException("Each result requires one compatible pure companion in the pinned assembly.");
            first ??= root;
        }
    }
}
