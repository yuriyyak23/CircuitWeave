using System.Text.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private static readonly JsonSerializerOptions LocalCaptureJson = new(JsonSerializerOptions.Web)
    {
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 12
    };

    private sealed record LocalAttempt(string Schema, Guid InvocationId, Guid AttemptId, string RequestSha256,
        string ProjectPath, string SdkVersion, string TargetFramework, string Configuration, string? RuntimeIdentifier,
        string ResponseSha256, string BinlogSha256, long BinlogBytes, string ProjectionSha256, JsonElement Observation,
        RestoreFile? AssetsFile = null, RestoreFile? LockFile = null, LocalExtras? Extras = null);
    private sealed record LocalExtras(string ProjectSha256, string ReceiptSha256, Auxiliary[] Inputs, LocalOutput[] Outputs);
    private sealed record Auxiliary(string Kind, string PhysicalPath, string Path, long Bytes, string Sha256);
    private sealed record LocalOutput(string Path, long Bytes, string Sha256);
    private sealed record RestoreFile(string Path, string Sha256);

    private sealed record LocalImportProjection(string Schema, string RawBinlogSha256, long RawBytes,
        string Closure, LocalImport[] Imports, EmbeddedImport[]? EmbeddedImports = null,
        CscTaskInputs[]? CscInputs = null, EvaluationProperty[]? EvaluationProperties = null,
        AssemblyLoad[]? LoadedAssemblies = null);
    private sealed record EmbeddedImport(string ArchivePath, long Bytes, string Sha256);
    private sealed record CscTaskInputs(string Project, string[] Analyzers);
    private sealed record EvaluationProperty(string Project, string Name, string Value);
    private sealed record AssemblyLoad(string Path, Guid Mvid, string Context);
    private sealed record LocalImport(int Order, int NodeId, int ProjectContextId,
        string ImportingProject, string ImportedProject, bool Ignored);

    internal static async Task<int> VerifyLocalCaptureAsync(string[] args)
    {
        if (args is not [_, _, "--request", var path, "--request-sha256", var pin,
                "--observation", var observation, "--observation-sha256", var observationPin, .. var tail] ||
            tail is not ([] or ["--import-projection", _]))
        {
            Console.Error.WriteLine("Usage: csharp-hls verify-local-capture --request <file> --request-sha256 <sha256> --observation <file> --observation-sha256 <sha256> [--import-projection <file>]");
            return 2;
        }

        using var lifetime = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; lifetime.Cancel(); };
        Console.CancelKeyPress += cancel;
        try
        {
            var token = lifetime.Token;
            byte[] requestBytes = await ReadRequestAsync(path, token).ConfigureAwait(false);
            var parsed = CSharpHlsRequestReaderV2.ReadForProduction(requestBytes, pin, out var transition, token);
            if (parsed.Status != "Ready" || parsed.Request is not { } request || parsed.Inputs is null ||
                parsed.SelectedRoot is not { } root || parsed.SnapshotDigest is not { } snapshot ||
                transition is not null || parsed.RamTransition is not null || parsed.PackedTransition is not null ||
                request.Toolchain.RoslynVersion != typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation)
                    .Assembly.GetName().Version?.ToString())
                throw new InvalidDataException("Local comparison requires an admitted scalar request and matching Roslyn.");

            var toolchain = new HwToolchainIdentity(request.Toolchain.SdkVersion, request.Toolchain.LanguageVersion,
                request.ProfileId, request.Toolchain.BackendId, request.Toolchain.RoslynVersion);
            var resolution = CSharpHlsCompanionResolverV1.Resolve(Convert.FromBase64String(request.Companion.Base64),
                snapshot, request.SourceIdentity.Repository, request.SourceIdentity.Commit, parsed.Inputs, toolchain, token);
            var selected = resolution.Bindings.SingleOrDefault(binding => binding.BindingId == root.RootId)
                ?? throw new InvalidDataException("The selected source symbol did not resolve.");
            byte[] index = await ReadRequestAsync(observation, token, 256 * 1024).ConfigureAwait(false);
            LocalAttempt? attempt = null;
            int? embeddedImportsMatched = null;
            if (tail is [_, var importPath])
            {
                if (!LocalDigestMatches(index, observationPin))
                    throw new InvalidDataException("Local attempt digest differs from its independent pin.");
                attempt = JsonSerializer.Deserialize<LocalAttempt>(index, LocalCaptureJson);
                if (attempt is not { Schema: "circuitweave.local-compiler-attempt/v1" or "circuitweave.local-compiler-attempt/v2", BinlogBytes: > 0 and <= 67108864 } ||
                    attempt.InvocationId == Guid.Empty || attempt.AttemptId == Guid.Empty ||
                    !string.Equals(attempt.RequestSha256, pin, StringComparison.OrdinalIgnoreCase) ||
                    attempt.SdkVersion != request.Toolchain.SdkVersion || attempt.TargetFramework != request.Snapshot.TargetFramework ||
                    attempt.Configuration != request.Configuration || attempt.RuntimeIdentifier is not null ||
                    attempt.ProjectPath is not { Length: > 0 and <= 4096 } || attempt.ProjectPath.Any(char.IsControl) ||
                    !Digest(attempt.ResponseSha256) || !Digest(attempt.BinlogSha256) ||
                    attempt.Observation.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("Unsupported or mismatched Local attempt.");
                byte[] projection = await ReadRequestAsync(importPath, token, 8 * 1024 * 1024).ConfigureAwait(false);
                if (!LocalDigestMatches(projection, attempt.ProjectionSha256))
                    throw new InvalidDataException("Import projection differs from its Host pin.");
                var imports = JsonSerializer.Deserialize<LocalImportProjection>(projection, LocalCaptureJson);
                if (imports is not { Schema: "hardwarebridge/local-import-observation/v1", Closure: "Incomplete",
                        Imports.Length: > 0 and <= 8192 } ||
                    imports.RawBinlogSha256 != attempt.BinlogSha256 || imports.RawBytes != attempt.BinlogBytes)
                    throw new InvalidDataException("Import projection belongs to a different MSBuild log.");
                if (attempt.Schema.EndsWith("/v2", StringComparison.Ordinal) != (attempt.Extras is not null))
                    throw new InvalidDataException("Local attempt inventory version mismatch.");
                if (attempt.Extras is { } extras)
                {
                    if (!Digest(extras.ProjectSha256) || extras.ProjectSha256 != request.Snapshot.ProjectSha256 ||
                        !Digest(extras.ReceiptSha256) || extras.Inputs.Length > 512 || extras.Outputs.Length > 4096 ||
                        extras.Inputs.Any(x => x is null || !Path.IsPathFullyQualified(x.PhysicalPath)) ||
                        imports.CscInputs is null || imports.CscInputs.Length > 1 ||
                        imports.CscInputs.Length == 0 && extras.Inputs.Any(x => x.Kind == "analyzer") ||
                        imports.CscInputs is [var task] && (task is null ||
                        !string.Equals(task.Project, attempt.ProjectPath, StringComparison.OrdinalIgnoreCase) ||
                        task.Analyzers.Length > 512 || task.Analyzers.Any(string.IsNullOrWhiteSpace) ||
                        !task.Analyzers.Select(path => Path.GetFullPath(path, Path.GetDirectoryName(attempt.ProjectPath)!))
                            .SequenceEqual(extras.Inputs.Where(x => x.Kind == "analyzer").Select(x => x.PhysicalPath),
                                StringComparer.OrdinalIgnoreCase)))
                        throw new InvalidDataException("Final Analyzer inventory differs from the Host observation.");
                }
                bool observedRoot = false;
                HashSet<string>? archived = null;
                if (imports.EmbeddedImports is { } entries)
                {
                    if (entries.Length is < 1 or > 8192)
                        throw new InvalidDataException("Invalid embedded import inventory size.");
                    archived = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                    foreach (var entry in entries)
                    {
                        token.ThrowIfCancellationRequested();
                        if (entry is not { ArchivePath.Length: > 0 and <= 4096, Bytes: >= 0 and <= 16777216 } ||
                            entry.ArchivePath.Any(char.IsControl) || !Digest(entry.Sha256) ||
                            !archived.Add(entry.ArchivePath.Replace('\\', '/')))
                            throw new InvalidDataException("Invalid embedded import pin.");
                    }
                    embeddedImportsMatched = 0;
                }
                for (int i = 0; i < imports.Imports.Length; i++)
                {
                    token.ThrowIfCancellationRequested();
                    if (imports.Imports[i] is not { ImportingProject.Length: > 0 and <= 4096,
                            ImportedProject.Length: <= 4096 } row || row.Order != i ||
                        row.ImportingProject.Any(char.IsControl) || row.ImportedProject.Any(char.IsControl))
                        throw new InvalidDataException("Malformed ordered import events.");
                    // MSBuild can report a skipped import with no target and
                    // ImportIgnored=false. It supplies no resolved file pin.
                    if (row.Ignored || row.ImportedProject.Length == 0)
                        continue;
                    observedRoot |= StringComparer.OrdinalIgnoreCase.Equals(
                        row.ImportingProject.Replace('\\', '/'), attempt.ProjectPath.Replace('\\', '/'));
                    if (archived is not null)
                    {
                        string name = row.ImportedProject.Replace(":", "", StringComparison.Ordinal)
                            .Replace("\\\\", "\\", StringComparison.Ordinal).Replace('\\', '/');
                        if (!archived.Contains(name))
                            throw new InvalidDataException("An observed import has no embedded byte pin.");
                        embeddedImportsMatched++;
                    }
                }
                if (!observedRoot) throw new InvalidDataException("Import projection omits the Host project.");
                VerifyRestoreFile(attempt.AssetsFile, "ProjectAssetsFile");
                VerifyRestoreFile(attempt.LockFile, "NuGetLockFilePath");
                index = Encoding.UTF8.GetBytes(attempt.Observation.GetRawText());
                observationPin = Convert.ToHexStringLower(SHA256.HashData(index));

                void VerifyRestoreFile(RestoreFile? file, string property)
                {
                    if (file is null)
                    {
                        if (attempt.Extras is not null && imports.EvaluationProperties?.Any(row =>
                            row is not null && row.Name == property && !string.IsNullOrWhiteSpace(row.Value) &&
                            string.Equals(row.Project, attempt.ProjectPath, StringComparison.OrdinalIgnoreCase)) == true)
                            throw new InvalidDataException("Evaluated restore input lacks a Host pin.");
                        return;
                    }
                    if (file.Path is not { Length: > 0 and <= 4096 } || file.Path.Any(char.IsControl) ||
                        !Digest(file.Sha256) || imports.EvaluationProperties is not { Length: > 0 and <= 4096 } rows)
                        throw new InvalidDataException("Missing evaluated restore observation.");
                    string[] paths = rows.Where(row => row is not null && row.Name == property &&
                        string.Equals(row.Project, attempt.ProjectPath, StringComparison.OrdinalIgnoreCase))
                        .Select(row => Path.GetFullPath(row.Value, Path.GetDirectoryName(attempt.ProjectPath)!))
                        .Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
                    if (paths is not [var path] || !string.Equals(path, file.Path, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Restore observation differs from the Host pin.");
                }
            }
            CSharpHlsLocalCaptureReader.Verify(index, observationPin, snapshot, request.Snapshot, selected.Source, token,
                attempt?.Extras?.Inputs.Select(x => new CSharpHlsLocalCaptureReader.Input(x.Kind, x.Path, x.Bytes, x.Sha256)).ToArray(),
                attempt?.Extras?.Outputs.Select(x => x is null ? throw new InvalidDataException() :
                    new CSharpHlsLocalCaptureReader.Row(x.Path, x.Bytes, x.Sha256)).ToArray());
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "InputsMatched", snapshotSha256 = snapshot, symbolSha256 = selected.Source.SymbolDigest,
                invocationId = attempt?.InvocationId, attemptId = attempt?.AttemptId,
                embeddedImportsMatched,
                closure = "Incomplete", publication = "NotRun"
            }));
            return 0;
        }
        catch (OperationCanceledException) when (lifetime.IsCancellationRequested) { return 130; }
        catch (Exception error) when (error is IOException or InvalidDataException or ArgumentException or
            InvalidOperationException or UnauthorizedAccessException or FormatException or JsonException)
        {
            Console.Error.WriteLine("REFUSED: local capture inputs could not be matched.");
            return 2;
        }
        finally { Console.CancelKeyPress -= cancel; }
    }

    private static bool LocalDigestMatches(byte[] bytes, string pin) =>
        Digest(pin) && CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(pin));
}
