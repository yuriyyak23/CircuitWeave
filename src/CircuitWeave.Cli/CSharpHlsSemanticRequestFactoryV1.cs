using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;

namespace CircuitWeave.Cli;

/// <summary>Typed semantic inputs layered onto one byte-pinned Core project capture.</summary>
public sealed record CSharpHlsSemanticRequestContextV1(
    string SchemaVersion,
    string ProfileId,
    string Configuration,
    CSharpHlsRootSelectorV1 Root,
    CSharpHlsIntentV1 Intent,
    CSharpHlsTargetV1 Target,
    CSharpHlsToolchainV1 Toolchain,
    CSharpHlsSourceIdentityV1 SourceIdentity,
    string CompanionSha256,
    byte[] CompanionBytes);

public sealed record CSharpHlsSemanticRequestFactoryResultV1(
    string Status,
    string Code,
    string Message,
    string? RequestSha256 = null,
    byte[]? RequestBytes = null);

public sealed record CSharpHlsSemanticContextBindingResultV1(
    string Status,
    string Code,
    string Message,
    string? ContextSha256 = null,
    byte[]? ContextBytes = null);

/// <summary>Externally pinned trust material used to confirm signed generator manifests.</summary>
public sealed record CSharpHlsGeneratorAttestationTrustV1(
    string KeyId,
    byte[] PublicKeyPem,
    string PublicKeySha256)
{
    public IReadOnlyDictionary<string, ReadOnlyMemory<byte>>? PinnedSandboxRequests { get; init; }
}

