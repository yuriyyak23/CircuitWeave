using System.Buffers;
using System.Security.Cryptography;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Contracts;
using CircuitWeave.RoslynSandbox;

namespace CircuitWeave.Cli;

public sealed record CSharpHlsSnapshotFileV1(string Path, string Sha256, string Base64);
public sealed record CSharpHlsGeneratorInputCaptureV1(
    IReadOnlyList<CSharpHlsSnapshotFileV1> Analyzers,
    IReadOnlyList<CSharpHlsSnapshotFileV1> AdditionalFiles,
    IReadOnlyList<CSharpHlsSnapshotFileV1> AnalyzerConfigs,
    IReadOnlyList<CSharpHlsSnapshotFileV1> EmbeddedFiles,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CSharpHlsSnapshotFileV1>? AnalyzerDependencies = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CSharpHlsNuGetBuildEffectProfileV1? NuGetBuildEffects = null);
public sealed record CSharpHlsGeneratedSourceV1(string Path, string HintName,
    string GeneratorTypeIdentity, string AnalyzerPath, string AnalyzerSha256, string Sha256,
    string InputSnapshotSha256, string SandboxRequestSha256, string Evidence, string Execution);
public sealed record CSharpHlsGeneratorObservationV1(string InputSnapshotSha256,
    string SandboxRequestSha256, int GeneratedSourceCount, string Evidence, string Execution);
public sealed record CSharpHlsSnapshotV1(string Coverage, string AssemblyName,
    string PrimarySourcePath, IReadOnlyList<CSharpHlsSnapshotFileV1> Sources,
    IReadOnlyList<CSharpHlsSnapshotFileV1> MetadataReferences, IReadOnlyList<string> Defines,
    string SourceRoot, string TargetFramework = "unspecified", string? ProjectSha256 = null,
    string? CompileItemMode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? ProjectReferences = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CSharpHlsGeneratedSourceV1>? GeneratedSources = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CSharpHlsGeneratorInputCaptureV1? GeneratorInputs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CSharpHlsGeneratorObservationV1? GeneratorObservation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    RoslynGeneratorExecutionAttestationV1? GeneratorAttestation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NullableMode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ImplicitUsingsMode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LanguageVersion = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OutputType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Always)]
    CSharpHlsFrameworkReferenceProfileV1? InternalFrameworkReferenceProfile = null);
public sealed record CSharpHlsProjectNodeSnapshotV1(string ProjectId, string SourceRoot, string AssemblyName,
    string ProjectSha256, string TargetFramework, string Configuration, string CompileItemMode,
    IReadOnlyList<CSharpHlsSnapshotFileV1> Sources, IReadOnlyList<CSharpHlsSnapshotFileV1> MetadataReferences,
    IReadOnlyList<string> Defines, IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> ProjectReferences,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CSharpHlsGeneratedSourceV1>? GeneratedSources = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CSharpHlsGeneratorInputCaptureV1? GeneratorInputs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CSharpHlsGeneratorObservationV1? GeneratorObservation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    RoslynGeneratorExecutionAttestationV1? GeneratorAttestation = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? NullableMode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ImplicitUsingsMode = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LanguageVersion = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? OutputType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<string>? GlobalPropertiesToRemove = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CSharpHlsFrameworkReferenceProfileV1? FrameworkReferenceProfile = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<CSharpHlsProjectGlobalPropertyV1>? GlobalPropertiesToAdd = null);
public sealed record CSharpHlsRootSelectorV1(string MetadataType, string Member,
    IReadOnlyList<string> ParameterTypes, string ReturnType, int GenericArity = 0);
public sealed record CSharpHlsIntentV1(string ModuleName, string SemanticId, int ResultWidth,
    string Signedness, string Overflow = "wrap", int LatencyCycles = 0, int InitiationInterval = 1);
public sealed record CSharpHlsTargetV1(string Name, string Family, string Backend = "circt");
public sealed record CSharpHlsToolchainV1(string SdkVersion, string LanguageVersion,
    string RoslynVersion, string BackendId = "circt", string? CirctExecutablePath = null,
    string? CirctExecutableSha256 = null);
public sealed record CSharpHlsSourceIdentityV1(string Repository, string Commit);
public sealed record CSharpHlsCompanionPayloadV1(string Sha256, string Base64);
public sealed record CSharpHlsRequestV2(string SchemaVersion, string ProfileId,
    string Configuration, CSharpHlsSnapshotV1 Snapshot, CSharpHlsRootSelectorV1 Root,
    CSharpHlsIntentV1 Intent, CSharpHlsTargetV1 Target, CSharpHlsToolchainV1 Toolchain,
    CSharpHlsSourceIdentityV1 SourceIdentity, CSharpHlsCompanionPayloadV1 Companion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? CaptureSha256 = null);
public sealed record CSharpHlsRequestResultV2(string Status, string Code, string Message,
    PinnedRoslynCandidateInputs? Inputs = null, string? RootSelector = null, string? SnapshotDigest = null,
    CSharpHlsRequestV2? Request = null)
{
    internal string? ScalarRequestSha256 { get; init; }
    internal CSharpHlsPackedTransitionV1? PackedTransition { get; init; }
    internal CSharpHlsRamTransitionV1? RamTransition { get; init; }
    internal CSharpHlsCompanionSetV1? Companions { get; init; }
    internal CSharpHlsCompanionRootV1? SelectedRoot { get; init; }
}

