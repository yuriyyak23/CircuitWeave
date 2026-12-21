using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis.Text;

namespace CircuitWeave.Cli;

internal sealed record CSharpHlsSourceHwirRootIdentityV1(
    string SourcePath, string SourceSha256, int DeclarationStart, int DeclarationLength,
    string SourceSymbol, string SymbolIdentitySha256);

/// <summary>Checks published source-to-HWIR rows against the pinned source and canonical HWIR bytes.</summary>
internal static class CSharpHlsSourceHwirMappingValidatorV1
{
    internal static (string Status, CSharpHlsSourceHwirMappingV1[] Rows, int Omitted) Validate(
        IReadOnlyList<CSharpHlsSourceHwirMappingV1> rows, int omitted,
        ReadOnlySpan<byte> canonicalHwirBytes, string canonicalHwirSha256,
        IReadOnlyDictionary<string, (byte[] Bytes, string AssemblyName)> capturedSources,
        CSharpHlsSourceHwirRootIdentityV1 selectedRoot)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(capturedSources);

        if (selectedRoot is null || string.IsNullOrEmpty(selectedRoot.SourcePath) ||
            !Digest(selectedRoot.SourceSha256) || selectedRoot.DeclarationStart < 0 ||
            selectedRoot.DeclarationLength < 1 || string.IsNullOrEmpty(selectedRoot.SourceSymbol) ||
            !Digest(selectedRoot.SymbolIdentitySha256) ||
            omitted < 0 || omitted > 100_000 || !Digest(canonicalHwirSha256) ||
            !string.Equals(Sha256(canonicalHwirBytes), canonicalHwirSha256, StringComparison.OrdinalIgnoreCase))
            return Unmapped(rows.Count, omitted);
        if (rows.Count == 0)
            return ("Unmapped", [], omitted);

        HwDesign design;
        try { design = new CanonicalHwirSerializer().Deserialize(canonicalHwirBytes); }
        catch (Exception ex) when (ex is InvalidDataException or FormatException or ArgumentException or InvalidOperationException)
        {
            return Unmapped(rows.Count, omitted);
        }

        Dictionary<(string Kind, string Id), List<HwSourceOrigin?>> endpoints = [];
        foreach (HwModule module in design.Modules)
        {
            AddEndpoint("module", module.Id, module.Origin);
            foreach (HwNode node in module.Nodes)
                AddEndpoint("node", module.Id + ":" + node.Id, node.Origin);
        }

        bool selectedRootMapped = false;
        Dictionary<string, (string Sha, SourceText Text)> files = new(StringComparer.Ordinal);
        foreach (CSharpHlsSourceHwirMappingV1 row in rows)
        {
            if (row is null || string.IsNullOrEmpty(row.SourcePath) ||
                string.IsNullOrEmpty(row.HwirElementKind) || string.IsNullOrEmpty(row.HwirElementId) ||
                !Digest(row.SourceSha256) || !Digest(row.SourceSpanSha256) || !Digest(row.CanonicalHwirSha256) ||
                !string.Equals(row.CanonicalHwirSha256, canonicalHwirSha256, StringComparison.OrdinalIgnoreCase) ||
                !endpoints.TryGetValue((row.HwirElementKind, row.HwirElementId), out List<HwSourceOrigin?>? matches) ||
                matches.Count != 1 || matches[0] is not { } origin ||
                !capturedSources.TryGetValue(row.SourcePath, out (byte[] Bytes, string AssemblyName) source) ||
                source.Bytes is null || !OriginMatches(row, origin, source.AssemblyName))
                return Unmapped(rows.Count, omitted);

            if (!files.TryGetValue(row.SourcePath, out (string Sha, SourceText Text) file))
            {
                string sha = Sha256(source.Bytes);
                if (!string.Equals(sha, row.SourceSha256, StringComparison.OrdinalIgnoreCase))
                    return Unmapped(rows.Count, omitted);
                try { file = (sha, SourceText.From(PinnedRoslynCandidateInputs.DecodeUtf8Source(source.Bytes), Encoding.UTF8)); }
                catch (DecoderFallbackException) { return Unmapped(rows.Count, omitted); }
                files.Add(row.SourcePath, file);
            }
            if (!string.Equals(file.Sha, row.SourceSha256, StringComparison.OrdinalIgnoreCase) || !SpanMatches(row, file.Text))
                return Unmapped(rows.Count, omitted);

            if (string.Equals(row.SourceRole, HwSourceRole.Primary.ToString(), StringComparison.Ordinal))
            {
                if (!string.Equals(row.SourcePath, selectedRoot.SourcePath, StringComparison.Ordinal) ||
                    !string.Equals(row.SourceSha256, selectedRoot.SourceSha256, StringComparison.OrdinalIgnoreCase) ||
                    row.SourceSpanStart < selectedRoot.DeclarationStart ||
                    (long)row.SourceSpanStart + row.SourceSpanLength >
                        (long)selectedRoot.DeclarationStart + selectedRoot.DeclarationLength ||
                    !string.Equals(row.SourceSymbol, selectedRoot.SourceSymbol, StringComparison.Ordinal) ||
                    !string.Equals(row.SourceIdentitySha256, selectedRoot.SymbolIdentitySha256, StringComparison.OrdinalIgnoreCase))
                    return Unmapped(rows.Count, omitted);
                selectedRootMapped = true;
            }
        }

        return selectedRootMapped ? ("Partial", rows.ToArray(), omitted) : Unmapped(rows.Count, omitted);

        void AddEndpoint(string kind, string id, HwSourceOrigin? origin)
        {
            if (!endpoints.TryGetValue((kind, id), out List<HwSourceOrigin?>? origins))
                endpoints.Add((kind, id), origins = []);
            origins.Add(origin);
        }
    }

    private static bool OriginMatches(CSharpHlsSourceHwirMappingV1 row, HwSourceOrigin origin,
        string assemblyName) =>
        string.Equals(origin.Path, row.SourcePath, StringComparison.Ordinal) &&
        string.Equals(origin.Assembly, assemblyName, StringComparison.Ordinal) &&
        string.Equals(origin.Type + "." + origin.Member, row.SourceSymbol, StringComparison.Ordinal) &&
        string.Equals(origin.IdentityDigest, row.SourceIdentitySha256, StringComparison.OrdinalIgnoreCase) &&
        string.Equals(origin.Role.ToString(), row.SourceRole, StringComparison.Ordinal) &&
        origin.SpanStart == row.SourceSpanStart && origin.SpanLength == row.SourceSpanLength &&
        origin.Line == row.SourceLine && origin.Column == row.SourceColumn;

    private static bool SpanMatches(CSharpHlsSourceHwirMappingV1 row, SourceText text)
    {
        if (row.SourceSpanStart < 0 || row.SourceSpanLength < 1 || row.SourceSpanStart > text.Length ||
            row.SourceSpanLength > text.Length - row.SourceSpanStart ||
            !CSharpHlsSourcePositionV1.Matches(text, row.SourceSpanStart, row.SourceLine, row.SourceColumn))
            return false;

        string span = text.ToString(new TextSpan(row.SourceSpanStart, row.SourceSpanLength));
        return string.Equals(Sha256(Encoding.UTF8.GetBytes(span)), row.SourceSpanSha256,
            StringComparison.OrdinalIgnoreCase);
    }

    private static (string Status, CSharpHlsSourceHwirMappingV1[] Rows, int Omitted) Unmapped(
        int rejectedRows, int omitted) =>
        ("Unmapped", [], (int)Math.Min(100_000L, (long)Math.Max(0, omitted) + rejectedRows));

    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static string Sha256(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