/// <summary>
/// Creates the semantic request without evaluating or rebuilding a capture. The capture's exact bytes,
/// external pin, project graph, compiler inputs and generator lineage are carried forward unchanged.
/// </summary>
public static class CSharpHlsSemanticRequestFactoryV1
{
    public const string ContextSchema = "circuitweave.csharp-hls-semantic-context/v1";
    public const int MaxCompanionBytes = 8 * 1024 * 1024;
    public const int MaxSemanticContextBytes = 12 * 1024 * 1024;
    private static readonly JsonSerializerOptions StrictJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = false,
        MaxDepth = 16
    };

    public static CSharpHlsSemanticRequestFactoryResultV1 Create(
        ReadOnlySpan<byte> captureBytes,
        string expectedCaptureSha256,
        CSharpHlsSemanticRequestContextV1 context,
        CSharpHlsGeneratorAttestationTrustV1? generatorTrust = null)
    {
        if (captureBytes.Length is < 1 or > CSharpHlsRequestReaderV2.MaxRequestBytes ||
            !IsSha256(expectedCaptureSha256))
            return Refuse("CWHLS1001", "Capture size or externally pinned capture SHA-256 is invalid.");

        // The caller may have supplied a span over a mutable array. Freeze it once so the
        // external pin, parsed capture and request lineage all refer to the same bytes.
        byte[] captureSnapshot = SnapshotCaptureBytes(captureBytes);
        return CreateFromCaptureSnapshot(captureSnapshot, expectedCaptureSha256, context, generatorTrust);
    }

    /// <summary>Create one registered multi-output request around an unchanged, strictly validated scalar request.</summary>
    public static CSharpHlsSemanticRequestFactoryResultV1 CreateTransition(ReadOnlySpan<byte> captureBytes,
        string expectedCaptureSha256, CSharpHlsSemanticRequestContextV1 context, CSharpHlsTransitionV1 transition,
        CSharpHlsGeneratorAttestationTrustV1? generatorTrust = null)
    {
        if (transition?.Results is not { Count: >= 1 and <= 16 } ||
            captureBytes.Length is < 1 or > CSharpHlsRequestReaderV2.MaxRequestBytes || !IsSha256(expectedCaptureSha256))
            return Refuse("CWHLS1018", "Missing bounded capture, pin or state equation list.");
        CSharpHlsTransitionV1 frozen = transition with { Results = Array.AsReadOnly(transition.Results.ToArray()) };
        return CreateFromCaptureSnapshot(SnapshotCaptureBytes(captureBytes), expectedCaptureSha256, context,
            generatorTrust, transition: frozen);
    }

    internal static byte[] SnapshotCaptureBytes(ReadOnlySpan<byte> captureBytes) => captureBytes.ToArray();

    internal static CSharpHlsSemanticRequestContextV1 SnapshotContext(CSharpHlsSemanticRequestContextV1 context)
    {
        ArgumentNullException.ThrowIfNull(context);
        CSharpHlsRootSelectorV1? root = context.Root;
        if (root?.ParameterTypes is { } parameterTypes)
        {
            if (parameterTypes.Count > 16)
                throw new InvalidDataException("Root selector exceeds the 16-parameter snapshot bound.");
            root = root with { ParameterTypes = parameterTypes.ToArray() };
        }
        return context with
        {
            Root = root!,
            CompanionBytes = context.CompanionBytes is { Length: > 0 and <= MaxCompanionBytes } companionBytes
                ? companionBytes.ToArray()
                : context.CompanionBytes
        };
    }

    internal static CSharpHlsSemanticRequestFactoryResultV1 CreateFromCaptureSnapshot(
        byte[] captureSnapshot,
        string expectedCaptureSha256,
        CSharpHlsSemanticRequestContextV1 context,
        CSharpHlsGeneratorAttestationTrustV1? generatorTrust = null,
        bool capturePinAlreadyVerified = false, CSharpHlsTransitionV1? transition = null)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(captureSnapshot);
            if (captureSnapshot.Length is < 1 or > CSharpHlsRequestReaderV2.MaxRequestBytes ||
                !IsSha256(expectedCaptureSha256))
                return Refuse("CWHLS1001", "Capture size or externally pinned capture SHA-256 is invalid.");
            if (!capturePinAlreadyVerified &&
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(captureSnapshot), Convert.FromHexString(expectedCaptureSha256)))
                return Refuse("CWHLS1001", "Capture size or externally pinned capture SHA-256 is invalid.");
            context = SnapshotContext(context);

            RejectDuplicateProperties(captureSnapshot);
            CSharpHlsProjectCaptureResultV1? capture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(captureSnapshot, StrictJson);
            if (capture is not null) CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(capture);
            if (capture is null || capture.SchemaVersion is not (CSharpHlsProjectCaptureV1.Schema or CSharpHlsProjectCaptureV1.SchemaWithHostAttestation or CSharpHlsProjectCaptureV1.SchemaWithCompilerProfile or CSharpHlsProjectCaptureV1.SchemaWithGraphRoot or CSharpHlsProjectCaptureV1.SchemaWithSdkRoslynFalseProfile or CSharpHlsProjectCaptureV1.SchemaWithProjectLanguageVersion or CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType or CSharpHlsProjectCaptureV1.SchemaWithNuGetBuildEffects or CSharpHlsProjectCaptureV1.SchemaWithProjectEdgeMetadata or CSharpHlsProjectCaptureV1.SchemaWithFrameworkReferenceProfile or CSharpHlsProjectCaptureV1.SchemaWithIncomingGlobalProperties) ||
                capture.Status != "CapturedSdkEvaluatedCompileItems" || capture.Coverage != "ProjectEvaluated" ||
                capture.Snapshot is null || capture.Snapshot.Coverage != capture.Coverage ||
                capture.Snapshot.TargetFramework != capture.TargetFramework || capture.Snapshot.ProjectSha256 != capture.ProjectSha256)
                return Refuse("CWHLS1002", "Capture schema, status or snapshot identity is unsupported.");
            if (context.SchemaVersion != ContextSchema || context.ProfileId is not (CSharpHlsRequestReaderV2.Profile or CSharpHlsPackedTransitionV1.Profile or CSharpHlsRamTransitionV1.Profile) || context.Root is null || context.Intent is null ||
                context.Target is null || context.Toolchain is null || context.SourceIdentity is null || context.CompanionBytes is null ||
                context.CompanionBytes.Length is < 1 or > MaxCompanionBytes ||
                !IsSha256(context.CompanionSha256) ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(context.CompanionBytes), Convert.FromHexString(context.CompanionSha256)))
                return Refuse("CWHLS1002", "Semantic context profile or companion byte pin is invalid.");
            if (!string.Equals(context.Configuration, capture.Configuration, StringComparison.Ordinal))
                return Refuse("CWHLS1013", "Semantic context configuration does not match the captured project configuration.");
            if (capture.SdkVersion != context.Toolchain.SdkVersion)
                return Refuse("CWHLS1006", "Semantic context SDK does not match the SDK recorded in the capture.");

            if (HasUnobservedGenerators(capture.Snapshot, generatorTrust, capture.Configuration))
                return Refuse("CWHLS1017", "Captured analyzer inputs require a distinct, trusted signed manifest per project node, including zero outputs.");
            string requestSchema = capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithIncomingGlobalProperties
                ? CSharpHlsRequestReaderV2.SchemaWithIncomingGlobalProperties
                : capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithFrameworkReferenceProfile
                ? CSharpHlsRequestReaderV2.SchemaWithFrameworkReferenceProfile
                : capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectEdgeMetadata
                ? CSharpHlsRequestReaderV2.SchemaWithProjectEdgeMetadata
                : capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithNuGetBuildEffects
                ? CSharpHlsRequestReaderV2.SchemaWithNuGetBuildEffects
                : capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType
                ? CSharpHlsRequestReaderV2.SchemaWithProjectOutputType
                : capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectLanguageVersion
                ? CSharpHlsRequestReaderV2.SchemaWithProjectLanguageVersion
                : capture.SchemaVersion is CSharpHlsProjectCaptureV1.SchemaWithCompilerProfile or CSharpHlsProjectCaptureV1.SchemaWithGraphRoot or CSharpHlsProjectCaptureV1.SchemaWithSdkRoslynFalseProfile
                    ? CSharpHlsRequestReaderV2.SchemaWithCompilerProfile
                : CSharpHlsRequestReaderV2.SchemaWithCaptureIdentity;
            CSharpHlsSnapshotV1 requestSnapshot = capture.Snapshot;
            if (requestSchema is CSharpHlsRequestReaderV2.SchemaWithNuGetBuildEffects or CSharpHlsRequestReaderV2.SchemaWithProjectEdgeMetadata or CSharpHlsRequestReaderV2.SchemaWithFrameworkReferenceProfile or CSharpHlsRequestReaderV2.SchemaWithIncomingGlobalProperties)
                requestSnapshot = EnsureGeneratedSourcesArrays(requestSnapshot);
            CSharpHlsRequestV2 request = new(requestSchema,
                context.ProfileId, context.Configuration,
                requestSnapshot, context.Root, context.Intent, context.Target, context.Toolchain,
                context.SourceIdentity,
                new CSharpHlsCompanionPayloadV1(context.CompanionSha256.ToLowerInvariant(),
                    Convert.ToBase64String(context.CompanionBytes)), expectedCaptureSha256.ToLowerInvariant());
            byte[] requestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(request);
            string requestSha256 = Sha256(requestBytes);
            if (context.ProfileId == CSharpHlsPackedTransitionV1.Profile &&
                TryReadPackedElaboration(context.CompanionBytes, out CSharpHlsPackedTransitionV1? elaboration))
            {
                CSharpHlsRequestResultV2 pinned = CSharpHlsRequestReaderV2.ReadPackedElaborationForFactory(
                    requestBytes, requestSha256);
                if (pinned.Status != "Ready" || pinned.Inputs is null)
                    return Refuse(pinned.Code, pinned.Message);
                CSharpHlsPackedTransitionV1 resolved = ResolvePackedElaboration(elaboration!,
                    new BoundedRoslynHardwareFrontend(pinned.Inputs), context.Root, cancellationToken: default);
                byte[] resolvedBytes = resolved.SerializeCanonical();
                context = context with
                {
                    Intent = context.Intent with { ResultWidth = resolved.Selection.PackedWidth },
                    CompanionBytes = resolvedBytes,
                    CompanionSha256 = Sha256(resolvedBytes)
                };
                request = request with
                {
                    Intent = context.Intent,
                    Companion = new CSharpHlsCompanionPayloadV1(context.CompanionSha256,
                        Convert.ToBase64String(context.CompanionBytes))
                };
                requestBytes = CSharpHlsRequestReaderV2.SerializeCanonical(request);
                requestSha256 = Sha256(requestBytes);
            }
            CSharpHlsRequestResultV2 validation = CSharpHlsRequestReaderV2.ReadForProduction(requestBytes, requestSha256, out _);
            if (validation.Status != "Ready")
                return Refuse(validation.Code, validation.Message);
            if (transition is not null)
            {
                if (validation.SelectedRoot is null || validation.Companions is null)
                    return Refuse("CWHLS1018", "Missing exact transition root.");
                transition.Validate(validation.Companions, validation.SelectedRoot.RootId);
                byte[] contract = JsonSerializer.SerializeToUtf8Bytes(transition, StrictJson);
                if (contract.Length > 16384 ||
                    requestBytes.Length + contract.Length + 256 > CSharpHlsRequestReaderV2.MaxRequestBytes)
                    return Refuse("CWHLS1018", "Transition exceeds the contract or request byte budget.");
                using MemoryStream buffer = new MemoryStream(requestBytes.Length + contract.Length + 256);
                using (Utf8JsonWriter writer = new Utf8JsonWriter(buffer))
                {
                    writer.WriteStartObject();
                    writer.WriteString("schemaVersion", CSharpHlsTransitionV1.Schema);
                    writer.WritePropertyName("transition");
                    writer.WriteRawValue(contract, skipInputValidation: true);
                    writer.WriteString("requestSha256", requestSha256);
                    writer.WritePropertyName("request");
                    writer.WriteRawValue(requestBytes, skipInputValidation: true);
                    writer.WriteEndObject();
                }
                requestBytes = buffer.ToArray();
                requestSha256 = Sha256(requestBytes);
            }
            return new("Ready", "CWHLS2000", "Canonical semantic HLS request created from the pinned capture.",
                requestSha256, requestBytes);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException or FormatException or CryptographicException)
        {
            return Refuse("CWHLS1002", "Capture or semantic context is malformed: " + ex.Message);
        }
    }

    private static bool TryReadPackedElaboration(byte[] payload,
        out CSharpHlsPackedTransitionV1? elaboration)
    {
        elaboration = JsonSerializer.Deserialize<CSharpHlsPackedTransitionV1>(payload,
            CSharpHlsPackedTransitionV1.Wire);
        return elaboration?.Schema == CSharpHlsPackedTransitionV1.ElaborationSchema;
    }

    private static CSharpHlsPackedTransitionV1 ResolvePackedElaboration(
        CSharpHlsPackedTransitionV1 elaboration, BoundedRoslynHardwareFrontend frontend,
        CSharpHlsRootSelectorV1 root, CancellationToken cancellationToken)
    {
        if (elaboration.Selection is not { PackedWidth: 0, Fields.Count: 0 } selection ||
            elaboration.RegisterControls is null && elaboration.ResetBits != "0" ||
            elaboration.RegisterControls is not null && elaboration.ResetBits is not null ||
            elaboration.OutputPorts is null || elaboration.OutputPorts.Count > 16)
            throw new InvalidDataException("Packed elaboration requires an empty zero-width selection and either reset '0' or explicit register controls.");
        HashSet<string> observable = elaboration.OutputPorts.Keys.ToHashSet(StringComparer.Ordinal);
        if (elaboration.RegisterControls is { } controlsByField)
            observable.UnionWith(controlsByField.Keys);
        PackedStateSelectionV1 resolvedSelection = frontend.InferPackedStateLayout(selection, observable, cancellationToken);
        if (resolvedSelection.Fields.Count is < 1 or > 16 || root.GenericArity != 0 ||
            root.ParameterTypes is null || (uint)resolvedSelection.StateOrdinal >= (uint)root.ParameterTypes.Count)
            throw new InvalidDataException("Inferred packed state exceeds the production transition bound or root signature.");
        bool objectState = resolvedSelection.StateRefKind == Microsoft.CodeAnalysis.RefKind.None;
        if (objectState != (resolvedSelection.ReceiverDomain == PackedStateSelectionV1.NonNullSelectedPaths))
            throw new InvalidDataException("Object state requires the explicit NonNullSelectedPaths receiver domain.");

        Dictionary<string, string> outputs = new(StringComparer.Ordinal);
        HashSet<string> fieldNames = resolvedSelection.Fields.Select(field => field.FieldName)
            .ToHashSet(StringComparer.Ordinal);
        foreach (KeyValuePair<string, string> pair in elaboration.OutputPorts)
        {
            if (!fieldNames.Contains(pair.Key) || pair.Value is null || !outputs.TryAdd(pair.Key, pair.Value))
                throw new InvalidDataException("Packed output overrides must uniquely name inferred fields.");
        }
        foreach (PackedStateSliceV1 field in resolvedSelection.Fields)
            outputs.TryAdd(field.FieldName, field.PhysicalName + "_out");

        IReadOnlyDictionary<string, HwPackedRegisterControl> controls = elaboration.RegisterControls is { } explicitControls
            ? explicitControls.ToDictionary(pair => pair.Key, pair => pair.Value, StringComparer.Ordinal)
            : resolvedSelection.Fields.ToDictionary(field => field.FieldName,
                field => new HwPackedRegisterControl(new string('0', field.Width)), StringComparer.Ordinal);
        string? returnPort = root.ReturnType == "System.Void" ? null : elaboration.ReturnPort ?? "result";
        if (root.ReturnType != "System.Void" && !objectState)
            throw new InvalidDataException("A returning packed-state method requires object-state transition v3.");
        string schema = objectState ? CSharpHlsPackedTransitionV1.ObjectStateSchema :
            "circuitweave.packed-transition/v2";
        return new CSharpHlsPackedTransitionV1(schema, elaboration.ModuleName, elaboration.SemanticId,
            elaboration.ClockPort, elaboration.ResetPort, null, elaboration.EnablePort, resolvedSelection,
            outputs, controls, returnPort);
    }

    /// <summary>
    /// Rebinds only the companion snapshot digest after a generator observation has been attached.
    /// Root, intent, source pins and capture bytes remain unchanged and are validated by the request reader.
    /// </summary>
    public static CSharpHlsSemanticContextBindingResultV1 BindCompanionToCapture(
        ReadOnlySpan<byte> captureBytes, string expectedCaptureSha256, ReadOnlySpan<byte> contextBytes,
        CSharpHlsGeneratorAttestationTrustV1? generatorTrust = null)
    {
        try
        {
            if (captureBytes.Length is < 1 or > CSharpHlsRequestReaderV2.MaxRequestBytes ||
                !IsSha256(expectedCaptureSha256))
                return BindRefuse("CWHLS1001", "Capture size or externally pinned capture SHA-256 is invalid.");
            if (contextBytes.Length is < 1 or > MaxSemanticContextBytes)
                return BindRefuse("CWHLS1002", "Semantic context size is outside its bound.");

            // Both inputs are caller-backed spans. Pin and parse only owned snapshots to avoid
            // time-of-check/time-of-use disagreement when their backing arrays are mutable.
            byte[] captureSnapshot = captureBytes.ToArray();
            byte[] contextSnapshot = contextBytes.ToArray();
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(captureSnapshot), Convert.FromHexString(expectedCaptureSha256)))
                return BindRefuse("CWHLS1001", "Capture size or externally pinned capture SHA-256 is invalid.");

            RejectDuplicateProperties(captureSnapshot);
            RejectDuplicateProperties(contextSnapshot);
            using JsonDocument document = JsonDocument.Parse(contextSnapshot, new JsonDocumentOptions { MaxDepth = 16 });
            if (document.RootElement.ValueKind == JsonValueKind.Object &&
                document.RootElement.TryGetProperty("packedTransition", out _))
            {
                CSharpHlsPackedContextV1 packed = JsonSerializer.Deserialize<CSharpHlsPackedContextV1>(contextSnapshot,
                    CSharpHlsPackedTransitionV1.Wire) ?? throw new InvalidDataException("Missing packed context.");
                // Packed descriptors carry source pins directly. Resolve automatic layouts only
                // against the observed snapshot and retain the validated concrete companion.
                CSharpHlsSemanticRequestFactoryResultV1 checkedRequest = CreateFromCaptureSnapshot(captureSnapshot, expectedCaptureSha256,
                    packed.ToContext(), generatorTrust, capturePinAlreadyVerified: true);
                if (checkedRequest.Status != "Ready" || checkedRequest.RequestBytes is null)
                    return BindRefuse(checkedRequest.Code, checkedRequest.Message);
                using JsonDocument ready = JsonDocument.Parse(checkedRequest.RequestBytes);
                byte[] payload = ready.RootElement.GetProperty("companion").GetProperty("base64").GetBytesFromBase64();
                CSharpHlsPackedTransitionV1 resolved = JsonSerializer.Deserialize<CSharpHlsPackedTransitionV1>(payload,
                    CSharpHlsPackedTransitionV1.Wire) ?? throw new InvalidDataException("Missing resolved packed descriptor.");
                byte[] bound = JsonSerializer.SerializeToUtf8Bytes(packed with { PackedTransition = resolved },
                    CSharpHlsPackedTransitionV1.Wire);
                if (bound.Length > MaxSemanticContextBytes)
                    return BindRefuse("CWHLS1002", "Resolved packed context exceeds its byte budget.");
                return new("Ready", "CWHLS2010", "Packed descriptor bound to the observed capture.", Sha256(bound), bound);
            }
            CSharpHlsProjectCaptureResultV1? capture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(captureSnapshot, StrictJson);
            if (capture is not null) CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(capture);
            CSharpHlsSemanticRequestContextV1? context = JsonSerializer.Deserialize<CSharpHlsSemanticRequestContextV1>(contextSnapshot, StrictJson);
            if (capture is null || capture.SchemaVersion is not (CSharpHlsProjectCaptureV1.Schema or CSharpHlsProjectCaptureV1.SchemaWithHostAttestation or CSharpHlsProjectCaptureV1.SchemaWithCompilerProfile or CSharpHlsProjectCaptureV1.SchemaWithGraphRoot or CSharpHlsProjectCaptureV1.SchemaWithSdkRoslynFalseProfile or CSharpHlsProjectCaptureV1.SchemaWithProjectLanguageVersion or CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType or CSharpHlsProjectCaptureV1.SchemaWithNuGetBuildEffects or CSharpHlsProjectCaptureV1.SchemaWithProjectEdgeMetadata or CSharpHlsProjectCaptureV1.SchemaWithFrameworkReferenceProfile or CSharpHlsProjectCaptureV1.SchemaWithIncomingGlobalProperties) ||
                capture.Status != "CapturedSdkEvaluatedCompileItems" || capture.Coverage != "ProjectEvaluated" ||
                capture.Snapshot is null || capture.Snapshot.Coverage != capture.Coverage ||
                capture.Snapshot.TargetFramework != capture.TargetFramework || capture.Snapshot.ProjectSha256 != capture.ProjectSha256)
                return BindRefuse("CWHLS1002", "Capture schema, status or snapshot identity is unsupported.");
            if (context is null || context.SchemaVersion != ContextSchema || context.ProfileId != CSharpHlsRequestReaderV2.Profile ||
                context.Root is null || context.Intent is null || context.Target is null || context.Toolchain is null ||
                context.SourceIdentity is null || context.CompanionBytes is null || context.CompanionBytes.Length is < 1 or > MaxCompanionBytes ||
                !IsSha256(context.CompanionSha256) || !CryptographicOperations.FixedTimeEquals(
                    SHA256.HashData(context.CompanionBytes), Convert.FromHexString(context.CompanionSha256)))
                return BindRefuse("CWHLS1002", "Semantic context profile or companion byte pin is invalid.");
            if (context.Configuration != capture.Configuration)
                return BindRefuse("CWHLS1013", "Semantic context configuration does not match the captured project configuration.");
            if (capture.SdkVersion != context.Toolchain.SdkVersion)
                return BindRefuse("CWHLS1006", "Semantic context SDK does not match the SDK recorded in the capture.");
            if (HasUnobservedGenerators(capture.Snapshot, generatorTrust, capture.Configuration))
                return BindRefuse("CWHLS1017", "Captured analyzer inputs require a distinct, trusted signed manifest per project node, including zero outputs.");

            string requestSchema = capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithIncomingGlobalProperties
                ? CSharpHlsRequestReaderV2.SchemaWithIncomingGlobalProperties
                : capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithFrameworkReferenceProfile
                ? CSharpHlsRequestReaderV2.SchemaWithFrameworkReferenceProfile
                : capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectEdgeMetadata
                ? CSharpHlsRequestReaderV2.SchemaWithProjectEdgeMetadata
                : capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithNuGetBuildEffects
                ? CSharpHlsRequestReaderV2.SchemaWithNuGetBuildEffects
                : capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType
                ? CSharpHlsRequestReaderV2.SchemaWithProjectOutputType
                : capture.SchemaVersion == CSharpHlsProjectCaptureV1.SchemaWithProjectLanguageVersion
                ? CSharpHlsRequestReaderV2.SchemaWithProjectLanguageVersion
                : capture.SchemaVersion is CSharpHlsProjectCaptureV1.SchemaWithCompilerProfile or CSharpHlsProjectCaptureV1.SchemaWithGraphRoot or CSharpHlsProjectCaptureV1.SchemaWithSdkRoslynFalseProfile
                    ? CSharpHlsRequestReaderV2.SchemaWithCompilerProfile
                : CSharpHlsRequestReaderV2.SchemaWithCaptureIdentity;
            CSharpHlsSnapshotV1 requestSnapshot = capture.Snapshot;
            if (requestSchema is CSharpHlsRequestReaderV2.SchemaWithNuGetBuildEffects or CSharpHlsRequestReaderV2.SchemaWithProjectEdgeMetadata or CSharpHlsRequestReaderV2.SchemaWithFrameworkReferenceProfile or CSharpHlsRequestReaderV2.SchemaWithIncomingGlobalProperties)
                requestSnapshot = EnsureGeneratedSourcesArrays(requestSnapshot);
            CSharpHlsRequestV2 provisional = new(requestSchema,
                context.ProfileId, context.Configuration, requestSnapshot, context.Root, context.Intent,
                context.Target, context.Toolchain, context.SourceIdentity,
                new CSharpHlsCompanionPayloadV1(context.CompanionSha256.ToLowerInvariant(),
                    Convert.ToBase64String(context.CompanionBytes)), expectedCaptureSha256.ToLowerInvariant());
            byte[] provisionalBytes = CSharpHlsRequestReaderV2.SerializeCanonical(provisional);
            CSharpHlsRequestResultV2 inspected = CSharpHlsRequestReaderV2.ReadForCompanionBinding(
                provisionalBytes, Sha256(provisionalBytes));
            if (inspected.Status != "Ready" || inspected.SnapshotDigest is null)
                return BindRefuse(inspected.Code, inspected.Message);

            CSharpHlsCompanionSetV1 companions = CSharpHlsCompanionSchemas.Parse(context.CompanionBytes);
            byte[] reboundCompanion = CSharpHlsCompanionSchemas.SerializeCanonical(
                companions with { SnapshotSha256 = inspected.SnapshotDigest });
            CSharpHlsSemanticRequestContextV1 rebound = context with
            {
                CompanionBytes = reboundCompanion,
                CompanionSha256 = Sha256(reboundCompanion)
            };
            CSharpHlsSemanticRequestFactoryResultV1 finalCheck = CreateFromCaptureSnapshot(captureSnapshot,
                expectedCaptureSha256, rebound, generatorTrust, capturePinAlreadyVerified: true);
            if (finalCheck.Status != "Ready") return BindRefuse(finalCheck.Code, finalCheck.Message);
            byte[] canonicalContext = JsonSerializer.SerializeToUtf8Bytes(rebound, StrictJson);
            return new("Ready", "CWHLS2010", "Companion snapshot digest rebound to the exact observed capture.",
                Sha256(canonicalContext), canonicalContext);
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or ArgumentException or
            FormatException or CryptographicException)
        {
            return BindRefuse("CWHLS1002", "Capture or semantic context is malformed: " + ex.Message);
        }
    }

    public static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static bool HasUnobservedGenerators(CSharpHlsSnapshotV1 snapshot,
        CSharpHlsGeneratorAttestationTrustV1? generatorTrust, string configuration) =>
        CSharpHlsGeneratorAttestationVerifierV1.HasUnconfirmedWithPinnedRequests(snapshot, generatorTrust,
            generatorTrust?.PinnedSandboxRequests ?? new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.OrdinalIgnoreCase), configuration);

    // Request schemas v4+ distinguish an observed empty output set from an absent output record.
    // The capture remains byte-identical; only the canonical request view receives empty arrays.
    private static CSharpHlsSnapshotV1 EnsureGeneratedSourcesArrays(CSharpHlsSnapshotV1 snapshot)
    {
        static CSharpHlsProjectNodeSnapshotV1 Normalize(CSharpHlsProjectNodeSnapshotV1 node) => node with
        {
            GeneratedSources = node.GeneratedSources ?? [],
            ProjectReferences = node.ProjectReferences.Select(Normalize).ToArray()
        };

        return snapshot with
        {
            GeneratedSources = snapshot.GeneratedSources ?? [],
            ProjectReferences = snapshot.ProjectReferences?.Select(Normalize).ToArray()
        };
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static CSharpHlsSemanticRequestFactoryResultV1 Refuse(string code, string message) =>
        new("Refused", code, message);

    private static CSharpHlsSemanticContextBindingResultV1 BindRefuse(string code, string message) =>
        new("Refused", code, message);

    internal static void RejectDuplicateProperties(ReadOnlySpan<byte> bytes)
    {
        using JsonDocument document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 16 });
        void Visit(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                HashSet<string> names = new(StringComparer.Ordinal);
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name)) throw new InvalidDataException("Capture contains a duplicate JSON property.");
                    Visit(property.Value);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
                foreach (JsonElement item in element.EnumerateArray()) Visit(item);
        }
        Visit(document.RootElement);
    }
}