public static class CSharpHlsRequestReaderV2
{
    public const string Schema = "circuitweave.csharp-hls-request/v2";
    public const string SchemaWithProjectGraph = "circuitweave.csharp-hls-request/v3";
    public const string SchemaWithGeneratedSources = "circuitweave.csharp-hls-request/v4";
    public const string SchemaWithGeneratorInputs = "circuitweave.csharp-hls-request/v5";
    public const string SchemaWithAnalyzerDependencies = "circuitweave.csharp-hls-request/v6";
    public const string SchemaWithProjectNodeGeneratorInputs = "circuitweave.csharp-hls-request/v7";
    public const string SchemaWithGeneratorObservations = "circuitweave.csharp-hls-request/v8";
    public const string SchemaWithGeneratorAttestations = "circuitweave.csharp-hls-request/v9";
    public const string SchemaWithCaptureIdentity = "circuitweave.csharp-hls-request/v10";
    public const string SchemaWithCompilerProfile = "circuitweave.csharp-hls-request/v11";
    public const string SchemaWithProjectLanguageVersion = "circuitweave.csharp-hls-request/v12";
    public const string SchemaWithProjectOutputType = "circuitweave.csharp-hls-request/v13";
    public const string SchemaWithNuGetBuildEffects = "circuitweave.csharp-hls-request/v14";
    public const string SchemaWithProjectEdgeMetadata = "circuitweave.csharp-hls-request/v15";
    public const string SchemaWithFrameworkReferenceProfile = "circuitweave.csharp-hls-request/v16";
    public const string SchemaWithIncomingGlobalProperties = "circuitweave.csharp-hls-request/v17";
    public const string Profile = "hwp-scalar-v1";
    public const int MaxProjectGraphDepth = 6;
    public static string BuildSdkVersion { get; } = typeof(CSharpHlsRequestReaderV2).Assembly
        .GetCustomAttributes<AssemblyMetadataAttribute>()
        .SingleOrDefault(attribute => attribute.Key == "CircuitWeaveBuildSdkVersion")?.Value ?? "";
    // v5 includes up to 100 MiB of separately pinned generator inputs in addition to the compiler snapshot.
    public const int MaxRequestBytes = 384 * 1024 * 1024;
    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 16
    };

    public static byte[] SerializeCanonical(CSharpHlsRequestV2 request)
    {
        ArgumentNullException.ThrowIfNull(request);
        return JsonSerializer.SerializeToUtf8Bytes(request, Strict);
    }

    public static CSharpHlsRequestResultV2 Read(ReadOnlySpan<byte> requestBytes, string expectedSha256) =>
        ReadCore(requestBytes, expectedSha256, allowStaleCompanionSnapshot: false);

    internal static bool SupportsGeneratorAttestations(string schema) => schema is
        SchemaWithGeneratorAttestations or SchemaWithCaptureIdentity or SchemaWithCompilerProfile or
        SchemaWithProjectLanguageVersion or SchemaWithProjectOutputType or SchemaWithNuGetBuildEffects or
        SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties;

    // Only the ordinary producer understands the transition envelope. Scalar-only consumers
    // must continue to reject it instead of silently publishing its first equation.
    public static CSharpHlsRequestResultV2 ReadForProduction(ReadOnlySpan<byte> bytes, string expectedSha256,
        out CSharpHlsTransitionV1? transition, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        transition = null;
        if (bytes.Length is < 1 or > MaxRequestBytes || !Digest(expectedSha256))
            return Refuse("CWHLS1001", "Invalid request size or pin.");
        try
        {
            Utf8JsonReader reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 17 });
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject ||
                !reader.Read() || reader.TokenType != JsonTokenType.PropertyName || !reader.ValueTextEquals("schemaVersion") ||
                !reader.Read() || reader.TokenType != JsonTokenType.String || !reader.ValueTextEquals(CSharpHlsTransitionV1.Schema))
                return ReadCore(bytes, expectedSha256, allowStaleCompanionSnapshot: false, allowPacked: true, cancellationToken: cancellationToken);
            byte[] frozen = FreezeRequest(bytes, expectedSha256, cancellationToken);
            if (frozen.Length == 0)
                return Refuse("CWHLS1001", "Transition request SHA-256 mismatch.");
            reader = new Utf8JsonReader(frozen, new JsonReaderOptions { MaxDepth = 17 });
            if (!reader.Read() || reader.TokenType != JsonTokenType.StartObject ||
                !NextField(ref reader, "schemaVersion") || !reader.ValueTextEquals(CSharpHlsTransitionV1.Schema) ||
                !NextField(ref reader, "transition") || reader.TokenType != JsonTokenType.StartObject)
                return Refuse("CWHLS1018", "Missing transition contract.");
            int start = (int)reader.TokenStartIndex;
            reader.Skip();
            int size = (int)reader.BytesConsumed - start;
            if (size > 16384) return Refuse("CWHLS1018", "Transition contract exceeds 16 KiB.");
            Span<byte> contractBytes = frozen.AsSpan(start, size);
            CSharpHlsTransitionV1? contract = JsonSerializer.Deserialize<CSharpHlsTransitionV1>(contractBytes, Strict);
            if (contract is null || !contractBytes.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(contract, Strict)) ||
                !NextField(ref reader, "requestSha256") || reader.TokenType != JsonTokenType.String)
                return Refuse("CWHLS1018", "Expected canonical transition and scalar request pin.");
            string pin = reader.GetString()!;
            if (!NextField(ref reader, "request") || reader.TokenType != JsonTokenType.StartObject)
                return Refuse("CWHLS1018", "Missing pinned scalar request.");
            start = (int)reader.TokenStartIndex;
            reader.Skip();
            size = (int)reader.BytesConsumed - start;
            if (!reader.Read() || reader.TokenType != JsonTokenType.EndObject || reader.Read())
                return Refuse("CWHLS1018", "Unexpected transition envelope fields.");
            CSharpHlsRequestResultV2 parsed = ReadCore(frozen.AsSpan(start, size), pin, allowStaleCompanionSnapshot: false,
                cancellationToken: cancellationToken);
            if (parsed.Request is not { } request || parsed.Status != "Ready") return parsed;
            if (parsed.Companions is null || parsed.SelectedRoot is null)
                return Refuse("CWHLS1018", "Missing selected equation.");
            contract.Validate(parsed.Companions, parsed.SelectedRoot.RootId);
            transition = contract with { Results = Array.AsReadOnly(contract.Results.ToArray()) };
            return parsed with { ScalarRequestSha256 = pin.ToLowerInvariant() };
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException or
            InvalidOperationException or FormatException or OverflowException)
        { return Refuse("CWHLS1018", ex.Message); }

        static bool NextField(ref Utf8JsonReader reader, string name) =>
            reader.Read() && reader.TokenType == JsonTokenType.PropertyName &&
            reader.ValueTextEquals(name) && reader.Read();
    }

    internal static CSharpHlsRequestResultV2 ReadForCompanionBinding(
        ReadOnlySpan<byte> requestBytes, string expectedSha256) =>
        ReadCore(requestBytes, expectedSha256, allowStaleCompanionSnapshot: true);

    // This path is callable only by the semantic request factory while it resolves a
    // factory-only packed-elaboration contract against the decoded, pinned compiler inputs.
    // Ordinary production readers continue to accept only the standard packed transition.
    internal static CSharpHlsRequestResultV2 ReadPackedElaborationForFactory(
        ReadOnlySpan<byte> requestBytes, string expectedSha256) =>
        ReadCore(requestBytes, expectedSha256, allowStaleCompanionSnapshot: false,
            allowPacked: true, allowPackedElaborationFactory: true);

    // Only owned buffers from the local transport adapter reach this path. All three
    // segments remain private until both request admission and receipt checking finish.
    internal static CSharpHlsRequestResultV2 ReadSnapshot(byte[] prefix, byte[] graph, byte[] suffix,
        string expected, CancellationToken token)
    {
        if (!Digest(expected) || (long)prefix.Length + graph.Length + suffix.Length > MaxRequestBytes)
            return Refuse("CWHLS1001", "Invalid segmented request.");
        Segment first = new Segment(prefix);
        Segment last = first.Append(graph).Append(suffix);
        ReadOnlySequence<byte> bytes = new ReadOnlySequence<byte>(first, 0, last, suffix.Length);
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (ReadOnlyMemory<byte> segment in bytes)
        {
            for (int offset = 0; offset < segment.Length; offset += 65536)
            {
                token.ThrowIfCancellationRequested();
                hash.AppendData(segment.Span.Slice(offset, Math.Min(65536, segment.Length - offset)));
            }
        }
        if (!CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(), Convert.FromHexString(expected)))
            return Refuse("CWHLS1001", "Segmented request pin mismatch.");
        return ReadCore(default, expected, false, allowPacked: true, cancellationToken: token,
            owned: bytes, snapshotStart: prefix.Length, snapshotLength: graph.Length);
    }

    private sealed class Segment : ReadOnlySequenceSegment<byte>
    {
        internal Segment(byte[] bytes) => Memory = bytes;
        internal Segment Append(byte[] bytes)
        {
            Segment segment = new Segment(bytes) { RunningIndex = RunningIndex + Memory.Length };
            Next = segment;
            return segment;
        }
    }

    private static CSharpHlsRequestResultV2 ReadCore(ReadOnlySpan<byte> requestBytes,
        string expectedSha256, bool allowStaleCompanionSnapshot, bool allowPacked = false,
        bool allowPackedElaborationFactory = false, CancellationToken cancellationToken = default,
        ReadOnlySequence<byte> owned = default, int snapshotStart = -1, int snapshotLength = 0)
    {
        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            if ((owned.IsEmpty && requestBytes.Length is < 1 or > MaxRequestBytes) || !Digest(expectedSha256))
                return Refuse("CWHLS1001", "Request size or externally pinned request SHA-256 is invalid.");
            // Hash and parse the same owned bytes even when a caller mutates its backing array.
            if (owned.IsEmpty)
                owned = new ReadOnlySequence<byte>(FreezeRequest(requestBytes, expectedSha256, cancellationToken));
            if (owned.IsEmpty)
                return Refuse("CWHLS1001", "Request size or externally pinned request SHA-256 is invalid.");
            (bool hasNuGetBuildEffectsField, bool hasProjectEdgeMetadataField, bool hasFrameworkReferenceProfileField,
                bool hasIncomingGlobalPropertiesField) = InspectRequestProperties(owned, cancellationToken, snapshotStart, snapshotLength);
            cancellationToken.ThrowIfCancellationRequested();
            Utf8JsonReader reader = new Utf8JsonReader(owned, new JsonReaderOptions { MaxDepth = 16 });
            CSharpHlsRequestV2? request = JsonSerializer.Deserialize<CSharpHlsRequestV2>(ref reader, Strict);
            if (reader.Read()) throw new JsonException("Trailing request data.");
            cancellationToken.ThrowIfCancellationRequested();
            bool packed = allowPacked && request?.ProfileId == CSharpHlsPackedTransitionV1.Profile;
            bool ram = allowPacked && request?.ProfileId == CSharpHlsRamTransitionV1.Profile;
            if (request is null || request.SchemaVersion is not (Schema or SchemaWithProjectGraph or SchemaWithGeneratedSources or SchemaWithGeneratorInputs or SchemaWithAnalyzerDependencies or SchemaWithProjectNodeGeneratorInputs or SchemaWithGeneratorObservations or SchemaWithGeneratorAttestations or SchemaWithCaptureIdentity or SchemaWithCompilerProfile or SchemaWithProjectLanguageVersion or SchemaWithProjectOutputType or SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties) || (!packed && !ram && request.ProfileId != Profile) ||
                request.Configuration is not ("ExplicitFilesOnly" or "Debug" or "Release") || request.Snapshot is null || request.Root is null ||
                request.Snapshot.Defines is null ||
                request.Intent is null || request.Target is null || request.Toolchain is null || request.SourceIdentity is null ||
                request.Snapshot.Coverage is not ("ExplicitFilesOnly" or "ProjectEvaluated"))
                return Refuse("CWHLS1002", "Unsupported request schema, profile, configuration or capture coverage.");
            CSharpHlsSnapshotV1 snapshot = request.Snapshot;
            if (HasMalformedProjectGraph(snapshot.ProjectReferences))
                return Refuse("CWHLS1002", "ProjectReference graph nodes and child collections must be non-null.");
            bool incomingGlobalPropertiesSchema = request.SchemaVersion == SchemaWithIncomingGlobalProperties;
            bool frameworkReferenceProfileSchema = request.SchemaVersion is SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties;
            bool edgeMetadataSchema = request.SchemaVersion is SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties;
            bool edgeGraphRequired = edgeMetadataSchema || incomingGlobalPropertiesSchema;
            if (edgeMetadataSchema != hasProjectEdgeMetadataField ||
                (edgeGraphRequired && snapshot.ProjectReferences is not { Count: > 0 }))
                return Refuse("CWHLS1024", edgeMetadataSchema
                    ? "Request schema v15 requires a ProjectReference graph with explicit incoming-edge metadata."
                    : "ProjectReference edge metadata requires request schema v15.");
            if (incomingGlobalPropertiesSchema != hasIncomingGlobalPropertiesField)
                return Refuse("CWHLS1026", incomingGlobalPropertiesSchema
                    ? "Request schema v17 requires incoming global-property arrays on ProjectReference nodes."
                    : "Incoming ProjectReference global properties require request schema v17.");
            bool captureIdentitySchema = request.SchemaVersion != SchemaWithGeneratorAttestations &&
                SupportsGeneratorAttestations(request.SchemaVersion);
            bool compilerProfileSchema = request.SchemaVersion is SchemaWithCompilerProfile or SchemaWithProjectLanguageVersion or SchemaWithProjectOutputType or SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties;
            bool projectLanguageVersionSchema = request.SchemaVersion is SchemaWithProjectLanguageVersion or SchemaWithProjectOutputType or SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties;
            bool projectOutputTypeSchema = request.SchemaVersion is SchemaWithProjectOutputType or SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties;
            bool nuGetBuildEffectsSchema = request.SchemaVersion is SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties;
            if (captureIdentitySchema != Digest(request.CaptureSha256))
                return Refuse("CWHLS1001", "Request schema v10 requires one exact, externally pinned capture SHA-256.");
            if (!captureIdentitySchema && request.CaptureSha256 is not null)
                return Refuse("CWHLS1002", "Capture identity requires request schema v10.");
            if (compilerProfileSchema)
            {
                if (!CompilerMode(snapshot.NullableMode) || !CompilerMode(snapshot.ImplicitUsingsMode) ||
                    !CompilerModesPresent(snapshot.ProjectReferences))
                    return Refuse("CWHLS1020", "Request schema v11 requires typed nullable and implicit-using modes on the root and every project node.");
            }
            else if (snapshot.NullableMode is not null || snapshot.ImplicitUsingsMode is not null ||
                     ContainsCompilerModes(snapshot.ProjectReferences))
                return Refuse("CWHLS1002", "Typed compiler profiles require request schema v11.");
            if (projectLanguageVersionSchema)
            {
                if (!SupportedProjectLanguageVersion(snapshot.LanguageVersion) ||
                    !ProjectLanguageVersionsPresent(snapshot.ProjectReferences))
                    return Refuse("CWHLS1022", "Request schema v12 requires a supported captured LangVersion on the root and every project node.");
            }
            else if (snapshot.LanguageVersion is not null || ContainsProjectLanguageVersions(snapshot.ProjectReferences))
                return Refuse("CWHLS1002", "Captured project language versions require request schema v12.");
            if (projectOutputTypeSchema)
            {
                if (!SupportedProjectOutputType(snapshot.OutputType) || !ProjectOutputTypesPresent(snapshot.ProjectReferences))
                    return Refuse("CWHLS1023", "Request schema v13 requires Library or Exe outputType on the root and every project node.");
            }
            else if (snapshot.OutputType is not null || ContainsProjectOutputTypes(snapshot.ProjectReferences))
                return Refuse("CWHLS1002", "Captured project output types require request schema v13.");
            bool hasNuGetBuildEffects = snapshot.GeneratorInputs?.NuGetBuildEffects is not null ||
                ContainsNuGetBuildEffects(snapshot.ProjectReferences);
            bool hasFrameworkReferenceProfile = ContainsFrameworkReferenceProfile(snapshot.ProjectReferences);
            if ((hasFrameworkReferenceProfile && !frameworkReferenceProfileSchema) ||
                hasFrameworkReferenceProfileField != hasFrameworkReferenceProfile)
                return Refuse("CWHLS1025", frameworkReferenceProfileSchema
                    ? "Request schema v16 permits a framework-reference profile only on matching netstandard2.0 nodes."
                    : "Framework-reference profiles require request schema v16.");
            if ((request.SchemaVersion == SchemaWithNuGetBuildEffects && !hasNuGetBuildEffects) ||
                (!nuGetBuildEffectsSchema && hasNuGetBuildEffects) || hasNuGetBuildEffectsField != hasNuGetBuildEffects)
                return Refuse("CWHLS1018", nuGetBuildEffectsSchema
                    ? "Request schema v14 requires a pinned NuGet build-effect profile on an analyzer-bearing project node."
                    : "NuGet build-effect profile requires request schema v14.");
            if (request.SchemaVersion == Schema && snapshot.ProjectReferences is { Count: > 0 })
                return Refuse("CWHLS1016", "ProjectReference graphs require request schema v3.");
            bool v10GeneratorLineage = captureIdentitySchema &&
                (snapshot.GeneratorInputs is not null || snapshot.GeneratedSources is not null ||
                 snapshot.GeneratorObservation is not null || snapshot.GeneratorAttestation is not null ||
                 ContainsGeneratedSourcesField(snapshot.ProjectReferences) || ContainsGeneratorInputs(snapshot.ProjectReferences) ||
                 ContainsGeneratorObservation(snapshot.ProjectReferences) || ContainsGeneratorAttestation(snapshot.ProjectReferences) ||
                 hasNuGetBuildEffects);
            bool attestationSchema = request.SchemaVersion == SchemaWithGeneratorAttestations ||
                captureIdentitySchema &&
                (snapshot.GeneratorAttestation is not null || ContainsGeneratorAttestation(snapshot.ProjectReferences));
            bool hasAttestations = snapshot.GeneratorAttestation is not null || ContainsGeneratorAttestation(snapshot.ProjectReferences);
            if (attestationSchema != hasAttestations)
                return Refuse("CWHLS1017", "Generator execution attestation is required exactly by request schema v9.");
            if (captureIdentitySchema && !CSharpHlsGeneratorAttestationVerifierV1.HasExactReceiptCoverage(snapshot, cancellationToken))
                return Refuse("CWHLS1017", "Each captured analyzer node requires its own generator attestation and distinct isolation receipt.");
            if (attestationSchema && TryFindUnattestedGeneratorInputs(snapshot, out string unattestedNode, out string unattestedAnalyzers))
                return Refuse("CWHLS1017", $"Source-generator evidence missing at {unattestedNode}: signed generator execution attestation is required for analyzer(s) {unattestedAnalyzers}.");
            if (snapshot.GeneratorAttestation is { } rootAttestation &&
                !ValidAttestationShape(rootAttestation, snapshot.GeneratorObservation,
                    snapshot.GeneratedSources?.Count ?? 0))
                return Refuse("CWHLS1017", "Root generator execution attestation is malformed or disagrees with captured outputs.");
            bool generatedSchema = request.SchemaVersion is SchemaWithGeneratedSources or SchemaWithGeneratorInputs or SchemaWithAnalyzerDependencies or SchemaWithProjectNodeGeneratorInputs or SchemaWithGeneratorObservations or SchemaWithGeneratorAttestations || v10GeneratorLineage;
            bool observationSchema = request.SchemaVersion is SchemaWithGeneratorObservations or SchemaWithGeneratorAttestations || v10GeneratorLineage;
            if (!observationSchema && snapshot.GeneratorObservation is not null)
                return Refuse("CWHLS1017", "Generator observation lineage requires request schema v8.");
            if (!observationSchema && ContainsGeneratorObservation(snapshot.ProjectReferences))
                return Refuse("CWHLS1017", "ProjectReference generator observation lineage requires request schema v8.");
            if (!generatedSchema &&
                (snapshot.GeneratedSources is not null || ContainsGeneratedSourcesField(snapshot.ProjectReferences)))
                return Refuse("CWHLS1017", "Generated-source provenance requires request schema v4.");
            if (generatedSchema && snapshot.GeneratedSources is null)
                return Refuse("CWHLS1017", "Generated-source request schemas v4+ require an explicit generatedSources array on the root snapshot.");
            if (!captureIdentitySchema && request.SchemaVersion is not (SchemaWithGeneratorInputs or SchemaWithAnalyzerDependencies or SchemaWithProjectNodeGeneratorInputs or SchemaWithGeneratorObservations or SchemaWithGeneratorAttestations) && snapshot.GeneratorInputs is not null)
                return Refuse("CWHLS1018", "Captured generator inputs require request schema v5 or later.");
            string? generatorInputsDigest = null;
            if ((request.SchemaVersion is SchemaWithGeneratorInputs or SchemaWithAnalyzerDependencies) && snapshot.GeneratorInputs is null)
                return Refuse("CWHLS1018", "Request schema v5/v6 requires captured generator inputs.");
            if (snapshot.GeneratorInputs is not null)
            {
                if (nuGetBuildEffectsSchema)
                    generatorInputsDigest = ValidateGeneratorInputsForCurrentProfile(snapshot.GeneratorInputs);
                else if (request.SchemaVersion is SchemaWithAnalyzerDependencies or SchemaWithProjectNodeGeneratorInputs or SchemaWithGeneratorObservations or SchemaWithGeneratorAttestations or SchemaWithCaptureIdentity or SchemaWithCompilerProfile or SchemaWithProjectLanguageVersion or SchemaWithProjectOutputType or SchemaWithProjectEdgeMetadata)
                    generatorInputsDigest = ValidateGeneratorInputsV2(snapshot.GeneratorInputs);
                else
                {
                    if (snapshot.GeneratorInputs.AnalyzerDependencies is { Count: > 0 })
                        return Refuse("CWHLS1018", "Analyzer dependency inputs require request schema v6.");
                    generatorInputsDigest = ValidateGeneratorInputs(snapshot.GeneratorInputs);
                }
            }
            if (snapshot.Sources is null || snapshot.MetadataReferences is null ||
                !SafeSnapshotPath(snapshot.PrimarySourcePath) ||
                snapshot.Sources.Any(source => source is null || !SafeSnapshotPath(source.Path) ||
                    Path.GetExtension(source.Path) != ".cs") ||
                snapshot.MetadataReferences.Any(reference => reference is null || !SafeSnapshotPath(reference.Path)))
                return Refuse("CWHLS1014", "Snapshot source and metadata paths must be bounded canonical relative paths.");
            if (!snapshot.Sources.Any(source => string.Equals(source.Path, snapshot.PrimarySourcePath, StringComparison.Ordinal)) ||
                snapshot.Sources.Select(source => source.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != snapshot.Sources.Count ||
                snapshot.MetadataReferences.Select(reference => reference.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != snapshot.MetadataReferences.Count)
                return Refuse("CWHLS1014", "Snapshot primary source must be present and source/reference paths must be unique.");
            if (snapshot.TargetFramework is not ("unspecified" or "net10.0" or "net11.0") ||
                ((request.Configuration is "Debug" or "Release") && snapshot.TargetFramework is not ("net10.0" or "net11.0")))
                return Refuse("CWHLS1014", "The request target framework is unsupported or disagrees with the SDK capture configuration.");
            if ((snapshot.TargetFramework != "unspecified" && !Digest(snapshot.ProjectSha256)) ||
                (snapshot.ProjectSha256 is not null && !Digest(snapshot.ProjectSha256)))
                return Refuse("CWHLS1014", "Project captures must carry their pinned project SHA-256 in the snapshot.");
            if ((snapshot.Coverage == "ExplicitFilesOnly" && (snapshot.ProjectSha256 is not null || snapshot.CompileItemMode is not null)) ||
                (snapshot.Coverage == "ProjectEvaluated" && (snapshot.TargetFramework == "unspecified" ||
                    snapshot.CompileItemMode is not ("ExplicitIncludes" or "SdkDefaults"))))
                return Refuse("CWHLS1014", "Capture coverage, project identity or Compile item mode disagrees.");
            if (string.IsNullOrWhiteSpace(snapshot.SourceRoot) || !PortableAbsolutePath(snapshot.SourceRoot) ||
                snapshot.SourceRoot.Length > 4096 || snapshot.SourceRoot.Any(char.IsControl))
                return Refuse("CWHLS1011", "Snapshot source root must be an explicit absolute Windows or POSIX path.");
            byte[][] sources = Decode(snapshot.Sources, 2048, 4 * 1024 * 1024, 16 * 1024 * 1024, cancellationToken);
            if (compilerProfileSchema && snapshot.ImplicitUsingsMode == "enable" &&
                !HasCapturedGlobalUsings(snapshot.Sources, sources))
                return Refuse("CWHLS1021", "ImplicitUsings=enable requires the exact SDK-generated GlobalUsings.g.cs bytes in the source snapshot.");
            byte[][] metadata = Decode(snapshot.MetadataReferences, 2048, 32 * 1024 * 1024, 128 * 1024 * 1024, cancellationToken);
            PinnedRoslynGeneratedSourceV1[] generatedSources = DecodeGeneratedSources(
                snapshot.GeneratedSources ?? [], snapshot.Sources, cancellationToken);
            if (HasGeneratedSourceAnalyzerLineageMismatch(snapshot))
                return Refuse("CWHLS1017", "Generated-source analyzer path and SHA-256 must match the captured analyzer inputs for the same compilation.");
            long graphSources = sources.Sum(bytes => (long)bytes.Length);
            long graphMetadata = metadata.Sum(bytes => (long)bytes.Length);
            int graphNodes = 0;
            HashSet<string> graphIds = new(StringComparer.Ordinal);
            if (TryFindUnobservedAnalyzerInputs(snapshot, out string unobservedNode, out string unobservedAnalyzers))
                return Refuse("CWHLS1017", $"Generator evidence incomplete at {unobservedNode}: analyzer(s) {unobservedAnalyzers} have no captured generated source bytes and no signed zero-output observation.");
            List<PinnedRoslynProjectNodeV1> decodedProjectReferences = [];
            foreach (CSharpHlsProjectNodeSnapshotV1 node in snapshot.ProjectReferences ?? [])
                decodedProjectReferences.Add(DecodeProjectNode(node, request.Configuration,
                    snapshot.TargetFramework, generatedSchema,
                    request.SchemaVersion is SchemaWithProjectNodeGeneratorInputs or SchemaWithGeneratorObservations or SchemaWithGeneratorAttestations or SchemaWithCaptureIdentity or SchemaWithCompilerProfile or SchemaWithProjectLanguageVersion or SchemaWithProjectOutputType or SchemaWithNuGetBuildEffects or SchemaWithProjectEdgeMetadata or SchemaWithFrameworkReferenceProfile or SchemaWithIncomingGlobalProperties,
                    observationSchema,
                    compilerProfileSchema,
                    projectLanguageVersionSchema,
                    projectOutputTypeSchema,
                    edgeMetadataSchema,
                    frameworkReferenceProfileSchema,
                    incomingGlobalPropertiesSchema,
                    1, ref graphNodes, graphIds, ref graphSources, ref graphMetadata, cancellationToken));
            PinnedRoslynProjectNodeV1[] projectReferences = decodedProjectReferences.ToArray();
            if (graphNodes > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes ||
                graphSources > 16 * 1024 * 1024 || graphMetadata > 128 * 1024 * 1024)
                return Refuse("CWHLS1016", "Project graph input count or aggregate source/metadata byte bound exceeded.");
            if (!projectLanguageVersionSchema && generatedSchema && generatedSources.Length == 0 && snapshot.GeneratorObservation is null &&
                !projectReferences.Any(ProjectNodeHasGeneratedSources) &&
                !(captureIdentitySchema && hasAttestations && projectReferences.Any(ProjectNodeHasGeneratorObservation)) &&
                !((request.SchemaVersion is SchemaWithProjectNodeGeneratorInputs or SchemaWithGeneratorObservations or
                    SchemaWithGeneratorAttestations) &&
                  projectReferences.Any(ProjectNodeHasGeneratorInputs)))
                return Refuse("CWHLS1017", "Generator-bearing requests require generated source bytes or explicit zero-output observations.");
            if (request.SchemaVersion == SchemaWithGeneratorObservations && snapshot.GeneratorObservation is null &&
                !projectReferences.Any(ProjectNodeHasGeneratorObservation))
                return Refuse("CWHLS1017", "Request schema v8 requires at least one explicit generator observation.");
            if (attestationSchema && snapshot.GeneratorInputs is { } rootGeneratorInputs &&
                CSharpHlsProjectCaptureV1.ContainsSourceGenerators(rootGeneratorInputs.Analyzers) &&
                generatedSources.Length == 0 && snapshot.GeneratorObservation is null)
                return Refuse("CWHLS1017", "A zero-output root generator result requires an explicit observation as well as its signed attestation.");
            if (snapshot.TargetFramework != "unspecified" && snapshot.MetadataReferences.Any(r =>
                    !r.Path.StartsWith("refs/" + snapshot.TargetFramework + "/", StringComparison.Ordinal) &&
                    !r.Path.StartsWith("refs/project/", StringComparison.Ordinal) &&
                    !r.Path.StartsWith("refs/packages/", StringComparison.Ordinal)))
                return Refuse("CWHLS1014", "Metadata reference paths do not match the snapshot target framework.");
            if ((request.Configuration == "Debug" && !snapshot.Defines.Contains("DEBUG")) ||
                (request.Configuration == "Release" && !snapshot.Defines.Contains("RELEASE")))
                return Refuse("CWHLS1013", "Snapshot preprocessor symbols do not include the selected MSBuild configuration.");
            (string Path, byte[], string Sha256)[] sourceRows = snapshot.Sources.Select((f, i) => (f.Path, sources[i], f.Sha256)).ToArray();
            (string Path, byte[], string Sha256)[] metadataRows = snapshot.MetadataReferences.Select((f, i) => (f.Path, metadata[i], f.Sha256)).ToArray();
            PinnedRoslynCandidateInputs inputs = new PinnedRoslynCandidateInputs(snapshot.PrimarySourcePath,
                snapshot.AssemblyName, sourceRows, metadataRows, snapshot.Defines,
                request.Configuration, snapshot.TargetFramework, snapshot.ProjectSha256,
                snapshot.Coverage, snapshot.CompileItemMode, projectReferences, generatedSources,
                generatorInputsDigest: generatorInputsDigest,
                generatorObservation: DecodeGeneratorObservation(snapshot.GeneratorObservation, generatedSources,
                    generatorInputsDigest),
                nullableMode: compilerProfileSchema ? snapshot.NullableMode! : "disable",
                implicitUsingsMode: compilerProfileSchema ? snapshot.ImplicitUsingsMode! : "disable",
                languageVersion: projectLanguageVersionSchema ? snapshot.LanguageVersion! : null,
                outputType: projectOutputTypeSchema ? snapshot.OutputType! : null);
            CSharpHlsRootSelectorV1 root = request.Root;
            if (!Identifier(root.MetadataType) || !Identifier(root.Member) || root.GenericArity != 0 ||
                root.ParameterTypes is null || root.ParameterTypes.Count > 16 ||
                root.ParameterTypes.Any(t => string.IsNullOrWhiteSpace(t) || t.Length > 256) ||
                string.IsNullOrWhiteSpace(root.ReturnType) || root.ReturnType.Length > 256)
                return Refuse("CWHLS1003", "Root selector must identify a bounded non-generic method signature.");
            if (!Identifier(request.Intent.ModuleName) || string.IsNullOrWhiteSpace(request.Intent.SemanticId) ||
                request.Intent.SemanticId.Length > 256 || (!packed && request.Intent.ResultWidth is not (1 or 8 or 16 or 32 or 64)) ||
                request.Intent.Signedness is not ("signed" or "unsigned") || request.Intent.Overflow != "wrap" ||
                request.Intent.LatencyCycles != (packed || ram ? 1 : 0) || request.Intent.InitiationInterval != 1 ||
                string.IsNullOrWhiteSpace(request.Target.Name) || request.Target.Name.Length > 128 ||
                string.IsNullOrWhiteSpace(request.Target.Family) || request.Target.Family.Length > 128 ||
                request.Target.Backend != "circt")
                return Refuse("CWHLS1005", "Intent or target is outside the hwp-scalar-v1 contract.");
            if (string.IsNullOrWhiteSpace(request.Toolchain.SdkVersion) || request.Toolchain.SdkVersion.Length > 64 ||
                request.Toolchain.SdkVersion != BuildSdkVersion ||
                request.Toolchain.LanguageVersion != "15.0" || string.IsNullOrWhiteSpace(request.Toolchain.RoslynVersion) ||
                request.Toolchain.RoslynVersion.Length > 64 || request.Toolchain.BackendId != "circt")
                return Refuse("CWHLS1006", "The request SDK/Roslyn/backend pins must match this producer build.");
            bool noCirctPin = request.Toolchain.CirctExecutablePath is null && request.Toolchain.CirctExecutableSha256 is null;
            if (!noCirctPin &&
                (string.IsNullOrWhiteSpace(request.Toolchain.CirctExecutablePath) ||
                 !PortableAbsolutePath(request.Toolchain.CirctExecutablePath) ||
                 request.Toolchain.CirctExecutablePath.Length > 4096 ||
                 request.Toolchain.CirctExecutablePath.Any(char.IsControl) ||
                 request.Toolchain.CirctExecutableSha256 != CirctScalarCandidateEmitter.QualifiedExecutableSha256))
                return Refuse("CWHLS1015", "Optional firtool pin must use an absolute path and the qualified 1.160.0 executable SHA-256.");
            if (string.IsNullOrWhiteSpace(request.SourceIdentity.Repository) || request.SourceIdentity.Repository.Length > 512 ||
                string.IsNullOrWhiteSpace(request.SourceIdentity.Commit) || request.SourceIdentity.Commit.Length != 40 ||
                request.SourceIdentity.Commit.Any(c => !Uri.IsHexDigit(c)))
                return Refuse("CWHLS1007", "Repository identity and full 40-hex commit are required.");
            // Preserve the pre-transition Roslyn profile pinned by generator observations.
            // The request SHA binds the selected hardware profile and state contract separately.
            string digest = inputs.ComputeInputsDigest(new(request.Toolchain.SdkVersion,
                request.Toolchain.LanguageVersion, Profile, request.Toolchain.BackendId,
                request.Toolchain.RoslynVersion));
            if (request.Companion is null || request.Companion.Base64 is null || request.Companion.Base64.Length > 1_400_000)
                return Refuse("CWHLS1008", "Bounded companion payload is required.");
            byte[] companionBytes = Convert.FromBase64String(request.Companion.Base64);
            if (!Digest(request.Companion.Sha256) || !CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(companionBytes), Convert.FromHexString(request.Companion.Sha256)))
                return Refuse("CWHLS1009", "Companion SHA-256 mismatch.");
            if (ram)
            {
                CSharpHlsRamTransitionV1 directRam = CSharpHlsRamTransitionV1.Decode(companionBytes, request, inputs);
                return new("Ready", "CWHLS0000", "Pinned RAM transition validated.", inputs,
                    request.Root.MetadataType + "." + request.Root.Member, digest, request) { RamTransition = directRam };
            }
            if (packed)
            {
                if (allowPackedElaborationFactory && IsPackedElaborationForFactory(companionBytes))
                    return new("Ready", "CWHLS0000", "Pinned compiler inputs decoded for factory-only packed elaboration.",
                        inputs, request.Root.MetadataType + "." + request.Root.Member, digest, request);
                CSharpHlsPackedTransitionV1 direct = CSharpHlsPackedTransitionV1.Decode(companionBytes, request, inputs);
                return new("Ready", "CWHLS0000", "Pinned packed transition validated.", inputs,
                    direct.Selection.MethodDocumentationId, digest, request) { PackedTransition = direct };
            }
            CSharpHlsCompanionSetV1 companionSet = CSharpHlsCompanionResolverV1.Parse(companionBytes);
            if (companionSet.Roots.Count > CSharpHlsDesignIndexCodecV1.MaxRoots)
                return Refuse("CWHLS1012", $"Companion root count exceeds the bounded Studio publication limit ({CSharpHlsDesignIndexCodecV1.MaxRoots}).");
            CSharpHlsCompanionRootV1[] selectedRoots = companionSet.Roots.Where(candidate =>
                candidate.MetadataType == root.MetadataType && candidate.Member == root.Member &&
                candidate.ParameterTypes.SequenceEqual(root.ParameterTypes) && candidate.ReturnType == root.ReturnType &&
                candidate.GenericArity == root.GenericArity && candidate.ModuleName == request.Intent.ModuleName &&
                candidate.SemanticId == request.Intent.SemanticId &&
                candidate.ResultWidth == request.Intent.ResultWidth && candidate.Signedness == request.Intent.Signedness &&
                candidate.Overflow == request.Intent.Overflow && candidate.LatencyCycles == request.Intent.LatencyCycles &&
                candidate.InitiationInterval == request.Intent.InitiationInterval).ToArray();
            if ((!allowStaleCompanionSnapshot && companionSet.SnapshotSha256 != digest) || selectedRoots.Length != 1)
                return Refuse("CWHLS1010", "Companion does not match request root, intent or snapshot.");
            string selector = root.MetadataType + "." + root.Member + "(" +
                string.Join(",", root.ParameterTypes) + "):" + root.ReturnType;
            return new("Ready", "CWHLS0000", "Pinned compiler request validated.", inputs, selector, digest, request)
            {
                Companions = companionSet,
                SelectedRoot = selectedRoots[0]
            };
        }
        catch (Exception ex) when (ex is JsonException or ArgumentException or FormatException or OverflowException or InvalidDataException)
        { return Refuse("CWHLS1004", ex.Message); }
    }

    private static bool IsPackedElaborationForFactory(byte[] payload)
    {
        CSharpHlsPackedTransitionV1? contract = JsonSerializer.Deserialize<CSharpHlsPackedTransitionV1>(payload,
            CSharpHlsPackedTransitionV1.Wire);
        return contract?.Schema == CSharpHlsPackedTransitionV1.ElaborationSchema &&
            contract.Selection is { PackedWidth: 0, Fields.Count: 0 } &&
            (contract.ResetBits == "0" || contract.RegisterControls is not null) &&
            contract.OutputPorts is { Count: <= 16 };
    }

    private static byte[][] Decode(IReadOnlyList<CSharpHlsSnapshotFileV1> rows, int maxRows,
        int maxRowBytes, int maxTotalBytes, CancellationToken cancellationToken = default)
    {
        if (rows is null || rows.Count is < 1 || rows.Count > maxRows) throw new ArgumentException("Snapshot row count out of bounds.");
        long total = 0;
        byte[][] result = new byte[rows.Count][];
        for (int i = 0; i < rows.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            CSharpHlsSnapshotFileV1 row = rows[i] ?? throw new ArgumentException("Null snapshot row.");
            if (row.Base64 is null || row.Base64.Length > ((maxRowBytes + 2) / 3) * 4) throw new ArgumentException("Encoded input exceeds limit.");
            byte[] bytes = Convert.FromBase64String(row.Base64);
            total += bytes.Length;
            if (total > maxTotalBytes) throw new ArgumentException("Snapshot total byte budget exceeded.");
            if (bytes.Length is < 1 || bytes.Length > maxRowBytes || !Digest(row.Sha256) ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(row.Sha256)))
                throw new ArgumentException("Snapshot byte SHA-256 mismatch or row size invalid: " + row.Path);
            result[i] = bytes;
        }
        return result;
    }

    private static byte[] FreezeRequest(ReadOnlySpan<byte> bytes, string expectedSha256,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        byte[] frozen = new byte[bytes.Length];
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        const int chunkBytes = 64 * 1024;
        for (int offset = 0; offset < bytes.Length; offset += chunkBytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = Math.Min(chunkBytes, bytes.Length - offset);
            bytes.Slice(offset, count).CopyTo(frozen.AsSpan(offset, count));
            hash.AppendData(frozen.AsSpan(offset, count));
        }
        cancellationToken.ThrowIfCancellationRequested();
        return CryptographicOperations.FixedTimeEquals(hash.GetHashAndReset(),
            Convert.FromHexString(expectedSha256)) ? frozen : [];
    }

    public static string ValidateGeneratorInputs(CSharpHlsGeneratorInputCaptureV1 inputs)
        => ValidateGeneratorInputsCore(inputs, includeAnalyzerDependencies: false);

    public static string ValidateGeneratorInputsV2(CSharpHlsGeneratorInputCaptureV1 inputs)
        => ValidateGeneratorInputsCore(inputs, includeAnalyzerDependencies: true);

    public static string ValidateGeneratorInputsV3(CSharpHlsGeneratorInputCaptureV1 inputs)
        => ValidateGeneratorInputsCore(inputs, includeAnalyzerDependencies: true, includeNuGetBuildEffects: true);

    public static string ValidateGeneratorInputsForCurrentProfile(CSharpHlsGeneratorInputCaptureV1 inputs)
        => inputs.NuGetBuildEffects is not null
            ? ValidateGeneratorInputsV3(inputs)
            : inputs.AnalyzerDependencies is not null
                ? ValidateGeneratorInputsV2(inputs)
                : ValidateGeneratorInputs(inputs);

    private static string ValidateGeneratorInputsCore(CSharpHlsGeneratorInputCaptureV1 inputs,
        bool includeAnalyzerDependencies, bool includeNuGetBuildEffects = false)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        static object ValidateCategory(IReadOnlyList<CSharpHlsSnapshotFileV1> rows, string prefix,
            int maxRows, int maxRowBytes, int maxTotalBytes, bool allowEmpty)
        {
            if (rows is null || rows.Count > maxRows)
                throw new InvalidDataException("Generator input count is outside the " + prefix + " bound.");
            HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase);
            long total = 0;
            List<object> digestRows = [];
            string? previous = null;
            foreach (CSharpHlsSnapshotFileV1 row in rows)
            {
                if (row is null || !SafeSnapshotPath(row.Path) || !row.Path.StartsWith(prefix + "/", StringComparison.Ordinal) ||
                    !paths.Add(row.Path) || (previous is not null && StringComparer.Ordinal.Compare(previous, row.Path) >= 0) ||
                    row.Base64 is null || row.Base64.Length > ((maxRowBytes + 2) / 3) * 4 || !Digest(row.Sha256))
                    throw new InvalidDataException("Generator input path, order or encoding is invalid: " + row?.Path);
                byte[] bytes = Convert.FromBase64String(row.Base64);
                if ((!allowEmpty && bytes.Length == 0) || bytes.Length > maxRowBytes ||
                    !CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(row.Sha256)))
                    throw new InvalidDataException("Generator input byte hash or size is invalid: " + row.Path);
                total += bytes.Length;
                if (total > maxTotalBytes) throw new InvalidDataException("Generator input aggregate byte budget exceeded: " + prefix);
                digestRows.Add(new { row.Path, row.Sha256 });
                previous = row.Path;
            }
            return digestRows.ToArray();
        }

        if (!includeAnalyzerDependencies && inputs.AnalyzerDependencies is { Count: > 0 })
            throw new InvalidDataException("Analyzer dependency inputs require generator-inputs schema v2.");
        if (includeAnalyzerDependencies && inputs.AnalyzerDependencies is null)
            throw new InvalidDataException("Generator-inputs schema v2 requires an analyzerDependencies array.");
        if (!includeNuGetBuildEffects && inputs.NuGetBuildEffects is not null)
            throw new InvalidDataException("NuGet build-effect inputs require generator-inputs schema v3.");
        if (includeNuGetBuildEffects && inputs.NuGetBuildEffects is not null)
            CSharpHlsNuGetBuildEffectProfileCodecV1.Validate(inputs.NuGetBuildEffects);
        if (includeNuGetBuildEffects && inputs.NuGetBuildEffects is null)
            throw new InvalidDataException("Generator-inputs schema v3 requires a pinned NuGet build-effect profile.");
        object shape = includeNuGetBuildEffects ? new
        {
            schema = "circuitweave.csharp-hls-generator-inputs/v3",
            analyzers = ValidateCategory(inputs.Analyzers, "analyzers", 256, 32 * 1024 * 1024, 64 * 1024 * 1024, false),
            analyzerDependencies = ValidateCategory(inputs.AnalyzerDependencies!, "analyzer-dependencies", 2048, 32 * 1024 * 1024, 64 * 1024 * 1024, true),
            additionalFiles = ValidateCategory(inputs.AdditionalFiles, "additional", 2048, 16 * 1024 * 1024, 16 * 1024 * 1024, true),
            analyzerConfigs = ValidateCategory(inputs.AnalyzerConfigs, "analyzer-configs", 256, 4 * 1024 * 1024, 4 * 1024 * 1024, true),
            embeddedFiles = ValidateCategory(inputs.EmbeddedFiles, "embedded", 256, 16 * 1024 * 1024, 16 * 1024 * 1024, true),
            nuGetBuildEffects = inputs.NuGetBuildEffects
        } : includeAnalyzerDependencies ? new
        {
            schema = "circuitweave.csharp-hls-generator-inputs/v2",
            analyzers = ValidateCategory(inputs.Analyzers, "analyzers", 256, 32 * 1024 * 1024, 64 * 1024 * 1024, false),
            analyzerDependencies = ValidateCategory(inputs.AnalyzerDependencies!, "analyzer-dependencies", 2048, 32 * 1024 * 1024, 64 * 1024 * 1024, true),
            additionalFiles = ValidateCategory(inputs.AdditionalFiles, "additional", 2048, 16 * 1024 * 1024, 16 * 1024 * 1024, true),
            analyzerConfigs = ValidateCategory(inputs.AnalyzerConfigs, "analyzer-configs", 256, 4 * 1024 * 1024, 4 * 1024 * 1024, true),
            embeddedFiles = ValidateCategory(inputs.EmbeddedFiles, "embedded", 256, 16 * 1024 * 1024, 16 * 1024 * 1024, true)
        } : new
        {
            schema = "circuitweave.csharp-hls-generator-inputs/v1",
            analyzers = ValidateCategory(inputs.Analyzers, "analyzers", 256, 32 * 1024 * 1024, 64 * 1024 * 1024, false),
            additionalFiles = ValidateCategory(inputs.AdditionalFiles, "additional", 2048, 16 * 1024 * 1024, 16 * 1024 * 1024, true),
            analyzerConfigs = ValidateCategory(inputs.AnalyzerConfigs, "analyzer-configs", 256, 4 * 1024 * 1024, 4 * 1024 * 1024, true),
            embeddedFiles = ValidateCategory(inputs.EmbeddedFiles, "embedded", 256, 16 * 1024 * 1024, 16 * 1024 * 1024, true)
        };
        if (includeAnalyzerDependencies)
        {
            long analyzerClosureBytes = inputs.Analyzers.Sum(row => (long)Convert.FromBase64String(row.Base64).Length) +
                inputs.AnalyzerDependencies!.Sum(row => (long)Convert.FromBase64String(row.Base64).Length);
            if (analyzerClosureBytes > 64L * 1024 * 1024)
                throw new InvalidDataException("Analyzer and analyzer dependency closure exceeds its 64 MiB aggregate bound.");
        }
        byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(shape, Strict);
        return Convert.ToHexString(SHA256.HashData(canonical)).ToLowerInvariant();
    }

    private static PinnedRoslynProjectNodeV1 DecodeProjectNode(CSharpHlsProjectNodeSnapshotV1 node,
        string configuration, string targetFramework, bool generatedSchema, bool perNodeGeneratorInputsSchema,
        bool observationSchema, bool compilerProfileSchema, bool projectLanguageVersionSchema,
        bool projectOutputTypeSchema, bool edgeMetadataSchema, bool frameworkReferenceProfileSchema,
        bool incomingGlobalPropertiesSchema,
        int depth, ref int nodeCount,
        HashSet<string> projectIds, ref long totalSources, ref long totalMetadata, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (node is null || depth > MaxProjectGraphDepth ||
            ++nodeCount > RoslynProjectGraphOwnedClosureAnalyzer.MaxProjectNodes ||
            string.IsNullOrWhiteSpace(node.ProjectId) || !projectIds.Add(node.ProjectId) ||
            !PortableAbsolutePath(node.SourceRoot) || node.SourceRoot.Length > 4096 ||
            node.AssemblyName is not { Length: > 0 and <= 128 } || !Digest(node.ProjectSha256) ||
            (node.TargetFramework is not ("net10.0" or "net11.0" or "netstandard2.0") ||
             (!edgeMetadataSchema && node.TargetFramework != targetFramework)) || node.Configuration != configuration ||
            node.CompileItemMode is not ("ExplicitIncludes" or "SdkDefaults") || node.Defines is null ||
            (compilerProfileSchema && (!CompilerMode(node.NullableMode) || !CompilerMode(node.ImplicitUsingsMode))) ||
            (!compilerProfileSchema && (node.NullableMode is not null || node.ImplicitUsingsMode is not null)) ||
            (projectLanguageVersionSchema && !SupportedProjectLanguageVersion(node.LanguageVersion)) ||
            (!projectLanguageVersionSchema && node.LanguageVersion is not null) ||
            (projectOutputTypeSchema && !SupportedProjectOutputType(node.OutputType)) ||
            (!projectOutputTypeSchema && node.OutputType is not null) ||
            (edgeMetadataSchema && !ValidGlobalPropertiesToRemove(node.GlobalPropertiesToRemove)) ||
            (!edgeMetadataSchema && node.GlobalPropertiesToRemove is not null) ||
            (incomingGlobalPropertiesSchema && !CSharpHlsProjectGlobalPropertyContractV1.IsValid(node.GlobalPropertiesToAdd)) ||
            (!incomingGlobalPropertiesSchema && node.GlobalPropertiesToAdd is not null) ||
            (frameworkReferenceProfileSchema && ((node.TargetFramework == "netstandard2.0") != (node.FrameworkReferenceProfile is not null))) ||
            (!frameworkReferenceProfileSchema && node.FrameworkReferenceProfile is not null) ||
            node.ProjectReferences is null || node.Defines.Count > 32 ||
            !node.Defines.SequenceEqual(node.Defines.Order(StringComparer.Ordinal), StringComparer.Ordinal) ||
            node.Defines.Distinct(StringComparer.Ordinal).Count() != node.Defines.Count ||
            node.Defines.Any(define => !Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(define)) ||
            node.Sources is null || node.Sources.Any(source => source is null || !SafeSnapshotPath(source.Path) ||
                Path.GetExtension(source.Path) != ".cs") || node.MetadataReferences is null ||
            node.MetadataReferences.Any(reference => reference is null || !SafeSnapshotPath(reference.Path)) ||
            (generatedSchema && node.GeneratedSources is null))
            throw new InvalidDataException("Project graph node identity, TFM/configuration or capture pins are invalid.");
        if (!observationSchema && node.GeneratorObservation is not null)
            throw new InvalidDataException("ProjectReference generator observation lineage requires request schema v8.");
        if (node.GeneratorAttestation is not null &&
            (node.GeneratorAttestation.Schema != RoslynGeneratorExecutionAttestationV1Codec.Schema ||
             !Digest(node.GeneratorAttestation.RequestDocumentSha256) || !Digest(node.GeneratorAttestation.RequestDigest) ||
             !Digest(node.GeneratorAttestation.InputSnapshotSha256) || !Digest(node.GeneratorAttestation.ManifestSha256) ||
             !Digest(node.GeneratorAttestation.HostBudgetAttestationSha256) || !Digest(node.GeneratorAttestation.IsolationReceiptSha256) ||
             node.GeneratorAttestation.GeneratedSourceCount != (node.GeneratedSources?.Count ?? 0) ||
             node.GeneratorAttestation.SignatureBase64 is not { Length: >= 80 and <= 256 } ||
             (node.GeneratorObservation is not null &&
              (node.GeneratorObservation.InputSnapshotSha256 != node.GeneratorAttestation.InputSnapshotSha256 ||
               node.GeneratorObservation.SandboxRequestSha256 != node.GeneratorAttestation.RequestDigest ||
               node.GeneratorObservation.GeneratedSourceCount != node.GeneratorAttestation.GeneratedSourceCount))))
            throw new InvalidDataException("ProjectReference generator attestation is malformed or disagrees with captured outputs.");
        if (node.GeneratorInputs is not null && !perNodeGeneratorInputsSchema)
            throw new InvalidDataException("ProjectReference generator inputs require request schema v7 or later; earlier graph schemas cannot bind them.");
        if (node.GeneratedSources is { Count: > 0 } && !perNodeGeneratorInputsSchema)
            throw new InvalidDataException("ProjectReference generated-source lineage requires request schema v7 or later.");
        string? generatorInputsDigest = null;
        if (node.GeneratorInputs is not null)
            generatorInputsDigest = ValidateGeneratorInputsForCurrentProfile(node.GeneratorInputs);
        if (node.Sources.Select(source => source.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != node.Sources.Count ||
            node.MetadataReferences.Select(reference => reference.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != node.MetadataReferences.Count)
            throw new InvalidDataException("Project graph source/reference paths must be unique within each project node.");
        byte[][] sources = Decode(node.Sources, 2048, 4 * 1024 * 1024, 16 * 1024 * 1024, cancellationToken);
        if (compilerProfileSchema && node.ImplicitUsingsMode == "enable" &&
            !HasCapturedGlobalUsings(node.Sources, sources))
            throw new InvalidDataException("ImplicitUsings=enable requires the exact SDK-generated GlobalUsings.g.cs bytes in each project node source snapshot.");
        byte[][] metadata = Decode(node.MetadataReferences, 2048, 32 * 1024 * 1024, 128 * 1024 * 1024, cancellationToken);
        if (frameworkReferenceProfileSchema)
        {
            CSharpHlsFrameworkReferenceProfileCodecV1.Validate(node.FrameworkReferenceProfile, node.TargetFramework,
                node.MetadataReferences.Select(reference => (reference.Path, reference.Sha256)));
            if (node.FrameworkReferenceProfile is not null && node.MetadataReferences.Where(reference => reference.Path.StartsWith(
                    CSharpHlsFrameworkReferenceProfileCodecV1.ReferencePrefix, StringComparison.Ordinal))
                .Select(reference => reference.Base64).Select(value => (long)Convert.FromBase64String(value).Length)
                .Sum() != node.FrameworkReferenceProfile!.ReferenceBytes)
                throw new InvalidDataException("Selected framework reference byte total differs from the pinned profile.");
        }
        PinnedRoslynGeneratedSourceV1[] generatedSources = DecodeGeneratedSources(
            node.GeneratedSources ?? [], node.Sources, cancellationToken);
        if (node.GeneratorInputs is not null &&
            CSharpHlsProjectCaptureV1.ContainsSourceGenerators(node.GeneratorInputs.Analyzers) &&
            generatedSources.Length == 0 &&
            (node.GeneratorObservation is not { GeneratedSourceCount: 0 } || node.GeneratorAttestation is null))
            throw new InvalidDataException("Source generators on ProjectReference nodes require generated outputs or an explicitly observed zero-output result with signed attestation before hardware production.");
        totalSources += sources.Sum(bytes => (long)bytes.Length);
        totalMetadata += metadata.Sum(bytes => (long)bytes.Length);
        if (totalSources > 16 * 1024 * 1024 || totalMetadata > 128 * 1024 * 1024 ||
            (configuration == "Debug" && !node.Defines.Contains("DEBUG")) ||
            (configuration == "Release" && !node.Defines.Contains("RELEASE")))
            throw new InvalidDataException("Project graph aggregate bytes or selected-configuration defines are invalid.");
        if (node.MetadataReferences.Any(reference =>
                !reference.Path.StartsWith("refs/" + node.TargetFramework + "/", StringComparison.Ordinal) &&
                !reference.Path.StartsWith("refs/project/", StringComparison.Ordinal) &&
                !reference.Path.StartsWith("refs/packages/", StringComparison.Ordinal)))
            throw new InvalidDataException("Project graph metadata reference path does not match the selected TFM.");
        List<PinnedRoslynProjectNodeV1> decodedChildren = [];
        foreach (CSharpHlsProjectNodeSnapshotV1 child in node.ProjectReferences)
            decodedChildren.Add(DecodeProjectNode(child, configuration, node.TargetFramework, generatedSchema,
                perNodeGeneratorInputsSchema, observationSchema, compilerProfileSchema, projectLanguageVersionSchema,
                projectOutputTypeSchema, edgeMetadataSchema, frameworkReferenceProfileSchema,
                incomingGlobalPropertiesSchema, depth + 1,
                ref nodeCount, projectIds, ref totalSources, ref totalMetadata, cancellationToken));
        PinnedRoslynProjectNodeV1[] childNodes = decodedChildren.ToArray();
        PinnedRoslynProjectFileV1[] sourceRows = node.Sources.Select((file, index) => new PinnedRoslynProjectFileV1(file.Path, sources[index], file.Sha256)).ToArray();
        PinnedRoslynProjectFileV1[] referenceRows = node.MetadataReferences.Select((file, index) => new PinnedRoslynProjectFileV1(file.Path, metadata[index], file.Sha256)).ToArray();
        return new PinnedRoslynProjectNodeV1(node.ProjectId, node.AssemblyName, sourceRows, referenceRows,
            node.Defines, childNodes, node.ProjectSha256, node.TargetFramework, node.Configuration,
            generatedSources, generatorInputsDigest, node.CompileItemMode,
            DecodeGeneratorObservation(node.GeneratorObservation, generatedSources, generatorInputsDigest),
            compilerProfileSchema ? node.NullableMode! : "disable",
            compilerProfileSchema ? node.ImplicitUsingsMode! : "disable",
            projectLanguageVersionSchema ? node.LanguageVersion! : null,
            projectOutputTypeSchema ? node.OutputType! : null,
            edgeMetadataSchema ? node.GlobalPropertiesToRemove! : null,
            frameworkReferenceProfileSchema ? node.FrameworkReferenceProfile : null,
            incomingGlobalPropertiesSchema ? node.GlobalPropertiesToAdd! : null);
    }

    private static bool ValidGlobalPropertiesToRemove(IReadOnlyList<string>? values) =>
        values is not null && values.Count <= 32 &&
        values.SequenceEqual(values.Order(StringComparer.Ordinal), StringComparer.Ordinal) &&
        values.Distinct(StringComparer.OrdinalIgnoreCase).Count() == values.Count &&
        values.All(IsMsBuildPropertyIdentifier);

    private static bool IsMsBuildPropertyIdentifier(string? value) =>
        value is { Length: > 0 and <= 128 } &&
        (IsAsciiLetter(value[0]) || value[0] == '_') &&
        value.All(character => IsAsciiLetter(character) || character is >= '0' and <= '9' || character == '_');

    private static bool IsAsciiLetter(char value) => value is >= 'A' and <= 'Z' or >= 'a' and <= 'z';

    private static bool SupportedProjectLanguageVersion(string? version) => version is "13.0" or "15.0";

    private static bool SupportedProjectOutputType(string? outputType) => outputType is "Library" or "Exe";

    private static bool ProjectOutputTypesPresent(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.All(node => node is not null && SupportedProjectOutputType(node.OutputType) &&
            ProjectOutputTypesPresent(node.ProjectReferences)) ?? true;

    private static bool ContainsProjectOutputTypes(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node is null || node.OutputType is not null ||
            ContainsProjectOutputTypes(node.ProjectReferences)) == true;

    private static bool ProjectLanguageVersionsPresent(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.All(node => node is not null && SupportedProjectLanguageVersion(node.LanguageVersion) &&
            ProjectLanguageVersionsPresent(node.ProjectReferences)) ?? true;

    private static bool ContainsProjectLanguageVersions(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node is null || node.LanguageVersion is not null ||
            ContainsProjectLanguageVersions(node.ProjectReferences)) == true;

    private static bool ContainsGeneratedSources(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node.GeneratedSources is { Count: > 0 } || ContainsGeneratedSources(node.ProjectReferences)) == true;

    private static bool CompilerMode(string? mode) => mode is "disable" or "enable";

    private static bool HasCapturedGlobalUsings(IReadOnlyList<CSharpHlsSnapshotFileV1> files, byte[][] bytes)
    {
        for (int i = 0; i < files.Count; i++)
        {
            string path = files[i].Path.Replace('\\', '/');
            if (path.StartsWith("sdk-generated/", StringComparison.Ordinal) &&
                path.EndsWith("GlobalUsings.g.cs", StringComparison.Ordinal) &&
                System.Text.Encoding.UTF8.GetString(bytes[i]).Contains("global using ", StringComparison.Ordinal))
                return true;
        }
        return false;
    }

    private static bool CompilerModesPresent(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.All(node => node is not null && CompilerMode(node.NullableMode) && CompilerMode(node.ImplicitUsingsMode) &&
            CompilerModesPresent(node.ProjectReferences)) ?? true;

    private static bool ContainsCompilerModes(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node is null || node.NullableMode is not null || node.ImplicitUsingsMode is not null ||
            ContainsCompilerModes(node.ProjectReferences)) == true;

    private static bool ContainsGeneratedSourcesField(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node.GeneratedSources is not null || ContainsGeneratedSourcesField(node.ProjectReferences)) == true;

    private static bool ContainsGeneratorInputs(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node.GeneratorInputs is not null || ContainsGeneratorInputs(node.ProjectReferences)) == true;

    private static bool ContainsNuGetBuildEffects(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node is null || node.GeneratorInputs?.NuGetBuildEffects is not null ||
            ContainsNuGetBuildEffects(node.ProjectReferences)) == true;

    private static bool ContainsFrameworkReferenceProfile(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node is null || node.FrameworkReferenceProfile is not null ||
            ContainsFrameworkReferenceProfile(node.ProjectReferences)) == true;

    private static bool ProjectNodeHasGeneratedSources(PinnedRoslynProjectNodeV1 node) =>
        node.GeneratedSources.Count > 0 || node.ProjectReferences.Any(ProjectNodeHasGeneratedSources);

    private static bool ProjectNodeHasGeneratorInputs(PinnedRoslynProjectNodeV1 node) =>
        node.GeneratorInputsSha256 is not null || node.ProjectReferences.Any(ProjectNodeHasGeneratorInputs);

    private static bool HasUnobservedAnalyzerInputs(CSharpHlsSnapshotV1 snapshot)
    {
        static bool ConfirmedZeroOutput(CSharpHlsGeneratorObservationV1? observation,
            RoslynGeneratorExecutionAttestationV1? attestation) =>
            observation is { GeneratedSourceCount: 0 } && attestation is not null;

        static bool NodeHasUnobservedAnalyzers(CSharpHlsProjectNodeSnapshotV1 node) =>
            node.GeneratorInputs?.Analyzers.Count > 0 && node.GeneratedSources is not { Count: > 0 } &&
                !ConfirmedZeroOutput(node.GeneratorObservation, node.GeneratorAttestation) ||
            node.ProjectReferences.Any(NodeHasUnobservedAnalyzers);
        return snapshot.GeneratorInputs?.Analyzers.Count > 0 && snapshot.GeneratedSources is not { Count: > 0 } &&
                !ConfirmedZeroOutput(snapshot.GeneratorObservation, snapshot.GeneratorAttestation) ||
            (snapshot.ProjectReferences ?? []).Any(NodeHasUnobservedAnalyzers);
    }

    private static bool TryFindUnobservedAnalyzerInputs(CSharpHlsSnapshotV1 snapshot,
        out string nodeIdentity, out string analyzerEvidence)
    {
        static bool ConfirmedZeroOutput(CSharpHlsGeneratorObservationV1? observation,
            RoslynGeneratorExecutionAttestationV1? attestation) =>
            observation is { GeneratedSourceCount: 0 } && attestation is not null;
        static string Identity(string projectId, string assemblyName, string sourceRoot) =>
            $"ProjectReference '{projectId}' ({assemblyName}) at '{sourceRoot}'";
        static string Analyzers(CSharpHlsGeneratorInputCaptureV1? inputs) =>
            inputs?.Analyzers is { Count: > 0 } rows
                ? string.Join(", ", rows.Select(row => $"'{row.Path}' sha256={row.Sha256}"))
                : "<captured analyzer list unavailable>";
        static bool Visit(CSharpHlsProjectNodeSnapshotV1 node, out string identity, out string analyzers)
        {
            if (node.GeneratorInputs?.Analyzers.Count > 0 && node.GeneratedSources is not { Count: > 0 } &&
                !ConfirmedZeroOutput(node.GeneratorObservation, node.GeneratorAttestation))
            {
                identity = Identity(node.ProjectId, node.AssemblyName, node.SourceRoot);
                analyzers = Analyzers(node.GeneratorInputs);
                return true;
            }
            foreach (CSharpHlsProjectNodeSnapshotV1 child in node.ProjectReferences)
                if (Visit(child, out identity, out analyzers)) return true;
            identity = analyzers = string.Empty;
            return false;
        }

        if (snapshot.GeneratorInputs?.Analyzers.Count > 0 && snapshot.GeneratedSources is not { Count: > 0 } &&
            !ConfirmedZeroOutput(snapshot.GeneratorObservation, snapshot.GeneratorAttestation))
        {
            nodeIdentity = $"root project '{snapshot.AssemblyName}' at '{snapshot.SourceRoot}'";
            analyzerEvidence = Analyzers(snapshot.GeneratorInputs);
            return true;
        }
        foreach (CSharpHlsProjectNodeSnapshotV1 node in snapshot.ProjectReferences ?? [])
            if (Visit(node, out nodeIdentity, out analyzerEvidence)) return true;
        nodeIdentity = analyzerEvidence = string.Empty;
        return false;
    }

    private static bool TryFindUnattestedGeneratorInputs(CSharpHlsSnapshotV1 snapshot,
        out string nodeIdentity, out string analyzerEvidence)
    {
        static string Analyzers(CSharpHlsGeneratorInputCaptureV1? inputs) =>
            inputs?.Analyzers is { Count: > 0 } rows
                ? string.Join(", ", rows.Select(row => $"'{row.Path}' sha256={row.Sha256}"))
                : "<captured analyzer list unavailable>";
        static bool Visit(CSharpHlsProjectNodeSnapshotV1 node, out string identity, out string analyzers)
        {
            if (node.GeneratorInputs is { } inputs &&
                CSharpHlsProjectCaptureV1.ContainsSourceGenerators(inputs.Analyzers) &&
                node.GeneratorAttestation is null)
            {
                identity = $"ProjectReference '{node.ProjectId}' ({node.AssemblyName}) at '{node.SourceRoot}'";
                analyzers = Analyzers(inputs);
                return true;
            }
            foreach (CSharpHlsProjectNodeSnapshotV1 child in node.ProjectReferences)
                if (Visit(child, out identity, out analyzers)) return true;
            identity = analyzers = string.Empty;
            return false;
        }

        if (snapshot.GeneratorInputs is { } rootInputs &&
            CSharpHlsProjectCaptureV1.ContainsSourceGenerators(rootInputs.Analyzers) &&
            snapshot.GeneratorAttestation is null)
        {
            nodeIdentity = $"root project '{snapshot.AssemblyName}' at '{snapshot.SourceRoot}'";
            analyzerEvidence = Analyzers(rootInputs);
            return true;
        }
        foreach (CSharpHlsProjectNodeSnapshotV1 node in snapshot.ProjectReferences ?? [])
            if (Visit(node, out nodeIdentity, out analyzerEvidence)) return true;
        nodeIdentity = analyzerEvidence = string.Empty;
        return false;
    }

    private static bool HasGeneratedSourceAnalyzerLineageMismatch(CSharpHlsSnapshotV1 snapshot)
    {
        static bool Mismatch(IReadOnlyList<CSharpHlsGeneratedSourceV1>? generatedSources,
            CSharpHlsGeneratorInputCaptureV1? generatorInputs) =>
            generatedSources is { Count: > 0 } && (generatorInputs?.Analyzers is null ||
                generatedSources.Any(generated => generated is null ||
                    !generatorInputs.Analyzers.Any(analyzer => analyzer is not null &&
                        string.Equals(analyzer.Path, generated.AnalyzerPath, StringComparison.Ordinal) &&
                        string.Equals(analyzer.Sha256, generated.AnalyzerSha256, StringComparison.Ordinal))));

        static bool NodeMismatch(CSharpHlsProjectNodeSnapshotV1 node) =>
            Mismatch(node.GeneratedSources, node.GeneratorInputs) || node.ProjectReferences.Any(NodeMismatch);

        return Mismatch(snapshot.GeneratedSources, snapshot.GeneratorInputs) ||
            (snapshot.ProjectReferences ?? []).Any(NodeMismatch);
    }

    private static bool HasMalformedProjectGraph(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes)
    {
        foreach (CSharpHlsProjectNodeSnapshotV1? node in nodes ?? [])
            if (node is null || node.ProjectReferences is null || HasMalformedProjectGraph(node.ProjectReferences))
                return true;
        return false;
    }

    private static bool ProjectNodeHasGeneratorObservation(PinnedRoslynProjectNodeV1 node) =>
        node.GeneratorObservation is not null || node.ProjectReferences.Any(ProjectNodeHasGeneratorObservation);

    private static bool ContainsGeneratorAttestation(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes is not null && nodes.Any(node => node.GeneratorAttestation is not null ||
            ContainsGeneratorAttestation(node.ProjectReferences));

    private static bool ValidAttestationShape(RoslynGeneratorExecutionAttestationV1 value,
        CSharpHlsGeneratorObservationV1? observation, int generatedCount) =>
        value.Schema == RoslynGeneratorExecutionAttestationV1Codec.Schema &&
        !string.IsNullOrWhiteSpace(value.KeyId) && value.KeyId.Length <= 128 &&
        Digest(value.RequestDocumentSha256) && Digest(value.RequestDigest) &&
        Digest(value.InputSnapshotSha256) && Digest(value.ManifestSha256) &&
        Digest(value.HostBudgetAttestationSha256) && Digest(value.IsolationReceiptSha256) &&
        value.GeneratedSourceCount == generatedCount && value.GeneratedSourceCount is >= 0 and <= 2048 &&
        value.SignatureBase64 is { Length: >= 80 and <= 256 } &&
        (observation is null || (observation.InputSnapshotSha256 == value.InputSnapshotSha256 &&
            observation.SandboxRequestSha256 == value.RequestDigest &&
            observation.GeneratedSourceCount == value.GeneratedSourceCount));

    private static bool ContainsGeneratorObservation(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node.GeneratorObservation is not null || ContainsGeneratorObservation(node.ProjectReferences)) == true;

    private static PinnedRoslynGeneratorObservationV1? DecodeGeneratorObservation(
        CSharpHlsGeneratorObservationV1? observation,
        IReadOnlyList<PinnedRoslynGeneratedSourceV1> generatedSources, string? generatorInputsDigest) => observation is null ? null :
        PinnedRoslynProjectNodeV1.ValidateObservation(new PinnedRoslynGeneratorObservationV1(
            observation.InputSnapshotSha256, observation.SandboxRequestSha256,
            observation.GeneratedSourceCount, observation.Evidence, observation.Execution),
            generatedSources, generatorInputsDigest);

    private static PinnedRoslynGeneratedSourceV1[] DecodeGeneratedSources(
        IReadOnlyList<CSharpHlsGeneratedSourceV1> generatedSources,
        IReadOnlyList<CSharpHlsSnapshotFileV1> sourceFiles, CancellationToken cancellationToken = default)
    {
        if (generatedSources is null || generatedSources.Count > 2048)
            throw new InvalidDataException("Generated-source provenance count is outside its bound.");
        Dictionary<string, string> sourceHashes = sourceFiles.ToDictionary(file => file.Path,
            file => file.Sha256, StringComparer.OrdinalIgnoreCase);
        string? previous = null;
        string? inputSnapshotSha = null;
        string? sandboxRequestSha = null;
        foreach (CSharpHlsGeneratedSourceV1 generated in generatedSources)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (generated is null || !SafeSnapshotPath(generated.Path) ||
                !generated.Path.StartsWith("generated/", StringComparison.Ordinal) || Path.GetExtension(generated.Path) != ".cs" ||
                generated.HintName is not { Length: > 0 and <= 1024 } || generated.HintName.Any(char.IsControl) ||
                generated.GeneratorTypeIdentity is not { Length: > 0 and <= 1024 } || generated.GeneratorTypeIdentity.Any(char.IsControl) ||
                generated.AnalyzerPath is null || !SafeSnapshotPath(generated.AnalyzerPath) ||
                !generated.AnalyzerPath.StartsWith("analyzers/", StringComparison.Ordinal) ||
                !Digest(generated.AnalyzerSha256) || !Digest(generated.Sha256) ||
                !Digest(generated.InputSnapshotSha256) || !Digest(generated.SandboxRequestSha256) ||
                generated.Evidence != "StructuralOnly" || generated.Execution != "NotEstablished" ||
                (inputSnapshotSha is not null && inputSnapshotSha != generated.InputSnapshotSha256) ||
                (sandboxRequestSha is not null && sandboxRequestSha != generated.SandboxRequestSha256) ||
                !sourceHashes.TryGetValue(generated.Path, out string? sourceSha) || sourceSha != generated.Sha256 ||
                !string.Equals(generated.Path, "generated/" + generated.AnalyzerSha256[..16] + "/" +
                    Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(generated.GeneratorTypeIdentity))).ToLowerInvariant()[..16] +
                    "/" + generated.HintName, StringComparison.Ordinal) ||
                (previous is not null && StringComparer.Ordinal.Compare(previous, generated.Path) >= 0))
                throw new InvalidDataException("Generated-source provenance must be sorted and bind source bytes, analyzer SHA and generator identity.");
            inputSnapshotSha ??= generated.InputSnapshotSha256;
            sandboxRequestSha ??= generated.SandboxRequestSha256;
            byte[] content;
            try { content = Convert.FromBase64String(sourceFiles.Single(file => file.Path == generated.Path).Base64); }
            catch (FormatException ex) { throw new InvalidDataException("Generated source bytes are malformed base64.", ex); }
            if (Convert.ToHexString(SHA256.HashData(content)).ToLowerInvariant() != generated.Sha256)
                throw new InvalidDataException("Generated source SHA does not match captured source bytes.");
            try { _ = new System.Text.UTF8Encoding(false, true).GetString(content); }
            catch (System.Text.DecoderFallbackException ex) { throw new InvalidDataException("Generated source bytes are not strict UTF-8.", ex); }
            previous = generated.Path;
        }
        return generatedSources.Select(generated => new PinnedRoslynGeneratedSourceV1(
            generated.Path, generated.HintName, generated.GeneratorTypeIdentity,
            generated.AnalyzerPath, generated.AnalyzerSha256, generated.Sha256,
            generated.InputSnapshotSha256, generated.SandboxRequestSha256,
            generated.Evidence, generated.Execution)).ToArray();
    }

    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool SafeSnapshotPath(string? value) => value is { Length: > 0 and <= 4096 } &&
        !value.Contains('\\') && !value.Contains(':') && !value.Any(char.IsControl) &&
        value.Split('/').All(part => part is not ("" or "." or ".."));
    private static bool PortableAbsolutePath(string value)
    {
        bool drive = value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':' &&
            value[2] is '\\' or '/';
        bool unc = value.StartsWith("\\\\", StringComparison.Ordinal) ||
            value.StartsWith("//", StringComparison.Ordinal);
        bool posix = value.StartsWith('/');
        return (drive || unc || posix) && !value.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries)
            .Any(part => part is "." or "..");
    }
    private static (bool BuildEffects, bool EdgeMetadata, bool Framework, bool Incoming)
        InspectRequestProperties(ReadOnlySequence<byte> bytes, CancellationToken cancellationToken,
            int snapshotStart, int snapshotLength)
    {
        bool buildEffects = false, edgeMetadata = false, framework = false, incoming = false;
        Utf8JsonReader reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = 16 });
        bool snapshotSeen = false;
        bool snapshotComplete = false;
        bool expectSnapshot = false;
        Stack<HashSet<string>> scopes = new();
        while (reader.Read())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (expectSnapshot)
            {
                if (reader.TokenType != JsonTokenType.StartObject || reader.TokenStartIndex != snapshotStart)
                    throw new JsonException("Snapshot segment must start at the root snapshot value.");
                snapshotSeen = true;
                expectSnapshot = false;
            }
            if (snapshotSeen && !snapshotComplete && reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == 1)
            {
                if (reader.BytesConsumed != snapshotStart + snapshotLength)
                    throw new JsonException("Snapshot segment must end exactly at the root snapshot boundary.");
                snapshotComplete = true;
            }
            if (reader.TokenType == JsonTokenType.StartObject)
                scopes.Push(new HashSet<string>(StringComparer.Ordinal));
            else if (reader.TokenType == JsonTokenType.EndObject)
                scopes.Pop();
            else if (reader.TokenType == JsonTokenType.PropertyName)
            {
                string name = reader.GetString()!;
                if (snapshotStart >= 0 && reader.CurrentDepth == 1 && name == "snapshot") expectSnapshot = true;
                if (!scopes.Peek().Add(name)) throw new JsonException("Duplicate request property: " + name);
                switch (name)
                {
                    case "nuGetBuildEffects": buildEffects = true; break;
                    case "globalPropertiesToRemove": edgeMetadata = true; break;
                    case "frameworkReferenceProfile": framework = true; break;
                    case "globalPropertiesToAdd": incoming = true; break;
                }
            }
        }
        if (snapshotStart >= 0 && !snapshotComplete) throw new JsonException("Missing snapshot segment.");
        return (buildEffects, edgeMetadata, framework, incoming);
    }
    private static bool Identifier(string? value) => value is { Length: > 0 and <= 512 } &&
        value.Split('.').All(part => Microsoft.CodeAnalysis.CSharp.SyntaxFacts.IsValidIdentifier(part));
    private static CSharpHlsRequestResultV2 Refuse(string code, string message) => new("Refused", code, message);
}
