using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Bindings;

namespace CircuitWeave.Cli;

/// <summary>Reads a bounded local compiler observation and binds supported input rows to a parsed request.</summary>
internal static class CSharpHlsLocalCaptureReader
{
    internal const string Schema = "circuitweave.local-csc-observation/v1";
    private const int MaximumBytes = 256 * 1024;
    private const int MaximumRows = 8192;
    private const int MaximumStringLength = 4096;
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 8
    };

    private sealed record Observation(string Schema, string SnapshotSha256, string SymbolSha256,
        IReadOnlyList<Row> Sources, IReadOnlyList<Row> References);
    internal sealed record Input(string Kind, string Path, long Bytes, string Sha256);
    internal sealed record Row(string Path, long Bytes, string Sha256);

    internal static void Verify(ReadOnlyMemory<byte> bytes, string pin, string snapshotSha256,
        CSharpHlsSnapshotV1 snapshot, HardwareBindingSource selectedSource, CancellationToken token,
        Input[]? inputs = null, Row[]? outputs = null)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ArgumentNullException.ThrowIfNull(selectedSource);
        if (bytes.Length is < 1 or > MaximumBytes || !IsSha(pin) || !IsSha(snapshotSha256) ||
            !CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes.Span), Convert.FromHexString(pin)))
            throw new InvalidDataException("Local compiler observation size or digest is invalid.");
        token.ThrowIfCancellationRequested();
        Observation observation;
        try
        {
            observation = JsonSerializer.Deserialize<Observation>(bytes.Span, Options)
                ?? throw new InvalidDataException("Local compiler observation is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Local compiler observation schema is invalid.", exception);
        }
        if (observation.Schema != Schema || observation.Sources is not { Count: > 0 and <= MaximumRows } ||
            observation.References is not { Count: > 0 and <= MaximumRows } ||
            observation.SnapshotSha256 != snapshotSha256 ||
            !IsSha(observation.SymbolSha256) || observation.SymbolSha256 != selectedSource.SymbolDigest ||
            snapshot.Sources is null || snapshot.MetadataReferences is null ||
            snapshot.ProjectReferences is { Count: > 0 } || (inputs is null) != (outputs is null) ||
            inputs is null && (snapshot.GeneratorInputs is not null || snapshot.GeneratedSources is not null ||
                snapshot.GeneratorObservation is not null))
            throw new InvalidDataException("Local compiler observation does not match the supported request shape.");

        var generated = new HashSet<string>(StringComparer.Ordinal);
        if (inputs is not null && outputs is not null)
        {
            var expected = snapshot.GeneratorInputs;
            if (inputs.Any(x => x.Kind is not ("analyzer" or "additionalFile" or "analyzerConfig" or "embeddedFile")))
                throw new InvalidDataException("Unknown auxiliary compiler input.");
            Match("analyzer", expected?.Analyzers);
            Match("additionalFile", expected?.AdditionalFiles);
            Match("analyzerConfig", expected?.AnalyzerConfigs);
            Match("embeddedFile", expected?.EmbeddedFiles);
            void Match(string kind, IReadOnlyList<CSharpHlsSnapshotFileV1>? files) =>
                VerifyRows(inputs.Where(x => x.Kind == kind).Select(x => new Row(x.Path, x.Bytes, x.Sha256)).ToArray(),
                    files ?? [], kind, token);

            var remaining = new Dictionary<string, Row>(StringComparer.Ordinal);
            foreach (var row in outputs)
                if (row.Path is not { Length: > 0 and <= MaximumStringLength } ||
                    !remaining.TryAdd(row.Path.Replace('\\', '/'), row))
                    throw new InvalidDataException("Invalid generated output inventory.");
            var files = snapshot.Sources.ToDictionary(x => x.Path, StringComparer.Ordinal);
            foreach (var output in snapshot.GeneratedSources ?? [])
            {
                token.ThrowIfCancellationRequested();
                var parts = output.GeneratorTypeIdentity.Split("::", StringSplitOptions.None);
                if (parts.Length != 2 || parts.Any(string.IsNullOrEmpty) ||
                    output.GeneratorTypeIdentity.IndexOfAny(['/', '\\']) >= 0 ||
                    !remaining.Remove($"{parts[0]}/{parts[1]}/{output.HintName}", out var actual) ||
                    !generated.Add(output.Path) || !files.TryGetValue(output.Path, out var file) ||
                    expected is null || !expected.Analyzers.Any(a => a.Path == output.AnalyzerPath && a.Sha256 == output.AnalyzerSha256))
                    throw new InvalidDataException("Generated source identity differs from the Local capture.");
                VerifyRows([actual with { Path = output.Path }], [file], "generated", token);
            }
            if (remaining.Count != 0 || snapshot.GeneratorObservation is { } observationInfo &&
                observationInfo.GeneratedSourceCount != outputs.Length)
                throw new InvalidDataException("Generated source count differs from the Local capture.");
        }
        VerifyRows(observation.Sources, snapshot.Sources.Where(x => !generated.Contains(x.Path)).ToArray(), "source", token);
        VerifyRows(observation.References, snapshot.MetadataReferences, "reference", token);
    }

    private static void VerifyRows(IReadOnlyList<Row> observed, IReadOnlyList<CSharpHlsSnapshotFileV1> expected,
        string kind, CancellationToken token)
    {
        if (observed.Count != expected.Count)
            throw new InvalidDataException($"Local compiler {kind} inventory count differs from the request snapshot.");
        for (int index = 0; index < observed.Count; index++)
        {
            token.ThrowIfCancellationRequested();
            Row row = observed[index];
            CSharpHlsSnapshotFileV1 file = expected[index];
            if (row is null || row.Path is not { Length: > 0 and <= MaximumStringLength } ||
                row.Path.Any(char.IsControl) || row.Bytes < 0 || !IsSha(row.Sha256) ||
                !IsSha(file.Sha256) || !StringComparer.Ordinal.Equals(row.Path.Replace('\\', '/'), file.Path.Replace('\\', '/')) ||
                !StringComparer.OrdinalIgnoreCase.Equals(row.Sha256, file.Sha256))
                throw new InvalidDataException($"Local compiler {kind} row differs from the ordered request snapshot.");
            byte[] expectedBytes = Convert.FromBase64String(file.Base64);
            if (row.Bytes != expectedBytes.LongLength ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(expectedBytes), Convert.FromHexString(row.Sha256)))
                throw new InvalidDataException($"Local compiler {kind} bytes differ from the request snapshot.");
        }
    }

    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
