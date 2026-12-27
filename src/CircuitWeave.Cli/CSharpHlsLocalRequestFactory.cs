using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Frontend.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace CircuitWeave.Cli;

/// <summary>Builds a diagnostic input snapshot from one Host attempt. This schema is never a production request.</summary>
internal static class CSharpHlsLocalRequestFactory
{
    internal static int VerifyLocalHwir(string path, string artifactSha256, string canonicalSha256, string? mlirPath = null)
    {
        const string schema = "circuitweave.local-scalar-hwir-validation/v1";
        try
        {
            if (!Path.IsPathFullyQualified(path) || !ShaValid(canonicalSha256))
                throw new InvalidDataException("Expected an absolute HWIR path and canonical digest.");
            byte[] bytes = ReadPinned(path, artifactSha256, 8 * 1024 * 1024);
            var serializer = new CanonicalHwirSerializer();
            var design = serializer.Deserialize(bytes);
            var validation = new FailClosedHardwareIrValidator().Validate(design);
            if (!validation.Accepted || validation.Validated is not { } validated ||
                validated.CanonicalDigest != canonicalSha256 || !bytes.AsSpan().SequenceEqual(serializer.Serialize(validated)))
                throw new InvalidDataException("Scalar HWIR validation or canonical digest mismatch.");
            if (mlirPath is not null)
            {
                if (!Path.IsPathFullyQualified(mlirPath))
                    throw new InvalidDataException("Expected an absolute MLIR output path.");
                var scalarValidation = new ScalarCombinationalHardwareIrValidator().Validate(design);
                if (!scalarValidation.Accepted || scalarValidation.Validated is not { } scalar)
                {
                    Console.Error.WriteLine(JsonSerializer.Serialize(new
                    {
                        schema, status = "Refused", code = "HWC0701",
                        diagnostics = scalarValidation.Diagnostics.Take(8).Select(d => d.Code),
                        publication = "NotRun"
                    }));
                    return 2;
                }
                var mlir = new ScalarCirctMlirLowerer().LowerToMlir(scalar,
                    new CircuitWeave.Backend.HardwareBackendOptions("circt-cli", "", null,
                        new Dictionary<string, string>()), CancellationToken.None);
                byte[] mlirBytes = Encoding.UTF8.GetBytes(mlir.Text);
                WriteNew(mlirPath, mlirBytes);
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    status = "CandidateMlirCreated", artifactSha256, canonicalSha256,
                    scalarAdmissionSha256 = scalar.CanonicalDigest, mlirSha256 = Sha(mlirBytes), publication = "NotRun"
                }));
                return 0;
            }
            int channelCount = design.Modules.Sum(module => module.Nodes.Count(node => node is HwChannelNode));
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schema, status = "CandidateOnly", artifactSha256, canonicalSha256,
                channelCount, channelProtocol = channelCount == 0 ? "NotApplicable" : "Unavailable",
                structuralValidation = "Passed", independentVerification = "NotRun", publication = "NotRun"
            }));
            return 0;
        }
        catch (CirctScalarCandidateException error)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            {
                schema, status = "Refused", code = error.Code, publication = "NotRun"
            }));
            return 2;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException or
            FormatException or ArgumentException or JsonException or InvalidOperationException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { schema, status = "Refused", code = "LocalHwirValidationUnavailable" }));
            return 2;
        }
    }

    internal static int VerifyPolicy(string path, string digest)
    {
        byte[] raw = ReadPinned(path, digest, 65_536);
        if (!CircuitWeave.Contracts.CSharpHlsResolvedLocalPolicy.TryReadCanonical(raw, out _))
            throw new InvalidDataException("Invalid canonical Local policy.");
        return 0;
    }
    private const int MaxManifestBytes = 256 * 1024;
    private const int MaxRequestBytes = 384 * 1024 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        MaxDepth = 12
    };

    private sealed record Manifest(string Schema, Guid InvocationId, Guid AttemptId, string ProjectPath,
        string ProjectSha256, string SdkVersion, string TargetFramework, string Configuration,
        string ResponseSha256, string ResponseBase64, string ProjectionSha256, string BinlogSha256, string IntentSha256, string ExecutionSha256, Input[] Inputs, Output[] Outputs, GeneratorEvidence? GeneratorEvidence = null);
    private enum GeneratorOutputStatus { NoAnalyzerInputs, ObservedEmpty, ObservedOutputs }
    private sealed class GeneratorOutputStatusConverter() : JsonStringEnumConverter<GeneratorOutputStatus>(
        namingPolicy: null, allowIntegerValues: false);
    private sealed record GeneratorEvidence(
        [property: JsonConverter(typeof(GeneratorOutputStatusConverter))] GeneratorOutputStatus Status, int AnalyzerCount, string ReceiptPath, string ReceiptSha256);
    private sealed record Input(string Kind, string Path, string PhysicalPath, long Bytes, string Sha256);
    private sealed record Output(string Path, string PhysicalPath, long Bytes, string Sha256);
    private sealed record FileRow(string Path, long Bytes, string Sha256, string Base64);
    private sealed record Request(string Schema, Guid InvocationId, Guid AttemptId, string ProjectPath,
        string ProjectSha256, string SdkVersion, string TargetFramework, string Configuration,
        string ResponseSha256, string IntentSha256, string ProjectionSha256, string BinlogSha256, string ExecutionSha256, string SnapshotSha256, string SymbolSha256, SymbolIdentity Symbol,
        FileRow[] Sources, FileRow[] MetadataReferences, FileRow[] Analyzers,
        FileRow[] AdditionalFiles, FileRow[] AnalyzerConfigs, FileRow[] EmbeddedFiles,
        FileRow[] GeneratedFiles,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        GeneratorEvidence? GeneratorEvidence = null)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public FileRow? SourceLink { get; init; }
    }
    private sealed record SnapshotContent(string ResponseSha256, string ProjectSha256, string SdkVersion,
        string TargetFramework, string Configuration, FileRow[] Sources, FileRow[] MetadataReferences,
        FileRow[] Analyzers, FileRow[] AdditionalFiles, FileRow[] AnalyzerConfigs, FileRow[] EmbeddedFiles,
        FileRow[] GeneratedFiles,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] FileRow? SourceLink = null);
    private sealed record SymbolIdentity(string Repository, string Commit, string Assembly, string Type,
        string Member, string[] ParameterTypes, string ReturnType, string SourcePath, string SourceSha256);
    private sealed record Pins(string SnapshotSha256, string SymbolSha256, string RequestSha256);

    internal static int Create(string manifestPath, string manifestSha256, string outputPath,
        string? contextPath = null, string? contextSha256 = null, bool includeCscUsage = false)
    {
        try
        {
            byte[] manifestBytes = ReadPinned(manifestPath, manifestSha256, MaxManifestBytes);
            Manifest manifest = ParseManifest(manifestBytes);
            VerifyProjection(manifestPath, manifest);
            var context = contextPath is null ? null : ReadContext(contextPath, contextSha256!, allowPacked: true);
            Request request = BuildSnapshot(manifest, context);
            byte[] snapshotBytes = JsonSerializer.SerializeToUtf8Bytes(SnapshotProjection(request), Json);
            string snapshotSha = Sha(snapshotBytes);
            request = request with { SnapshotSha256 = snapshotSha };
            byte[] requestBytes = JsonSerializer.SerializeToUtf8Bytes(request, Json);
            if (requestBytes.Length is < 1 or > MaxRequestBytes) throw new InvalidDataException("Local request exceeds its byte bound.");
            string requestSha = Sha(requestBytes);
            string path = Path.GetFullPath(outputPath);
            if (!Path.IsPathFullyQualified(outputPath) || !Directory.Exists(Path.GetDirectoryName(path)))
                throw new InvalidDataException("Output must be an absolute path in an existing directory.");
            WriteNew(path, requestBytes);
            WriteNew(path + ".pins.json", JsonSerializer.SerializeToUtf8Bytes(
                new Pins(snapshotSha, request.SymbolSha256, requestSha), Json));
            Verify(manifestPath, manifestSha256, path, out _, out _, context);
            if (request.GeneratorEvidence is not null)
                WriteNew(path + ".analyzers.json", EncodeAnalyzerProvenance(request, manifest, manifestPath, manifestSha256));
            if (includeCscUsage)
            {
                string executionPath = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(manifestPath))!,
                    manifest.AttemptId.ToString("N") + ".execution.json");
                var usage = ReadDiagnosticCscUsage(executionPath, manifest.ExecutionSha256);
                Console.WriteLine(JsonSerializer.Serialize(new { status = "DiagnosticSnapshotCreated", requestSha256 = requestSha,
                    snapshotSha256 = snapshotSha, symbolSha256 = request.SymbolSha256, output = path,
                    invocationId = manifest.InvocationId, attemptId = manifest.AttemptId,
                    executionSha256 = manifest.ExecutionSha256,
                    diagnosticSchema = "circuitweave.local-snapshot-diagnostics/v1", cscJobUsage = usage }));
            }
            else
                Console.WriteLine(JsonSerializer.Serialize(new { status = "DiagnosticSnapshotCreated", requestSha256 = requestSha,
                    snapshotSha256 = snapshotSha, symbolSha256 = request.SymbolSha256, output = path }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or FormatException or JsonException or CryptographicException or InvalidOperationException or KeyNotFoundException or BadImageFormatException)
        {
            Console.Error.WriteLine($"REFUSED: Local snapshot {ex.GetType().Name} {(ex is InvalidDataException or ArgumentException ? ex.Message : "unavailable")}");
            return 2;
        }
    }

    internal static int Bind(string manifestPath, string manifestSha256, string snapshotPath,
        string contextPath, string contextSha256, string outputPath, bool compile = false, bool prepareScalar = false,
        (string Path, string Sha256, string SemanticInputsSha256)? checkpoint = null,
        (string Path, string Sha256)? packedCompanion = null,
        (string Path, string Sha256)? preparedBinding = null)
    {
        bool preparePacked = packedCompanion is not null;
        bool packedReceiptCommitted = false;
        try
        {
            var context = ReadContext(contextPath, contextSha256, allowPacked: preparePacked);
            Request snapshot = Verify(manifestPath, manifestSha256, snapshotPath, out var manifest, out var snapshotRequestSha256, context);
            string? verifiedPolicySha256 = null;
            if (compile || prepareScalar || preparePacked)
            {
                if (manifest.GeneratorEvidence is null)
                    throw new InvalidDataException("Local scalar execution requires same-attempt generator evidence.");
                string captureRoot = Path.GetDirectoryName(Path.GetFullPath(manifestPath))!;
                string intentPath = Path.Combine(Path.GetDirectoryName(captureRoot)!, "intent.json");
                using var intent = JsonDocument.Parse(ReadPinned(intentPath, manifest.IntentSha256, 4 * 1024 * 1024));
                if (intent.RootElement.TryGetProperty("policyPin", out var policyPin) && policyPin.ValueKind != JsonValueKind.Null)
                {
                    byte[] policyBytes = ReadPinned(policyPin.GetProperty("path").GetString()!,
                        policyPin.GetProperty("sha256").GetString()!, 65_536);
                    if (!CircuitWeave.Contracts.CSharpHlsResolvedLocalPolicy.TryReadCanonical(policyBytes, out _))
                        throw new InvalidDataException("Local policy differs from the canonical resolved Host selection.");
                    verifiedPolicySha256 = Sha(policyBytes);
                }
                var frozenContext = intent.RootElement.GetProperty("semanticContext");
                if (intent.RootElement.GetProperty("id").GetGuid() != manifest.AttemptId ||
                    frozenContext.ValueKind != JsonValueKind.Object ||
                    frozenContext.GetProperty("sha256").GetString() != contextSha256 ||
                    !StringComparer.OrdinalIgnoreCase.Equals(frozenContext.GetProperty("path").GetString(),
                        Path.GetFullPath(contextPath)))
                    throw new InvalidDataException("Local semantic context differs from the frozen Host intent.");
            }

            if (context.SchemaVersion != CSharpHlsSemanticRequestFactoryV1.ContextSchema ||
                context.ProfileId != (preparePacked ? CSharpHlsPackedTransitionV1.Profile : CSharpHlsRequestReaderV2.Profile) ||
                context.Configuration != snapshot.Configuration || context.Toolchain.SdkVersion != snapshot.SdkVersion ||
                context.Toolchain.RoslynVersion != typeof(CSharpCompilation).Assembly.GetName().Version?.ToString() ||
                context.Root.MetadataType != snapshot.Symbol.Type || context.Root.Member != snapshot.Symbol.Member ||
                !context.Root.ParameterTypes.SequenceEqual(snapshot.Symbol.ParameterTypes) ||
                context.Root.ReturnType != snapshot.Symbol.ReturnType || context.Root.GenericArity != 0 ||
                context.SourceIdentity.Commit.Length != 40 || context.SourceIdentity.Commit.Any(c => !Uri.IsHexDigit(c)) ||
                string.IsNullOrWhiteSpace(context.SourceIdentity.Repository) ||
                !StringComparer.OrdinalIgnoreCase.Equals(Sha(context.CompanionBytes), context.CompanionSha256) ||
                !compile && !prepareScalar && !preparePacked && snapshot.GeneratedFiles.Length != 0)
                throw new InvalidDataException("Semantic context differs from the verified Local snapshot.");
            if (preparePacked && (context.Intent is null || context.Target is null || context.Toolchain is null ||
                context.Intent.ResultWidth is < 1 or > 4096 || context.Intent.Signedness is not ("signed" or "unsigned") ||
                context.Intent.Overflow != "wrap" || context.Intent.LatencyCycles != 1 || context.Intent.InitiationInterval != 1 ||
                context.Intent.SemanticId is not { Length: > 0 and <= 256 } || context.Target.Backend != "circt" ||
                context.Toolchain.LanguageVersion != "15.0"))
                throw new InvalidDataException("Packed semantic intent or target is outside the production transition bounds.");

            CSharpHlsCompanionRootV1? root = null;
            CSharpHlsCompanionSetV1? definition = null;
            if (!preparePacked)
            {
                definition = CSharpHlsCompanionSchemas.Parse(context.CompanionBytes);
                root = definition.Roots.Single();
                if (root.SourcePath != snapshot.Symbol.SourcePath || root.ModuleName != context.Intent.ModuleName ||
                    root.SemanticId != context.Intent.SemanticId || root.ResultWidth != context.Intent.ResultWidth ||
                    root.Signedness != context.Intent.Signedness || root.Overflow != context.Intent.Overflow ||
                    root.LatencyCycles != context.Intent.LatencyCycles || root.InitiationInterval != context.Intent.InitiationInterval)
                    throw new InvalidDataException("Companion differs from the pinned root or intent.");
            }
            else if (packedCompanion is null || context.CompanionBytes is null ||
                !StringComparer.OrdinalIgnoreCase.Equals(context.CompanionSha256, packedCompanion.Value.Sha256) ||
                !context.CompanionBytes.AsSpan().SequenceEqual(ReadPinned(packedCompanion.Value.Path,
                    packedCompanion.Value.Sha256, 65_536)))
                throw new InvalidDataException("Pinned packed companion differs from the Host semantic context.");

            CSharpCommandLineArguments parsed = ParseResponse(manifest);
            if (parsed.ParseOptions.LanguageVersion.ToDisplayString() != context.Toolchain.LanguageVersion ||
                parsed.CompilationOptions.OutputKind != OutputKind.DynamicallyLinkedLibrary ||
                parsed.MetadataReferences.Any(r => !r.Properties.Aliases.IsDefaultOrEmpty || r.Properties.EmbedInteropTypes))
                throw new InvalidDataException("Compiler options exceed the Local companion binding scope.");
            static (string Path, byte[] Bytes, string Sha256)[] Rows(FileRow[] files) =>
                files.Select(f => (f.Path, Convert.FromBase64String(f.Base64), f.Sha256)).ToArray();
            string? analyzerProvenanceSha256 = null;
            string? generatorInputsDigest = null;
            if (compile || prepareScalar || preparePacked)
            {
                byte[] provenance = EncodeAnalyzerProvenance(snapshot, manifest, manifestPath, manifestSha256);
                analyzerProvenanceSha256 = Sha(provenance);
                _ = ReadPinned(snapshotPath + ".analyzers.json", analyzerProvenanceSha256, 8 * 1024 * 1024);
                if (snapshot.GeneratedFiles.Length > 0)
                    generatorInputsDigest = AdmitGeneratedSources(snapshot, manifest, provenance);
                else
                {
                    // An empty output does not make analyzer inputs interchangeable.
                    static object Pins(FileRow[] files) =>
                        files.Select(file => new { file.Path, file.Bytes, file.Sha256 }).ToArray();
                    generatorInputsDigest = Sha(JsonSerializer.SerializeToUtf8Bytes(new
                    {
                        schema = "circuitweave.local-empty-generator-inputs/v1",
                        analyzers = Pins(snapshot.Analyzers),
                        additionalFiles = Pins(snapshot.AdditionalFiles),
                        analyzerConfigs = Pins(snapshot.AnalyzerConfigs),
                        embeddedFiles = Pins(snapshot.EmbeddedFiles)
                    }, Json));
                }
            }
            var inputs = new PinnedRoslynCandidateInputs(snapshot.Symbol.SourcePath, snapshot.Symbol.Assembly,
                Rows(snapshot.Sources), Rows(snapshot.MetadataReferences), parsed.ParseOptions.PreprocessorSymbolNames.Order(StringComparer.Ordinal),
                snapshot.Configuration, snapshot.TargetFramework, snapshot.ProjectSha256, "ProjectEvaluated", "SdkDefaults",
                generatorInputsDigest: generatorInputsDigest,
                nullableMode: parsed.CompilationOptions.NullableContextOptions.ToString().ToLowerInvariant(),
                languageVersion: context.Toolchain.LanguageVersion, outputType: "Library");
            var toolchain = new HwToolchainIdentity(snapshot.SdkVersion, context.Toolchain.LanguageVersion,
                context.ProfileId, context.Toolchain.BackendId, context.Toolchain.RoslynVersion);
            string inputsDigest = inputs.ComputeInputsDigest(toolchain);
            if (preparePacked)
            {
                byte[] packedBytes = ReadPinned(packedCompanion!.Value.Path, packedCompanion.Value.Sha256, 65_536);
                var packedRequest = new CSharpHlsRequestV2(CSharpHlsRequestReaderV2.Schema,
                    CSharpHlsPackedTransitionV1.Profile, context.Configuration, null!, context.Root,
                    context.Intent, context.Target, context.Toolchain, context.SourceIdentity,
                    new(context.CompanionSha256, Convert.ToBase64String(packedBytes)), manifestSha256);
                CSharpHlsPackedTransitionV1 transition = CSharpHlsPackedTransitionV1.DecodeLocal(packedBytes, packedRequest, inputs, Json);
                byte[] boundBytes = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "circuitweave.local-packed-transition-binding/v1", status = "Bound",
                    invocationId = snapshot.InvocationId, attemptId = snapshot.AttemptId,
                    manifestSha256, snapshotRequestSha256, localSnapshotSha256 = snapshot.SnapshotSha256,
                    contextSha256, companionSha256 = Sha(packedBytes), verifiedPolicySha256,
                    semanticSnapshotSha256 = inputsDigest,
                    profileId = context.ProfileId, selectedMethodDocumentationId = transition.Selection.MethodDocumentationId,
                    transition
                }, Json);
                if (boundBytes.Length > 256 * 1024)
                    throw new InvalidDataException("Packed local binding bundle exceeds its byte bound.");
                string bindingPath = Path.GetFullPath(outputPath) + ".request.json";
                if (preparedBinding is not null)
                    return CompilePreparedPackedTransition(preparedBinding.Value.Path, preparedBinding.Value.Sha256,
                        snapshot, manifestSha256, snapshotRequestSha256, contextSha256, Sha(packedBytes),
                        verifiedPolicySha256, inputsDigest, transition.Selection.MethodDocumentationId,
                        boundBytes, inputs, context, transition, outputPath);
                PublishNoOverwrite(bindingPath, boundBytes);
                byte[] receiptBytes = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "circuitweave.local-packed-transition-prepared/v1", status = "Prepared",
                    invocationId = snapshot.InvocationId, attemptId = snapshot.AttemptId,
                    captureSha256 = manifestSha256, contextSha256, companionSha256 = Sha(packedBytes),
                    verifiedPolicySha256,
                    requestSha256 = Sha(boundBytes), semanticSnapshotSha256 = inputsDigest,
                    profileId = context.ProfileId, selectedMethodDocumentationId = transition.Selection.MethodDocumentationId,
                    requestFile = Path.GetFileName(bindingPath), requestBytes = boundBytes.LongLength,
                    compilation = "NotRun", publication = "NotRun"
                }, Json);
                if (receiptBytes.Length > 65_536) throw new InvalidDataException("Packed preparation receipt exceeds its bound.");
                PublishNoOverwrite(Path.GetFullPath(outputPath), receiptBytes);
                packedReceiptCommitted = true;
                try
                {
                    Console.WriteLine(JsonSerializer.Serialize(new { schema = "circuitweave.local-packed-transition-prepared/v1",
                        status = "Prepared", requestSha256 = Sha(boundBytes), compilation = "NotRun", publication = "NotRun" }, Json));
                }
                catch (IOException) { /* Final receipt is the durable result. */ }
                catch (ObjectDisposedException) { /* Final receipt is the durable result. */ }
                return 0;
            }

            byte[] companion = CSharpHlsCompanionSchemas.SerializeCanonical(definition! with { SnapshotSha256 = inputsDigest });
            var resolved = CSharpHlsCompanionResolverV1.Resolve(companion, inputsDigest, context.SourceIdentity.Repository,
                context.SourceIdentity.Commit, inputs, toolchain);
            var binding = resolved.Bindings.SingleOrDefault(x => x.BindingId == root!.RootId)
                ?? throw new InvalidDataException("Production companion resolver refused the Local root: " + resolved.Code);
            var actualSymbol = Build(manifest, context.SourceIdentity, context.Root);
            if (binding.Source.SourceDigest != snapshot.Symbol.SourceSha256 ||
                binding.Source.SymbolDigest != actualSymbol.SymbolSha256)
                throw new InvalidDataException("Production companion resolved different source bytes.");
            if (prepareScalar)
            {
                WriteNew(outputPath, JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = "circuitweave.local-scalar-input-pins/v1", status = "InputsResolved",
                    snapshot.InvocationId, snapshot.AttemptId, localSnapshotSha256 = snapshot.SnapshotSha256,
                    semanticSnapshotSha256 = inputsDigest, binding.Source.SymbolDigest, semanticProfile = context.ProfileId,
                    snapshotRequestSha256, manifestSha256, contextSha256, verifiedPolicySha256,
                    companionSha256 = Sha(companion), compilation = "NotRun", publication = "NotRun"
                }, Json));
                return 0;
            }

            if (compile)
            {
                string selector = root.MetadataType + "." + root.Member + "(" +
                    string.Join(",", root.ParameterTypes) + "):" + root.ReturnType;
                using var lifetime = new CancellationTokenSource();
                ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; lifetime.Cancel(); };
                Console.CancelKeyPress += cancel;
                try
                {
                    using var work = new BoundedManagedWorkScheduler(1);
                    if (checkpoint is { } selected && (verifiedPolicySha256 is null ||
                        selected.SemanticInputsSha256 != inputsDigest))
                        throw new InvalidDataException("Scalar checkpoint is incompatible with the resolved Local inputs.");
                    var frontend = checkpoint is { } retained
                        ? new BoundedRoslynHardwareFrontend(inputs, ReadPinned(retained.Path, retained.Sha256, 16 * 1024 * 1024),
                            retained.Sha256, retained.SemanticInputsSha256)
                        : new BoundedRoslynHardwareFrontend(inputs);
                    var domain = new HardwareCompiler(manifestSha256, inputsDigest,
                        frontend, work, new ClockedRegisterSystemVerilogEmitter().Emit);
                    var sourceRequest = inputs.CreateRequest(toolchain, selector) with
                    {
                        RetainBehavioralBoundary = verifiedPolicySha256 is not null
                    };
                    var result = domain.CompileAsync(sourceRequest, binding, lifetime.Token)
                        .GetAwaiter().GetResult();

                    if (result.Outcome != CompilerOutcome.CandidateOnly)
                    {
                        Console.Error.WriteLine(JsonSerializer.Serialize(new
                        {
                            status = result.Outcome.ToString(),
                            diagnostics = result.Diagnostics.Take(8).Select(d => d.Code),
                            publication = "NotRun"
                        }, Json));
                        return 2;
                    }
                    var (hwirBytes, hwirSha) = result.CopyRootArtifact(manifestSha256, inputsDigest);
                    if (result.Profile.Validation is not { Accepted: true, Validated: { } validated })
                        throw new InvalidDataException("Local candidate has no accepted HWIR validation.");
                    string validatorDigest = validated.CanonicalDigest;
                    string hwirArtifactSha256 = Sha(hwirBytes);
                    var admission = result.Profile.Frontend.Admission;
                    if (admission.Verdict != HwAdmissionVerdict.Admitted || admission.Symbol is not { } admittedSymbol ||
                        admittedSymbol.SourceDigest != binding.Source.SourceDigest || admittedSymbol.SymbolDigest != binding.Source.SymbolDigest ||
                        admission.LanguageProfile != context.ProfileId)
                        throw new InvalidDataException("Local semantic admission differs from the resolved source binding.");
                    // The index describes inclusion in this staged set. Workspace publication remains gated.
                    var indexEntry = new CSharpHlsDesignIndexEntryV1(root.RootId, "CandidateHwirPublished",
                        "CWHLS0000", "Scalar HWIR candidate validated.", binding.Source.SymbolDigest,
                        root.SourcePath, root.SourceSha256, root.DeclarationStart, root.DeclarationLength,
                        root.ModuleName, "csharp-hls-design-local-root", hwirArtifactSha256, hwirArtifactSha256,
                        validatorDigest,
                        Diagnostics: CSharpHlsCompileService.BoundDiagnostics(validated.Diagnostics, out bool truncated),
                        DiagnosticsTruncated: truncated, SourceHwirMappings: []);
                    byte[] designIndex = CSharpHlsDesignIndexCodecV1.Serialize(new(
                        CSharpHlsDesignIndexCodecV1.Schema, inputsDigest, Sha(companion), root.RootId, [indexEntry]));
                    string designIndexSha256 = Sha(designIndex);
                    // Exercise the same manifest preparation as publication with the actual retained design.
                    // This diagnostic proposal contains only the design artifacts of the current attempt.
                    string? designProposalSha256 = null;
                    string? designProposalSnapshotSha256 = null;
                    if (verifiedPolicySha256 is not null)
                    {
                        byte[] locationMap = CSharpHlsRtlLocationMapCodecV1.Serialize(
                            CSharpHlsCompileService.BuildRtlLocationMap(inputsDigest, Sha(companion), [indexEntry]));
                        var proposalRequest = new StudioCompilerPublicationRequest(
                            "csharp-hls-local-" + Sha(Encoding.UTF8.GetBytes(context.Intent.SemanticId))[..40],
                            "C# HLS Local scalar candidate",
                            "csharp-hls-" + snapshot.AttemptId.ToString("N"), validated,
                            new HwTargetDescription(context.Target.Name, context.Target.Family, context.Target.Backend),
                            [new(CompilationStage.SymbolResolution, CompilationStageStatus.Completed, "Pinned Local symbol resolved."),
                             new(CompilationStage.SourceAdmission, CompilationStageStatus.Completed, "Pinned Local inputs admitted."),
                             new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Scalar HWIR validated.")],
                            Supplements:
                            [new("csharp-hls-design-local-root", StudioArtifactKind.HardwareIr,
                                 "csharp-hls-design-local-root.hwir.json", hwirBytes, hwirArtifactSha256),
                             new("csharp-hls-design-index", StudioArtifactKind.CandidateRunProvenance,
                                 "csharp-hls-design-index.json", designIndex, designIndexSha256),
                             new(CSharpHlsRtlLocationMapCodecV1.ArtifactId, StudioArtifactKind.CandidateRunProvenance,
                                 CSharpHlsRtlLocationMapCodecV1.FileName, locationMap, Sha(locationMap))],
                            SourceDigest: inputsDigest);
                        StudioSnapshotPublisher.PublicationProposal? proposal = null;
                        try
                        {
                            var publisher = new StudioSnapshotPublisher();
                            var prepared = publisher.PreparePublication(proposalRequest, lifetime.Token);
                            string stagingWorkspace = Path.GetFullPath(outputPath) + ".design-workspace";
                            Directory.CreateDirectory(stagingWorkspace);
                            publisher.StageSnapshotAsync(prepared, stagingWorkspace, lifetime.Token).GetAwaiter().GetResult();
                            proposal = prepared;
                        }
                        catch (StudioVisualizationException refusal)
                        {
                            string message = refusal.Message;
                            Console.Error.WriteLine(JsonSerializer.Serialize(new
                            {
                                status = "LocalDesignProposalUnavailable",
                                reason = message[..Math.Min(message.Length, 512)]
                            }, Json));
                        }
                        if (proposal is not null)
                        {
                            WriteNew(outputPath + ".design-proposal.json", proposal.Manifest.ToArray());
                            designProposalSha256 = proposal.ManifestSha256;
                            designProposalSnapshotSha256 = proposal.SnapshotSha256;
                        }
                    }
                    WriteNew(outputPath + ".hwir.json", hwirBytes);
                    WriteNew(outputPath + ".design-index.json", designIndex);
                    WriteNew(outputPath + ".companion.json", companion);
                    string? behavioralBoundarySha256 = null;
                    if (!result.Profile.Frontend.BehavioralBoundaryBytes.IsDefaultOrEmpty)
                    {
                        byte[] boundaryBytes = result.Profile.Frontend.BehavioralBoundaryBytes.ToArray();
                        behavioralBoundarySha256 = Sha(boundaryBytes);
                        WriteNew(outputPath + ".scalar-bir.json", boundaryBytes);
                    }
                    if (checkpoint is { } resumed && behavioralBoundarySha256 != resumed.Sha256)
                        throw new InvalidDataException("Scalar compilation did not retain the selected checkpoint.");
                    WriteNew(outputPath, JsonSerializer.SerializeToUtf8Bytes(new
                    {
                        schema = "circuitweave.local-scalar-stage/v2", status = "CandidateOnly",
                        compilationInvocationId = result.Invocation,
                        checkpointUse = checkpoint is null ? "FreshWithoutCheckpoint" : "ResumedScalarBir",
                        compilationStages = result.Stages.Select(stage => new
                        {
                            stage = stage.Stage.ToString(),
                            status = stage.Status.ToString()
                        }).ToArray(),
                        snapshot.InvocationId, snapshot.AttemptId, localSnapshotSha256 = snapshot.SnapshotSha256,
                        semanticSnapshotSha256 = inputsDigest, snapshotRequestSha256, manifestSha256, contextSha256, verifiedPolicySha256,
                        companionSha256 = Sha(companion), binding.Source.SymbolDigest, hwirSha256 = hwirSha, hwirArtifactSha256,
                        retainedCompanion = true, validatorDigest, designIndexSha256, designProposalSha256,
                        designProposalSnapshotSha256, semanticProfile = context.ProfileId,
                        hwirAssessment = new { schema = "circuitweave.local-hwir-assessment/v1",
                            hwirArtifactSha256, validatorDigest, typesAndWidths = "Passed",
                            interfaces = MatchesScalarInterface(validated.Design, root) ? "Passed" : "NotRun" },
                        staticSchedule = result.Profile.Frontend.MaterializedPureScalarBir
                            ? DescribeStaticSchedule(validated.Design, hwirArtifactSha256, validatorDigest, lifetime.Token) : null,
                        semanticAdmission = new { schema = "circuitweave.local-semantic-admission/v1",
                            verdict = admission.Verdict.ToString(), sourceSha256 = admittedSymbol.SourceDigest,
                            symbolDigest = admittedSymbol.SymbolDigest, semanticProfile = admission.LanguageProfile,
                            effectOrder = result.Profile.Frontend.MaterializedPureScalarBir ? "ProvenPure" : "NotRun" },
                        behavioralBoundarySha256,
                        behavioralReplayHwirSha256 = behavioralBoundarySha256 is null ? null : hwirArtifactSha256,
                        generatorEvidence = snapshot.GeneratorEvidence, analyzerProvenanceSha256,
                        evidence = "Incomplete", publication = "NotRun"
                    }, Json));
                    Console.WriteLine("LocalScalarCandidate " + hwirSha);
                    return 0;
                }
                finally { Console.CancelKeyPress -= cancel; }
            }
            WriteNew(outputPath, JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.local-companion-binding/v1", status = "CompanionResolved",
                snapshot.InvocationId, snapshot.AttemptId, localSnapshotSha256 = snapshot.SnapshotSha256,
                semanticSnapshotSha256 = inputsDigest, contextSha256, manifestSha256,
                companionSha256 = Sha(companion), companionBase64 = Convert.ToBase64String(companion), binding
            }, Json));
            Console.WriteLine("CompanionResolved " + binding.Source.SymbolDigest);
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or FormatException or JsonException or InvalidOperationException or KeyNotFoundException or
            OperationCanceledException)
        {
            if (packedReceiptCommitted) return 0;
            Console.Error.WriteLine($"REFUSED: Local companion {ex.GetType().Name} {(ex is InvalidDataException ? ex.Message : "unavailable")}");
            return 2;
        }
    }

    private static int CompilePreparedPackedTransition(string preparedReceiptPath, string preparedReceiptSha256,
        Request snapshot, string manifestSha256, string snapshotRequestSha256, string contextSha256,
        string companionSha256, string? verifiedPolicySha256, string semanticSnapshotSha256,
        string selectedMethodDocumentationId, byte[] currentBindingBytes,
        PinnedRoslynCandidateInputs inputs, CSharpHlsSemanticRequestContextV1 context,
        CSharpHlsPackedTransitionV1 transition, string outputPath)
    {
        const string stageSchema = "circuitweave.local-packed-transition-stage/v1";
        string preparedReceiptFull = Path.GetFullPath(preparedReceiptPath);
        if (!Path.IsPathFullyQualified(preparedReceiptPath))
            throw new InvalidDataException("Prepared receipt path must be absolute.");
        byte[] receiptBytes = ReadPinned(preparedReceiptFull, preparedReceiptSha256, 65_536);
        using JsonDocument receiptDocument = JsonDocument.Parse(receiptBytes, new JsonDocumentOptions
        { MaxDepth = 16, AllowDuplicateProperties = false });
        JsonElement receipt = receiptDocument.RootElement;
        string expectedBindingSha256 = Sha(currentBindingBytes);
        string bindingPath = preparedReceiptFull + ".request.json";
        byte[] bindingBytes = ReadPinned(bindingPath, expectedBindingSha256, 256 * 1024);
        bool matches = receipt.ValueKind == JsonValueKind.Object &&
            receipt.GetProperty("schema").GetString() == "circuitweave.local-packed-transition-prepared/v1" &&
            receipt.GetProperty("status").GetString() == "Prepared" &&
            receipt.GetProperty("invocationId").GetGuid() == snapshot.InvocationId &&
            receipt.GetProperty("attemptId").GetGuid() == snapshot.AttemptId &&
            receipt.GetProperty("captureSha256").GetString() == manifestSha256 &&
            receipt.GetProperty("contextSha256").GetString() == contextSha256 &&
            receipt.GetProperty("companionSha256").GetString() == companionSha256 &&
            receipt.GetProperty("requestSha256").GetString() == expectedBindingSha256 &&
            receipt.GetProperty("semanticSnapshotSha256").GetString() == semanticSnapshotSha256 &&
            receipt.GetProperty("verifiedPolicySha256").GetString() == verifiedPolicySha256 &&
            receipt.GetProperty("profileId").GetString() == CSharpHlsPackedTransitionV1.Profile &&
            receipt.GetProperty("selectedMethodDocumentationId").GetString() == selectedMethodDocumentationId &&
            receipt.GetProperty("requestFile").GetString() == Path.GetFileName(bindingPath) &&
            receipt.GetProperty("requestBytes").GetInt64() == bindingBytes.LongLength &&
            receipt.GetProperty("compilation").GetString() == "NotRun" &&
            receipt.GetProperty("publication").GetString() == "NotRun" &&
            bindingBytes.AsSpan().SequenceEqual(currentBindingBytes);
        if (!matches)
            throw new InvalidDataException("Prepared packed receipt or binding sidecar differs from revalidated Host pins.");

        HwToolchainIdentity toolchain = new(context.Toolchain.SdkVersion, context.Toolchain.LanguageVersion,
            context.ProfileId, context.Toolchain.BackendId, context.Toolchain.RoslynVersion);
        BoundedRoslynHardwareFrontend frontend = new BoundedRoslynHardwareFrontend(inputs);
        HwSequentialClockIntent clock = new HwSequentialClockIntent(transition.ModuleName, transition.ClockPort,
            HwClockEdge.Rising,
            new(transition.ResetPort, HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, transition.ResetBits ?? string.Empty),
            transition.EnablePort, null);
        using CancellationTokenSource lifetime = new CancellationTokenSource();
        ConsoleCancelEventHandler cancel = (_, e) => { e.Cancel = true; lifetime.Cancel(); };
        Console.CancelKeyPress += cancel;
        CompilationResult<ClockedCompilationOutcome> compiled;
        try
        {
            HwValidationResult validation = frontend.ExtractPackedClockedTransition(transition.Selection,
                transition.OutputPorts, transition.SemanticId, clock, toolchain,
                context.SourceIdentity.Repository, context.SourceIdentity.Commit, out _, lifetime.Token,
                registerControls: transition.RegisterControls, returnPort: transition.ReturnPort,
                expectedReturnType: context.Root.ReturnType);
            using BoundedManagedWorkScheduler work = new BoundedManagedWorkScheduler(1);
            HardwareCompiler compiler = new HardwareCompiler(manifestSha256, semanticSnapshotSha256, frontend, work,
                new ClockedRegisterSystemVerilogEmitter().Emit);
            compiled = compiler.CompileAsync(new ClockedCompilationRequest(validation, EmitCandidateRtl: true), lifetime.Token)
                .GetAwaiter().GetResult();
        }
        finally { Console.CancelKeyPress -= cancel; }
        if (compiled.Outcome != CompilerOutcome.CandidateOnly || compiled.Profile.Candidate is not { } candidate)
        {
            byte[] refused = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = stageSchema, status = "Refused", invocationId = snapshot.InvocationId,
                attemptId = snapshot.AttemptId, manifestSha256, snapshotRequestSha256,
                localSnapshotSha256 = snapshot.SnapshotSha256, contextSha256, companionSha256,
                preparedReceiptSha256, preparedBindingSha256 = expectedBindingSha256,
                verifiedPolicySha256, semanticSnapshotSha256, profileId = context.ProfileId,
                selectedMethodDocumentationId, compilerInvocationId = compiled.Invocation,
                outcome = compiled.Outcome.ToString(), diagnosticCodes = compiled.Diagnostics.Select(item => item.Code).Distinct().Take(8).ToArray(),
                compilation = "Refused", admission = "NotRun", publication = "NotRun"
            }, Json);
            if (refused.Length > 65_536) throw new InvalidDataException("Packed stage refusal exceeds its bound.");
            PublishNoOverwrite(Path.GetFullPath(outputPath), refused);
            Console.WriteLine(JsonSerializer.Serialize(new { schema = stageSchema, status = "Refused",
                compilation = "Refused", admission = "NotRun", publication = "NotRun" }, Json));
            return 2;
        }

        byte[] hwir = candidate.CopyHwir();
        byte[] rtl = candidate.CopyRtl() ?? throw new InvalidDataException("CandidateOnly packed compile produced no RTL bytes.");
        string hwirSha256 = Sha(hwir);
        string rtlSha256 = Sha(rtl);
        if (hwir.Length is < 1 or > 8 * 1024 * 1024 || rtl.Length is < 1 or > 16 * 1024 * 1024 ||
            hwirSha256 != candidate.HwirSha256 || rtlSha256 != candidate.RtlSha256 ||
            compiled.HwirSha256 != hwirSha256 || compiled.ManifestSha256 is not null)
            throw new InvalidDataException("Packed candidate bytes or CompilePipeline pins differ.");
        string fullResult = Path.GetFullPath(outputPath);
        string hwirPath = fullResult + ".hwir.json";
        string rtlPath = fullResult + ".sv";
        PublishNoOverwrite(hwirPath, hwir);
        PublishNoOverwrite(rtlPath, rtl);
        byte[] stage = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = stageSchema, status = "CandidateOnly", invocationId = snapshot.InvocationId,
            attemptId = snapshot.AttemptId, manifestSha256, snapshotRequestSha256,
            localSnapshotSha256 = snapshot.SnapshotSha256, contextSha256, companionSha256,
            preparedReceiptSha256, preparedBindingSha256 = expectedBindingSha256,
            verifiedPolicySha256, semanticSnapshotSha256, profileId = context.ProfileId,
            selectedMethodDocumentationId, compilerInvocationId = compiled.Invocation,
            outcome = compiled.Outcome.ToString(), hwirSha256, rtlSha256,
            artifacts = new
            {
                hwir = new { path = Path.GetFileName(hwirPath), bytes = hwir.LongLength, sha256 = hwirSha256 },
                rtl = new { path = Path.GetFileName(rtlPath), bytes = rtl.LongLength, sha256 = rtlSha256 }
            },
            compilation = "CandidateOnly", admission = "NotRun", publication = "NotRun"
        }, Json);
        if (stage.Length > 65_536) throw new InvalidDataException("Packed stage receipt exceeds its bound.");
        PublishNoOverwrite(fullResult, stage);
        try
        {
            Console.WriteLine(JsonSerializer.Serialize(new { schema = stageSchema, status = "CandidateOnly",
                compilation = "CandidateOnly", admission = "NotRun", publication = "NotRun" }, Json));
        }
        catch (IOException) { /* Final stage receipt is the durable result. */ }
        catch (ObjectDisposedException) { /* Final stage receipt is the durable result. */ }
        return 0;
    }

    private static object? DescribeStaticSchedule(HwDesign design, string artifactSha256,
        string validatorDigest, CancellationToken token)
    {
        if (design.Modules is not [var module] || module.Id != design.TopModule || module.Instances.Count != 0 ||
            module.Contract is not { Kind: HwModuleKind.Combinational, Timing: { LatencyCycles: 0, InitiationInterval: 1 } } ||
            module.Nodes.Count is < 1 or > 128 || module.Nodes.Any(node => node.Id.Length is < 1 or > 120 ||
                node is not (HwConstantNode or HwOperationNode or HwMuxNode or HwOutputDriveNode)))
            return null;

        var available = module.Ports.Where(port => port.Direction == HwPortDirection.Input)
            .Select(port => port.Name).ToHashSet(StringComparer.Ordinal);
        var remaining = module.Nodes.OrderBy(node => node.Id, StringComparer.Ordinal).ToList();
        var dependencyOrder = new List<string>(remaining.Count);
        var dedicatedOperators = new List<string>();
        while (remaining.Count != 0)
        {
            token.ThrowIfCancellationRequested();
            int index = remaining.FindIndex(node => node switch
            {
                HwConstantNode => true,
                HwOperationNode op => op.Operands.All(available.Contains),
                HwMuxNode mux => available.Contains(mux.Condition) && available.Contains(mux.WhenTrue) && available.Contains(mux.WhenFalse),
                HwOutputDriveNode drive => available.Contains(drive.Value),
                _ => false
            });
            if (index < 0)
                return null;
            HwNode node = remaining[index];
            remaining.RemoveAt(index);
            dependencyOrder.Add(node.Id);
            if (node is not HwOutputDriveNode)
                available.Add(node.Id);
            if (node is HwOperationNode or HwMuxNode)
                dedicatedOperators.Add(node.Id);
        }

        return new { schema = "circuitweave.local-static-schedule/v1", model = "SingleCombinationalStep",
            hwirArtifactSha256 = artifactSha256, validatorDigest, dependencyOrder, dedicatedOperators };
    }

    private static bool MatchesScalarInterface(HwDesign design, CSharpHlsCompanionRootV1 root)
    {
        var top = design.Modules.Single(module => module.Id == design.TopModule);
        var contract = top.Contract;
        if (top.Name != root.ModuleName || contract is null || contract.SemanticId != root.SemanticId ||
            contract.Kind != HwModuleKind.Combinational || contract.Timing.LatencyCycles != root.LatencyCycles ||
            contract.Timing.InitiationInterval != root.InitiationInterval || contract.Timing.ClockDomain is not null ||
            contract.Reset is not null || contract.Memory is not null ||
            !top.Ports.SequenceEqual(contract.Ports) || top.Ports.Any(port =>
                port.Kind != HwSignalKind.Data || port.ClockDomain is not null || port.Direction == HwPortDirection.InOut))
            return false;

        var inputs = top.Ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
        var outputs = top.Ports.Where(port => port.Direction == HwPortDirection.Output).ToArray();
        return inputs.Select(port => port.Type).SequenceEqual(root.ParameterTypes.Select(ScalarType)) &&
            outputs is [var output] && output.Type == ScalarType(root.ReturnType) &&
            output.Type.Width == root.ResultWidth &&
            string.Equals(output.Type.Signedness.ToString(), root.Signedness, StringComparison.OrdinalIgnoreCase);

        static HwBitVectorType? ScalarType(string type) => type switch
        {
            "System.Boolean" => new(1),
            "System.Byte" => new(8), "System.SByte" => new(8, HwSignedness.Signed),
            "System.Char" or "System.UInt16" => new(16), "System.Int16" => new(16, HwSignedness.Signed),
            "System.UInt32" => new(32), "System.Int32" => new(32, HwSignedness.Signed),
            "System.UInt64" => new(64), "System.Int64" => new(64, HwSignedness.Signed),
            _ => null
        };
    }

    private static CSharpHlsSemanticRequestContextV1 ReadContext(string path, string sha256, bool allowPacked = false)
    {
        var context = JsonSerializer.Deserialize<CSharpHlsSemanticRequestContextV1>(
            ReadPinned(path, sha256, CSharpHlsSemanticRequestFactoryV1.MaxSemanticContextBytes), Json);
        if (context is null ||
            context.SchemaVersion != CSharpHlsSemanticRequestFactoryV1.ContextSchema ||
            context.ProfileId != CSharpHlsRequestReaderV2.Profile &&
                !(allowPacked && context.ProfileId == CSharpHlsPackedTransitionV1.Profile) ||
            context.Root is not { GenericArity: 0 } root ||
            string.IsNullOrWhiteSpace(root.MetadataType) || string.IsNullOrWhiteSpace(root.Member) ||
            string.IsNullOrWhiteSpace(root.ReturnType) || root.ParameterTypes is null ||
            root.ParameterTypes.Any(string.IsNullOrWhiteSpace))
            throw new InvalidDataException(allowPacked ? "Invalid pinned Local packed root selector." : "Invalid pinned Local scalar root selector.");
        return context;
    }

    private static Request BuildSnapshot(Manifest manifest, CSharpHlsSemanticRequestContextV1? context)
    {
        bool packed = context?.ProfileId == CSharpHlsPackedTransitionV1.Profile;
        if (manifest.Schema == "hardwarebridge/local-snapshot-input/v3" && !packed)
            throw new InvalidDataException("Local snapshot input v3 is restricted to packed preparation.");
        Request request = Build(manifest, selector: context?.Root, allowSourceLink: packed);
        // The packed v2 consumer pins the exact nested JSON token. Keep the
        // Roslyn fingerprint for scalar binding and legacy observations.
        if (context?.ProfileId != CSharpHlsPackedTransitionV1.Profile ||
            request.Schema is not ("circuitweave.local-snapshot-request/v2" or "circuitweave.local-snapshot-request/v3"))
            return request;
        return request with { SymbolSha256 = Sha(JsonSerializer.SerializeToUtf8Bytes(request.Symbol, Json)) };
    }

    private static Request Verify(string manifestPath, string manifestSha256, string outputPath,
        out Manifest manifest, out string requestSha256, CSharpHlsSemanticRequestContextV1? context)
    {
        byte[] manifestBytes = ReadPinned(manifestPath, manifestSha256, MaxManifestBytes);
        manifest = ParseManifest(manifestBytes);
        VerifyProjection(manifestPath, manifest);
        string path = Path.GetFullPath(outputPath);
        byte[] requestBytes = ReadBounded(path, MaxRequestBytes);
        byte[] pinBytes = ReadBounded(path + ".pins.json", 4096);
        Pins pins = JsonSerializer.Deserialize<Pins>(pinBytes, Json) ?? throw new InvalidDataException("Missing Local request pins.");
        requestSha256 = Sha(requestBytes);
        if (pins.RequestSha256 != requestSha256) throw new InvalidDataException("Request pin mismatch.");
        Request actual = JsonSerializer.Deserialize<Request>(requestBytes, Json) ?? throw new InvalidDataException("Invalid Local request.");
        Request expected = BuildSnapshot(manifest, context);
        byte[] snapshotBytes = JsonSerializer.SerializeToUtf8Bytes(SnapshotProjection(expected), Json);
        string snapshotSha = Sha(snapshotBytes);
        expected = expected with { SnapshotSha256 = snapshotSha };
        byte[] expectedBytes = JsonSerializer.SerializeToUtf8Bytes(expected, Json);
        if (!CryptographicOperations.FixedTimeEquals(requestBytes, expectedBytes) ||
            pins.SnapshotSha256 != snapshotSha || pins.SymbolSha256 != expected.SymbolSha256)
            throw new InvalidDataException("Local request does not reproduce the pinned Host attempt and semantic binding.");
        return expected;
    }

    private static Manifest ParseManifest(byte[] bytes)
    {
        Manifest value = JsonSerializer.Deserialize<Manifest>(bytes, Json) ?? throw new InvalidDataException("Empty Local manifest.");
        if (value.Schema is not ("hardwarebridge/local-snapshot-input/v1" or "hardwarebridge/local-snapshot-input/v2" or "hardwarebridge/local-snapshot-input/v3") ||
            (value.Schema.EndsWith("/v1", StringComparison.Ordinal) == (value.GeneratorEvidence is not null)) || !ShaValid(value.ProjectionSha256) ||
            !ShaValid(value.BinlogSha256) || !ShaValid(value.IntentSha256) || value.InvocationId == Guid.Empty ||
            value.AttemptId == Guid.Empty || !ShaValid(value.ProjectSha256) || !ShaValid(value.ResponseSha256) ||
            value.TargetFramework is not ("net10.0" or "net11.0") || value.Configuration is not ("Debug" or "Release") ||
            value.Inputs is not { Length: > 0 and <= 512 } ||
            value.Outputs is not { Length: <= 4096 } || value.Outputs.Any(x => x is null) ||
            value.Inputs.Any(x => x is null))
            throw new InvalidDataException("Unsupported Local manifest scope or bounds.");
        return value;
    }

    private static object? ReadDiagnosticCscUsage(string path, string sha)
    {
        try
        {
            return ParseDiagnosticCscUsage(path, sha);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    private static object? ParseDiagnosticCscUsage(string path, string sha)
    {
        using var document = JsonDocument.Parse(ReadPinned(path, sha, 4 * 1024 * 1024),
            new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        if (document.RootElement.ValueKind != JsonValueKind.Object ||
            !document.RootElement.TryGetProperty("cscJobUsage", out var usage) ||
            usage.ValueKind != JsonValueKind.Object ||
            !usage.TryGetProperty("schema", out var schema) || schema.ValueKind != JsonValueKind.String ||
            schema.GetString() != "hardwarebridge/csc-job-usage/v1" ||
            !usage.TryGetProperty("scope", out var scope) || scope.ValueKind != JsonValueKind.String ||
            scope.GetString() != "cscJobObjectTree")
            return null;

        string[] counters = ["userCpu100ns", "kernelCpu100ns", "peakJobMemoryBytes",
            "readOperations", "writeOperations", "otherOperations", "readBytes", "writeBytes",
            "otherBytes", "totalProcesses", "terminatedProcesses"];
        var values = new Dictionary<string, ulong>(StringComparer.Ordinal);
        foreach (string counter in counters)
        {
            if (!usage.TryGetProperty(counter, out var value) || value.ValueKind != JsonValueKind.Number ||
                !value.TryGetUInt64(out ulong number))
                return null;
            if ((counter is "userCpu100ns" or "kernelCpu100ns") && number > long.MaxValue ||
                (counter is "totalProcesses" or "terminatedProcesses") && number > uint.MaxValue)
                return null;
            values.Add(counter, number);
        }
        return new { schema = schema.GetString(), scope = scope.GetString(), counters = values };
    }

    private static void VerifyProjection(string manifestPath, Manifest manifest)
    {
        string prefix = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(manifestPath))!, manifest.AttemptId.ToString("N"));
        using var execution = JsonDocument.Parse(ReadPinned(prefix + ".execution.json", manifest.ExecutionSha256, 4 * 1024 * 1024));
        var host = execution.RootElement;
        if (host.GetProperty("attemptId").GetGuid() != manifest.AttemptId ||
            host.GetProperty("invocationId").GetGuid() != manifest.InvocationId ||
            host.GetProperty("responseSha256").GetString() != manifest.ResponseSha256 ||
            host.GetProperty("projectionSha256").GetString() != manifest.ProjectionSha256 ||
            host.GetProperty("intentSha256").GetString() != manifest.IntentSha256 ||
            host.GetProperty("exitCode").GetInt32() != 0 ||
            host.GetProperty("processId").GetInt32() <= 0 ||
            host.GetProperty("unmatchedLoads").GetInt32() != 0)
            throw new InvalidDataException("Local execution differs from the snapshot attempt.");
        string intentPath = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(prefix)!, "..", "intent.json"));
        using var intent = JsonDocument.Parse(ReadPinned(intentPath, manifest.IntentSha256, 4 * 1024 * 1024));
        if (host.TryGetProperty("runtimeInventorySha256", out var runtimeInventorySha))
            VerifyRuntimeInventory(prefix, manifest, host, intent.RootElement, runtimeInventorySha.GetString());
        if (host.TryGetProperty("msBuildHostImage", out var msBuildHostImage))
        {
            if (!intent.RootElement.TryGetProperty("selection", out var selection) ||
                selection.ValueKind != JsonValueKind.Object || !selection.TryGetProperty("dotnet", out var dotnet) ||
                dotnet.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Local intent has no pinned MSBuild host image.");
            if (msBuildHostImage.ValueKind != JsonValueKind.Object ||
                msBuildHostImage.EnumerateObject().Count() != 3 ||
                !msBuildHostImage.TryGetProperty("path", out var observedPath) ||
                !msBuildHostImage.TryGetProperty("sha256", out var observedSha) ||
                !msBuildHostImage.TryGetProperty("bytes", out var observedBytes) ||
                observedPath.ValueKind != JsonValueKind.String || observedSha.ValueKind != JsonValueKind.String ||
                observedBytes.ValueKind != JsonValueKind.Number || !observedBytes.TryGetInt64(out long imageBytes) ||
                imageBytes is < 1 or > 134_217_728)
                throw new InvalidDataException("Local MSBuild host image observation is malformed.");
            string expectedPath = dotnet.GetProperty("path").GetString() ?? "";
            string expectedSha = dotnet.GetProperty("sha256").GetString() ?? "";
            string actualPath = observedPath.GetString() ?? "";
            string actualSha = observedSha.GetString() ?? "";
            if (!Path.IsPathFullyQualified(expectedPath) || !Path.IsPathFullyQualified(actualPath) ||
                !StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(expectedPath), expectedPath) ||
                !StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(actualPath), actualPath) ||
                !StringComparer.OrdinalIgnoreCase.Equals(expectedPath, actualPath) ||
                !ShaValid(expectedSha) || actualSha != expectedSha)
                throw new InvalidDataException("Local MSBuild host image differs from the pinned Host selection.");
        }
        if (host.TryGetProperty("isolation", out var isolation))
        {
            string? expectedSid = intent.RootElement.GetProperty("appContainerSid").GetString();
            if (string.IsNullOrEmpty(expectedSid) ||
                isolation.GetProperty("compilerAppContainerSid").GetString() != expectedSid ||
                isolation.GetProperty("compilerTokenVerified").ValueKind != JsonValueKind.True ||
                isolation.GetProperty("compilerJobDrained").ValueKind != JsonValueKind.True ||
                isolation.GetProperty("msBuildJobDrained").ValueKind != JsonValueKind.True)
                throw new InvalidDataException("Local containment observation differs from the Host intent.");
        }
        if (host.TryGetProperty("isolationReceiptSha256", out var isolationReceiptSha))
        {
            string receiptPath = prefix + ".isolation.json";
            byte[] receiptBytes = ReadPinned(receiptPath, isolationReceiptSha.GetString() ?? "", 8192);
            using var receiptDocument = JsonDocument.Parse(receiptBytes,
                new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
            var receipt = receiptDocument.RootElement;
            if (receipt.ValueKind != JsonValueKind.Object ||
                receipt.GetProperty("schema").GetString() != "hardwarebridge/local-isolation-observation/v1" ||
                receipt.GetProperty("invocationId").GetGuid() != manifest.InvocationId ||
                receipt.GetProperty("attemptId").GetGuid() != manifest.AttemptId ||
                receipt.GetProperty("intentSha256").GetString() != manifest.IntentSha256 ||
                receipt.GetProperty("hostProcessId").GetInt32() != host.GetProperty("hostProcessId").GetInt32() ||
                receipt.GetProperty("compilerProcessId").GetInt32() != host.GetProperty("processId").GetInt32() ||
                receipt.GetProperty("compilerCreatedUtc").GetInt64() != host.GetProperty("creationFileTimeUtc").GetInt64() ||
                receipt.GetProperty("msBuildProcessId").GetInt32() != host.GetProperty("msBuildProcessId").GetInt32() ||
                receipt.GetProperty("msBuildCreatedUtc").GetInt64() != host.GetProperty("msBuildCreatedUtc").GetInt64() ||
                receipt.GetProperty("probeProcessId").GetInt32() != host.GetProperty("probeProcessId").GetInt32() ||
                receipt.GetProperty("probeCreatedUtc").GetInt64() != host.GetProperty("probeCreatedUtc").GetInt64() ||
                receipt.GetProperty("msBuildHostImageSha256").GetString() != host.GetProperty("msBuildHostImage").GetProperty("sha256").GetString() ||
                !receipt.GetProperty("deadlineUtc").TryGetDateTimeOffset(out var deadline) || deadline.Offset != TimeSpan.Zero ||
                (host.TryGetProperty("deadlineUtc", out var hostDeadline) &&
                    (!hostDeadline.TryGetDateTimeOffset(out var executionDeadline) ||
                        executionDeadline.Offset != TimeSpan.Zero || executionDeadline != deadline)))
                throw new InvalidDataException("Local isolation receipt differs from the execution record.");
            var receiptIsolation = receipt.GetProperty("isolation");
            if (isolation.ValueKind != JsonValueKind.Object || receiptIsolation.ValueKind != JsonValueKind.Object ||
                isolation.GetRawText() != receiptIsolation.GetRawText())
                throw new InvalidDataException("Local isolation receipt contradicts the execution observation.");
        }
        using var projection = JsonDocument.Parse(ReadPinned(prefix + ".imports.json", manifest.ProjectionSha256, 8 * 1024 * 1024));
        var root = projection.RootElement;
        var tasks = root.GetProperty("cscInputs");
        if (host.TryGetProperty("resolverRuntimeLoads", out var resolverRuntimeLoads))
            VerifyResolverRuntimeLoads(host, root, resolverRuntimeLoads);
        if (root.GetProperty("schema").GetString() != "hardwarebridge/local-import-observation/v1" ||
            root.GetProperty("closure").GetString() != "Incomplete" ||
            root.GetProperty("rawBinlogSha256").GetString() != manifest.BinlogSha256 ||
            tasks.GetArrayLength() != 1 || !StringComparer.OrdinalIgnoreCase.Equals(
                tasks[0].GetProperty("project").GetString(), manifest.ProjectPath) ||
            !tasks[0].GetProperty("analyzers").EnumerateArray().Select(x =>
                Full(Path.GetDirectoryName(manifest.ProjectPath)!, x.GetString()!)).SequenceEqual(
                manifest.Inputs.Where(x => x.Kind == "analyzer").Select(x => x.PhysicalPath), StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException("Local projection does not match the final compiler task.");
        if (manifest.GeneratorEvidence is { } evidence)
            VerifyGeneratorEvidence(prefix, manifest, evidence, host);
        var archive = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var file in root.GetProperty("embeddedImports").EnumerateArray())
        {
            string sha = file.GetProperty("sha256").GetString()!;
            if (archive.Count >= 8192 || !ShaValid(sha) ||
                !archive.TryAdd(file.GetProperty("archivePath").GetString()!.Replace('\\', '/'), sha))
                throw new InvalidDataException("Invalid import archive.");
        }
        static string Key(string path) => path.Replace(":", "").Replace('\\', '/');
        if (!archive.TryGetValue(Key(manifest.ProjectPath), out var projectSha) || projectSha != manifest.ProjectSha256)
            throw new InvalidDataException("Archived project differs from the Host project.");
        if (intent.RootElement.TryGetProperty("assetsPin", out var assetsPin))
        {
            string? path = assetsPin.GetProperty("path").GetString();
            string? digest = assetsPin.GetProperty("sha256").GetString();
            string[] evaluatedAssets = root.GetProperty("evaluationProperties").EnumerateArray()
                .Where(row => row.GetProperty("name").GetString() == "ProjectAssetsFile" &&
                    StringComparer.OrdinalIgnoreCase.Equals(row.GetProperty("project").GetString(), manifest.ProjectPath))
                .Select(row => Full(Path.GetDirectoryName(manifest.ProjectPath)!, row.GetProperty("value").GetString()!))
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
            if (path is null || !Path.IsPathFullyQualified(path) || !ShaValid(digest) ||
                evaluatedAssets is not [var evaluated] || !StringComparer.OrdinalIgnoreCase.Equals(path, evaluated) ||
                !archive.TryGetValue(Key(path), out var archivedAssets) || archivedAssets != digest)
                throw new InvalidDataException("Archived restore assets differ from the Host-pinned evaluation.");
        }
        int index = 0, matched = 0;
        foreach (var row in root.GetProperty("imports").EnumerateArray())
        {
            if (index >= 8192 || row.GetProperty("order").GetInt32() != index++)
                throw new InvalidDataException("Invalid import event order.");
            if (row.GetProperty("ignored").GetBoolean() ||
                row.GetProperty("importedProject").GetString() is not { Length: > 0 } path) continue;
            if (!archive.ContainsKey(Key(path))) throw new InvalidDataException("Imported file missing from archive.");
            matched++;
        }
        if (matched == 0) throw new InvalidDataException("No resolved imports.");
    }

    private static void VerifyRuntimeInventory(string prefix, Manifest manifest, JsonElement host,
        JsonElement intent, string? digest)
    {
        using var inventory = JsonDocument.Parse(ReadPinned(prefix + ".runtime-inventory.json", digest ?? "", 4 * 1024 * 1024),
            new JsonDocumentOptions { MaxDepth = 16 });
        var root = inventory.RootElement;
        string[] fields = ["schema", "invocationId", "attemptId", "intentSha256", "msBuildHostImage",
            "msBuild", "compiler", "images", "resolverRuntimeLoads", "closure"];
        if (root.ValueKind != JsonValueKind.Object || root.EnumerateObject().Count() != fields.Length ||
            fields.Any(field => !root.TryGetProperty(field, out _)) ||
            root.GetProperty("schema").GetString() != "hardwarebridge/local-runtime-inventory/v1" ||
            root.GetProperty("invocationId").GetGuid() != manifest.InvocationId ||
            root.GetProperty("attemptId").GetGuid() != manifest.AttemptId ||
            root.GetProperty("intentSha256").GetString() != manifest.IntentSha256 ||
            root.GetProperty("closure").GetString() != "Incomplete" || host.GetProperty("closure").GetString() != "Incomplete")
            throw new InvalidDataException("Local runtime inventory origin or schema differs.");
        var build = intent.GetProperty("build");
        var selection = intent.GetProperty("selection");
        if (root.GetProperty("msBuild").GetRawText() != build.GetProperty("msBuild").GetRawText() ||
            root.GetProperty("compiler").GetRawText() != selection.GetProperty("compiler").GetRawText() ||
            root.GetProperty("msBuildHostImage").GetRawText() != host.GetProperty("msBuildHostImage").GetRawText() ||
            root.GetProperty("images").GetRawText() != host.GetProperty("images").GetRawText() ||
            root.GetProperty("resolverRuntimeLoads").GetRawText() != host.GetProperty("resolverRuntimeLoads").GetRawText())
            throw new InvalidDataException("Local runtime inventory differs from Host pins.");
    }

    private static void VerifyResolverRuntimeLoads(JsonElement host, JsonElement projection, JsonElement rows)
    {
        if (rows.ValueKind != JsonValueKind.Array || rows.GetArrayLength() > 4096)
            throw new InvalidDataException("Invalid resolver runtime load inventory.");
        var imports = projection.GetProperty("loadedAssemblies");
        var images = host.GetProperty("images");
        if (images.ValueKind != JsonValueKind.Array || images.GetArrayLength() > 8192)
            throw new InvalidDataException("Invalid pinned runtime image inventory.");
        var imageByPath = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var image in images.EnumerateArray())
        {
            if (image.ValueKind != JsonValueKind.Object || !image.TryGetProperty("mvid", out var mvid) ||
                mvid.ValueKind != JsonValueKind.String) continue;
            string path = image.GetProperty("path").GetString() ?? "";
            if (!Path.IsPathFullyQualified(path) || !imageByPath.TryAdd(Path.GetFullPath(path), image))
                throw new InvalidDataException("Invalid pinned runtime image inventory.");
        }
        var uniquePinnedPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        int unmatched = 0;
        int index = 0;
        foreach (var row in rows.EnumerateArray())
        {
            if (row.ValueKind != JsonValueKind.Object || row.EnumerateObject().Count() != 6 ||
                !row.TryGetProperty("path", out var pathValue) || !row.TryGetProperty("mvid", out var mvidValue) ||
                !row.TryGetProperty("context", out var contextValue) || !row.TryGetProperty("sha256", out var shaValue) ||
                !row.TryGetProperty("bytes", out var bytesValue) || !row.TryGetProperty("assemblyVersion", out var versionValue) ||
                pathValue.ValueKind != JsonValueKind.String || mvidValue.ValueKind != JsonValueKind.String ||
                contextValue.ValueKind != JsonValueKind.String ||
                shaValue.ValueKind is not (JsonValueKind.String or JsonValueKind.Null) ||
                bytesValue.ValueKind is not (JsonValueKind.Number or JsonValueKind.Null) ||
                versionValue.ValueKind is not (JsonValueKind.String or JsonValueKind.Null))
                throw new InvalidDataException("Malformed resolver runtime load row.");
            string path = pathValue.GetString()!;
            if (!Path.IsPathFullyQualified(path) || !StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(path), path))
                throw new InvalidDataException("Resolver runtime load path is not canonical.");
            if (index >= imports.GetArrayLength()) throw new InvalidDataException("Resolver load order exceeds pinned imports.");
            var imported = imports[index++];
            string importPath = imported.GetProperty("path").GetString() ?? "";
            string importMvid = imported.GetProperty("mvid").GetString() ?? "";
            string importContext = imported.GetProperty("context").GetString() ?? "";
            if (!StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(importPath), path) ||
                !StringComparer.OrdinalIgnoreCase.Equals(importMvid, mvidValue.GetString()) ||
                !StringComparer.Ordinal.Equals(importContext, contextValue.GetString()))
                throw new InvalidDataException("Resolver runtime load order differs from pinned imports.");
            if (!imageByPath.TryGetValue(path, out var image))
            {
                if (shaValue.ValueKind != JsonValueKind.Null || bytesValue.ValueKind != JsonValueKind.Null ||
                    versionValue.ValueKind != JsonValueKind.Null)
                    throw new InvalidDataException("Unmatched resolver load unexpectedly has managed image pins.");
                unmatched++;
                continue;
            }
            if (shaValue.ValueKind != JsonValueKind.String || bytesValue.ValueKind != JsonValueKind.Number ||
                !bytesValue.TryGetInt64(out long length) || length is < 1 or > 536_870_912 ||
                versionValue.ValueKind is not (JsonValueKind.String or JsonValueKind.Null) ||
                !ShaValid(shaValue.GetString()))
                throw new InvalidDataException("Matched resolver load has invalid image pins.");
            if (image.GetProperty("sha256").GetString() != shaValue.GetString() ||
                image.GetProperty("bytes").GetInt64() != length ||
                image.GetProperty("mvid").GetString() != mvidValue.GetString() ||
                !NullableStringEquals(image.GetProperty("assemblyVersion"), versionValue))
                throw new InvalidDataException("Resolver runtime load differs from the pinned image.");
            uniquePinnedPaths.Add(path);
        }
        if (index != imports.GetArrayLength() || host.GetProperty("reportedLoads").GetInt32() != rows.GetArrayLength() ||
            host.GetProperty("pinnedLoads").GetInt32() != uniquePinnedPaths.Count ||
            host.GetProperty("unmatchedLoads").GetInt32() != unmatched)
            throw new InvalidDataException("Resolver runtime load totals differ from the Host summary.");

        static bool NullableStringEquals(JsonElement left, JsonElement right) =>
            left.ValueKind == JsonValueKind.Null ? right.ValueKind == JsonValueKind.Null :
            left.ValueKind == JsonValueKind.String && right.ValueKind == JsonValueKind.String &&
            StringComparer.Ordinal.Equals(left.GetString(), right.GetString());
    }

    private static string AdmitGeneratedSources(Request snapshot, Manifest manifest, byte[] provenance)
    {
        using var document = JsonDocument.Parse(provenance);
        var observation = document.RootElement.GetProperty("observation");
        if (snapshot.GeneratorEvidence?.Status != GeneratorOutputStatus.ObservedOutputs ||
            !observation.TryGetProperty("generatorExecutionCoverage", out var coverage) ||
            coverage.GetString() != "CompilerReported" ||
            observation.GetProperty("providerEventsLost").GetInt32() != 0 ||
            !ShaValid(observation.GetProperty("reportSha256").GetString()) ||
            snapshot.GeneratedFiles.Length != manifest.Outputs.Length ||
            snapshot.GeneratedFiles.Length > 2048)
            throw new InvalidDataException("Local generated source evidence is incomplete.");

        var generated = snapshot.GeneratedFiles.ToDictionary(row => row.Path, StringComparer.OrdinalIgnoreCase);
        var runs = observation.GetProperty("outputRuns");
        if (runs.GetArrayLength() != generated.Count)
            throw new InvalidDataException("Compiler report does not cover every generated source.");
        foreach (var run in runs.EnumerateArray())
        {
            string path = "generated/" + run.GetProperty("path").GetString()!.Replace('\\', '/');
            if (!generated.Remove(path, out var file) || file.Path != path ||
                file.Sha256 != run.GetProperty("sha256").GetString() ||
                run.GetProperty("source").GetString() != "CscReportAnalyzer" ||
                run.GetProperty("reportLine").GetInt32() < 1 ||
                !snapshot.Analyzers.Any(row => row.Sha256 == run.GetProperty("analyzerSha256").GetString()))
                throw new InvalidDataException("Generated source does not match the observed compiler run.");
        }
        // The frontend already hashes ordered source bytes, including the generated trees.
        // Add ordered generator inputs without attempt-specific paths or evidence pins.
        return Sha(JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.local-generator-inputs/v1",
            inputs = manifest.Inputs.Where(row => row.Kind is "analyzer" or "additionalFile" or "analyzerConfig")
                .Select(row => new { row.Kind, row.Path, row.Bytes, row.Sha256 })
        }, Json));
    }

    private static byte[] EncodeAnalyzerProvenance(Request snapshot, Manifest manifest, string manifestPath, string manifestSha256)
    {
        var declarations = CSharpHlsLocalAnalyzerProvenance.Describe(
            snapshot.Analyzers.Select(row => (row.Path, row.Sha256, Convert.FromBase64String(row.Base64))).ToArray(),
            manifest.Outputs.Select(row => (row.Path, row.Sha256)).ToArray());
        var observation = ReadCompilerObservation(manifest, manifestPath, declarations);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.local-analyzer-provenance/v1",
            snapshot.InvocationId, snapshot.AttemptId, snapshot.SnapshotSha256, manifestSha256,
            snapshot.ResponseSha256, snapshot.ProjectionSha256, snapshot.ExecutionSha256,
            receiptSha256 = snapshot.GeneratorEvidence!.ReceiptSha256,
            observation,
            declarations.Analyzers, declarations.Outputs
        }, Json);
        if (bytes.Length > 8 * 1024 * 1024)
            throw new InvalidDataException("Local Analyzer provenance exceeds its byte budget.");
        return bytes;
    }

    private static object ReadCompilerObservation(Manifest manifest, string manifestPath,
        CSharpHlsLocalAnalyzerProvenance.Assessment declarations)
    {
        string directory = Path.GetDirectoryName(Path.GetFullPath(manifestPath))!;
        string prefix = Path.Combine(directory, manifest.AttemptId.ToString("N"));
        using var execution = JsonDocument.Parse(ReadPinned(prefix + ".execution.json", manifest.ExecutionSha256, 4 * 1024 * 1024));
        var host = execution.RootElement;
        if (!host.TryGetProperty("traceProjection", out var pin) || pin.ValueKind == JsonValueKind.Null)
            return new { runtimeDependencyCoverage = "Unavailable", generatorExecutionCoverage = "Unavailable" };
        string projectionPath = prefix + ".csc-trace.json";
        if (!StringComparer.OrdinalIgnoreCase.Equals(pin.GetProperty("path").GetString(), projectionPath))
            throw new InvalidDataException("Local compiler trace projection path differs from the attempt.");
        string sha = pin.GetProperty("sha256").GetString()!;
        using var projected = JsonDocument.Parse(ReadPinned(projectionPath, sha, 8 * 1024 * 1024));
        var trace = projected.RootElement;
        if (trace.GetProperty("schema").GetString() != "hardwarebridge/local-csc-trace/v1" ||
            trace.GetProperty("processId").GetInt32() != host.GetProperty("processId").GetInt32() ||
            trace.GetProperty("rawSha256").GetString() != host.GetProperty("trace").GetProperty("sha256").GetString())
            throw new InvalidDataException("Local compiler trace belongs to another execution.");
        int lost = trace.GetProperty("eventsLost").GetInt32();
        var loads = trace.GetProperty("loads");
        var callbacks = trace.GetProperty("generatorEvents");
        if (lost < 0 || loads.GetArrayLength() > 8192 || callbacks.GetArrayLength() > 8192)
            throw new InvalidDataException("Invalid Local compiler trace counters.");
        var owners = declarations.Analyzers.ToLookup(x => x.AssemblyName, StringComparer.OrdinalIgnoreCase);
        var dependencies = loads.EnumerateArray().Where(load => load.GetProperty("success").GetBoolean())
            .Select(load =>
            {
                string requester = load.GetProperty("requestingAssembly").GetString()?.Split(',', 2)[0] ?? "";
                string[] pins = owners[requester].Select(x => x.Sha256).Distinct(StringComparer.Ordinal).Take(2).ToArray();
                return new { load = load.Clone(), analyzerSha256 = pins is [var digest] ? digest : null };
            }).Where(x => x.analyzerSha256 is not null).ToArray();
        var generatorRuns = callbacks.EnumerateArray().Where(x =>
            x.GetProperty("kind").GetString() is "GeneratorStart" or "GeneratorStop").Select(row => row.Clone()).ToArray();
        var outputRuns = new List<object>();
        string? reportSha = null;
        if (host.TryGetProperty("generatorReport", out var reportPin) && reportPin.ValueKind == JsonValueKind.Object)
        {
            string path = prefix + ".csc-report.json";
            if (!StringComparer.OrdinalIgnoreCase.Equals(reportPin.GetProperty("path").GetString(), path))
                throw new InvalidDataException("Unexpected compiler report location.");
            reportSha = reportPin.GetProperty("sha256").GetString()!;
            using var reportDoc = JsonDocument.Parse(ReadPinned(path, reportSha, 4 * 1024 * 1024));
            var report = reportDoc.RootElement;
            if (report.GetProperty("schema").GetString() != "hardwarebridge/local-csc-report/v1" ||
                report.GetProperty("processId").GetInt32() != host.GetProperty("processId").GetInt32() ||
                !ParseResponse(manifest).ReportAnalyzer)
                throw new InvalidDataException("The selected compiler did not request this timing report.");
            var timings = ReadGeneratorTimings(report.GetProperty("report").GetString()!);
            var analyzerInputs = manifest.Inputs.Where(x => x.Kind == "analyzer").ToArray();
            foreach (var output in declarations.Outputs)
            {
                if (output.AnalyzerSha256 is null || output.GeneratorType is null) continue;
                string[] paths = analyzerInputs.Where(input => input.Sha256 == output.AnalyzerSha256)
                    .Select(input => input.PhysicalPath).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToArray();
                if (paths is not [var analyzerPath]) continue;
                var loaded = loads.EnumerateArray().Where(row => row.GetProperty("success").GetBoolean() &&
                    StringComparer.OrdinalIgnoreCase.Equals(row.GetProperty("path").GetString(), analyzerPath))
                    .Select(row => row.GetProperty("resultAssembly").GetString()).Distinct().Take(2).ToArray();
                if (loaded is not [string assembly] || !assembly.StartsWith(output.GeneratorAssembly + ", ", StringComparison.Ordinal) ||
                    !timings.TryGetValue((assembly, output.GeneratorType), out int line) || line <= 0) continue;
                outputRuns.Add(new
                {
                    source = "CscReportAnalyzer", reportLine = line, assembly, output.GeneratorType,
                    output.AnalyzerSha256, output.HintName, output.Path, output.Sha256
                });
            }
        }
        return new
        {
            projectionSha256 = sha, rawSha256 = trace.GetProperty("rawSha256").GetString(),
            providerEventsLost = lost, reportedAssemblyLoads = loads.GetArrayLength(),
            runtimeDependencyCoverage = dependencies.Length == 0 ? "Unavailable" : "ObservedSubset",
            generatorExecutionCoverage = outputRuns.Count > 0 ? "CompilerReported" :
                generatorRuns.Length == 0 ? "Unavailable" : "ObservedSubset",
            reportSha256 = reportSha, outputRuns,
            analyzerDependencyLoads = dependencies, generatorRuns
        };
    }

    private static Dictionary<(string Assembly, string Type), int> ReadGeneratorTimings(string report)
    {
        var result = new Dictionary<(string, string), int>();
        using var reader = new StringReader(report);
        bool inTable = false;
        string? assembly = null;
        int lineNumber = 0;
        while (reader.ReadLine() is { } line)
        {
            if (++lineNumber > 32768 || line.Length > 16384) throw new InvalidDataException("Excessive compiler report.");
            string[] columns = line.Split(' ', 3, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            if (columns.Length != 3) { assembly = null; continue; }
            if (columns[2] is "Generator" or "Генератор" && columns[1] == "%")
            {
                inTable = true;
                assembly = null;
                continue;
            }
            if (line.TrimEnd().EndsWith("%   Генератор", StringComparison.Ordinal) ||
                line.TrimEnd().EndsWith("%   Generator", StringComparison.Ordinal))
            {
                inTable = true;
                assembly = null;
                continue;
            }
            if (!inTable || !columns[0].All(ch => char.IsAsciiDigit(ch) || ch is '.' or ',' or '<') ||
                !columns[1].All(ch => char.IsAsciiDigit(ch) || ch == '<')) continue;
            if (columns[2].Contains(", Version=", StringComparison.Ordinal)) assembly = columns[2];
            else if (assembly is not null && !result.TryAdd((assembly, columns[2]), lineNumber))
                result[(assembly, columns[2])] = -1;
        }
        return result;
    }

    private static void VerifyGeneratorEvidence(string prefix, Manifest manifest, GeneratorEvidence evidence, JsonElement host)
    {
        int count = manifest.Inputs.Count(row => row.Kind == "analyzer");
        var expected = manifest.Outputs.Length > 0 ? GeneratorOutputStatus.ObservedOutputs :
            count == 0 ? GeneratorOutputStatus.NoAnalyzerInputs : GeneratorOutputStatus.ObservedEmpty;
        string directory = Path.GetDirectoryName(prefix)!;
        if (evidence.Status != expected || count != evidence.AnalyzerCount ||
            count == 0 && manifest.Outputs.Length != 0 ||
            evidence.ReceiptSha256 != host.GetProperty("generatedOutputReceiptSha256").GetString() ||
            !Path.IsPathFullyQualified(evidence.ReceiptPath) ||
            !StringComparer.OrdinalIgnoreCase.Equals(Path.GetDirectoryName(Path.GetFullPath(evidence.ReceiptPath)), directory) ||
            !evidence.ReceiptPath.EndsWith(".receipt.json", StringComparison.Ordinal))
            throw new InvalidDataException("Invalid Local generator evidence.");

        using var document = JsonDocument.Parse(ReadPinned(evidence.ReceiptPath, evidence.ReceiptSha256, 8 * 1024 * 1024),
            new JsonDocumentOptions { MaxDepth = 8 });
        var receipt = document.RootElement;
        string captureDirectory = evidence.ReceiptPath[..^".receipt.json".Length];
        var files = receipt.GetProperty("files");
        string? executable = receipt.GetProperty("executablePath").GetString();
        string? executableSha = receipt.GetProperty("executableSha256").GetString();
        if (receipt.GetProperty("schema").GetString() != "hybridcpu.csc-generated-output-capture/v1" ||
            receipt.GetProperty("probePid").GetInt32() != host.GetProperty("hostProcessId").GetInt32() ||
            receipt.GetProperty("childPid").GetInt32() != host.GetProperty("processId").GetInt32() ||
            receipt.GetProperty("childExitCode").GetInt32() != 0 ||
            receipt.GetProperty("responseSha256").GetString() != manifest.ResponseSha256 ||
            !StringComparer.OrdinalIgnoreCase.Equals(receipt.GetProperty("captureDirectory").GetString(), captureDirectory) ||
            files.GetArrayLength() != manifest.Outputs.Length ||
            !ShaValid(executableSha) || !host.GetProperty("images").EnumerateArray().Any(image =>
                StringComparer.OrdinalIgnoreCase.Equals(image.GetProperty("path").GetString(), executable) &&
                image.GetProperty("sha256").GetString() == executableSha))
            throw new InvalidDataException("Generator receipt differs from the selected compiler execution.");
        int index = 0;
        foreach (var file in files.EnumerateArray())
        {
            Output output = manifest.Outputs[index++];
            if (file.GetProperty("path").GetString() != output.Path ||
                file.GetProperty("bytes").GetInt64() != output.Bytes ||
                file.GetProperty("sha256").GetString() != output.Sha256 ||
                !StringComparer.OrdinalIgnoreCase.Equals(file.GetProperty("capturedPath").GetString(), output.PhysicalPath) ||
                !StringComparer.OrdinalIgnoreCase.Equals(Path.Combine(captureDirectory, output.Path), output.PhysicalPath) ||
                Path.IsPathRooted(output.Path) || output.Path.Split('/', '\\').Contains(".."))
                throw new InvalidDataException("Generated output differs from the pinned receipt.");
        }
    }

    private static Request Build(Manifest manifest, CSharpHlsSourceIdentityV1? origin = null,
        CSharpHlsRootSelectorV1? selector = null, bool allowSourceLink = false)
    {
        bool v3 = manifest.Schema == "hardwarebridge/local-snapshot-input/v3";
        if (v3 && !allowSourceLink)
            throw new InvalidDataException("Local snapshot input v3 is restricted to packed preparation.");
        string project = Path.GetFullPath(manifest.ProjectPath);
        string root = Path.GetDirectoryName(project)!;
        if (!Path.IsPathFullyQualified(manifest.ProjectPath) || !File.Exists(project) ||
            HashFile(project) != manifest.ProjectSha256) throw new InvalidDataException("Project bytes differ from the Host pin.");
        CSharpCommandLineArguments parsed = ParseResponse(manifest, out var argv);

        var rows = new List<(Input Pin, byte[] Bytes)>();
        long total = 0;
        foreach (Input pin in manifest.Inputs)
        {
            if (pin is null || pin.Kind is not ("source" or "metadataReference" or "analyzer" or "additionalFile" or "analyzerConfig" or "embeddedFile" or "sourceLink") ||
                pin.Kind == "sourceLink" && !v3 ||
                pin.Path is not { Length: > 0 and <= 4096 } || pin.Path.Any(char.IsControl) ||
                pin.PhysicalPath is not { Length: > 0 and <= 4096 } || !Path.IsPathFullyQualified(pin.PhysicalPath) ||
                pin.Bytes is < 0 or > 64 * 1024 * 1024 || !ShaValid(pin.Sha256)) throw new InvalidDataException("Invalid Local input row.");
            if ((total += pin.Bytes) > 256L * 1024 * 1024)
                throw new InvalidDataException("Declared Local compiler inputs exceed the total byte bound.");
            if (v3 && pin.Kind is ("source" or "sourceLink" or "embeddedFile"))
            {
                string physical = Path.GetFullPath(pin.PhysicalPath);
                if (!StringComparer.OrdinalIgnoreCase.Equals(physical, pin.PhysicalPath) ||
                    !StringComparer.Ordinal.Equals(pin.Path, pin.Kind == "source"
                        ? Path.GetRelativePath(root, physical).Replace('\\', '/')
                        : pin.Kind + "/" + Path.GetFileName(physical)))
                    throw new InvalidDataException("Local snapshot v3 input path is not the canonical role and file name.");
                RequireContainedRegularFile(root, physical);
            }
        }
        if (v3)
        {
            foreach (string role in new[] { "source", "sourceLink", "embeddedFile" })
            {
                var roleRows = manifest.Inputs.Where(row => row.Kind == role).ToArray();
                if (roleRows.Select(row => Path.GetFullPath(row.PhysicalPath)).Distinct(StringComparer.OrdinalIgnoreCase).Count() != roleRows.Length ||
                    roleRows.Select(row => row.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != roleRows.Length)
                    throw new InvalidDataException("Duplicate local snapshot input in role " + role + ".");
            }
            string[] sourceLinkPaths = Ordered("sourceLink");
            if (sourceLinkPaths.Length != 1 || manifest.Inputs.Any(row => row.Kind != "sourceLink" &&
                    StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(row.PhysicalPath), sourceLinkPaths[0])))
                throw new InvalidDataException("SourceLink must be one explicit file without a role alias.");
        }
        string[] Ordered(string kind) =>
            manifest.Inputs.Where(r => r.Kind == kind).Select(r => Path.GetFullPath(r.PhysicalPath)).ToArray();
        Match("source", parsed.SourceFiles.Select(f => Full(root, f.Path)));
        Match("metadataReference", parsed.MetadataReferences.Select(r => Full(root, r.Reference)));
        Match("analyzer", parsed.AnalyzerReferences.Select(r => Full(root, r.FilePath)));
        Match("additionalFile", parsed.AdditionalFiles.Select(f => Full(root, f.Path)));
        Match("analyzerConfig", parsed.AnalyzerConfigPaths.Select(p => Full(root, p)));
        if (!v3 && (parsed.SourceLink is not null || parsed.EmbeddedFiles.Length != 0 ||
            manifest.Inputs.Any(pin => pin.Kind == "embeddedFile")))
            throw new InvalidDataException("SourceLink and embedded inputs require a packed v3 capture.");

        if (v3)
        {
            string[] switches = ExplicitCompilerFileSwitches(argv);
            string[] explicitSourceLinks = switches.Where(row => row.StartsWith("sourceLink:", StringComparison.Ordinal))
                .Select(row => row["sourceLink:".Length..]).ToArray();
            string[] explicitEmbedded = switches.Where(row => row.StartsWith("embeddedFile:", StringComparison.Ordinal))
                .Select(row => row["embeddedFile:".Length..]).ToArray();
            if (explicitSourceLinks.Length != 1)
                throw new InvalidDataException("Local snapshot v3 requires exactly one explicit SourceLink switch.");
            string? roslynSourceLink = parsed.SourceLink;
            if (string.IsNullOrWhiteSpace(roslynSourceLink))
                throw new InvalidDataException("Roslyn did not parse the explicit SourceLink path.");
            string sourceLinkPath = Full(root, roslynSourceLink);
            if (!StringComparer.OrdinalIgnoreCase.Equals(sourceLinkPath, Full(root, explicitSourceLinks[0])) ||
                !StringComparer.OrdinalIgnoreCase.Equals(sourceLinkPath, Ordered("sourceLink").Single()))
                throw new InvalidDataException("Explicit, Roslyn parsed, and Host pinned SourceLink paths differ.");
            string[] parsedEmbedded = parsed.EmbeddedFiles.Select(file => Full(root, file.Path)).ToArray();
            string[] declaredEmbedded = Ordered("embeddedFile");
            string[] explicitEmbeddedPaths = explicitEmbedded.Select(path => Full(root, path)).ToArray();
            if (!parsedEmbedded.SequenceEqual(explicitEmbeddedPaths, StringComparer.OrdinalIgnoreCase) ||
                !declaredEmbedded.SequenceEqual(parsedEmbedded, StringComparer.OrdinalIgnoreCase) ||
                parsedEmbedded.Distinct(StringComparer.OrdinalIgnoreCase).Count() != parsedEmbedded.Length)
                throw new InvalidDataException("Explicit, Roslyn parsed, and Host pinned embedded-file order differs.");
            var sourcesByPath = manifest.Inputs.Where(pin => pin.Kind == "source")
                .ToDictionary(pin => pin.PhysicalPath, StringComparer.OrdinalIgnoreCase);
            foreach (var embedded in manifest.Inputs.Where(pin => pin.Kind == "embeddedFile"))
                if (!sourcesByPath.TryGetValue(embedded.PhysicalPath, out var source) ||
                    source.Bytes != embedded.Bytes || source.Sha256 != embedded.Sha256)
                    throw new InvalidDataException("Embedded inputs must be identically pinned source files.");
            foreach (var pin in manifest.Inputs)
                if (pin.Kind is not ("source" or "embeddedFile") &&
                    sourcesByPath.ContainsKey(Path.GetFullPath(pin.PhysicalPath)))
                    throw new InvalidDataException("Only explicit embedded inputs may share a source path.");
        }

        // Match every operand before opening files. Read each role independently
        // against its length and SHA, even for an embedded copy of a source.
        foreach (var pin in manifest.Inputs)
        {
            byte[] content = ReadBounded(pin.PhysicalPath, checked((int)pin.Bytes));
            if (content.LongLength != pin.Bytes || Sha(content) != pin.Sha256)
                throw new InvalidDataException("Local input bytes differ from Host pins.");
            rows.Add((pin, content));
        }
        FileRow? sourceLink = v3 ? Select("sourceLink").Single() : null;
        FileRow[] embeddedRows = Select("embeddedFile");

        FileRow[] Select(string kind) => rows.Where(r => r.Pin.Kind == kind)
            .Select(r => new FileRow(r.Pin.Path.Replace('\\', '/'), r.Bytes.LongLength, r.Pin.Sha256,
                Convert.ToBase64String(r.Bytes))).ToArray();
        FileRow[] generated = manifest.Outputs.Select(output =>
        {
            if (output is null || output.Path is not { Length: > 0 and <= 4096 } ||
                output.PhysicalPath is not { Length: > 0 and <= 4096 } || !Path.IsPathFullyQualified(output.PhysicalPath) ||
                output.Bytes is < 0 or > 16 * 1024 * 1024 || !ShaValid(output.Sha256))
                throw new InvalidDataException("Invalid generated output row.");
            if ((total += output.Bytes) > 256L * 1024 * 1024) throw new InvalidDataException("Generated output exceeds total bound.");
            byte[] content = ReadBounded(output.PhysicalPath, checked((int)output.Bytes));
            if (content.LongLength != output.Bytes || Sha(content) != output.Sha256)
                throw new InvalidDataException("Generated output differs from Host pins.");
            return new FileRow("generated/" + output.Path.Replace('\\', '/'), content.LongLength, output.Sha256, Convert.ToBase64String(content));
        }).ToArray();
        FileRow[] sources = Select("source").Concat(generated).ToArray();
        FileRow[] references = Select("metadataReference");
        var trees = sources.Select(row => CSharpSyntaxTree.ParseText(SourceText(row, parsed), parsed.ParseOptions, row.Path)).ToArray();
        var referencesActual = parsed.MetadataReferences.Select(reference =>
        {
            string physical = Full(root, reference.Reference);
            var row = rows.Single(r => r.Pin.Kind == "metadataReference" &&
                StringComparer.OrdinalIgnoreCase.Equals(Path.GetFullPath(r.Pin.PhysicalPath), physical));
            return MetadataReference.CreateFromImage(ImmutableArray.CreateRange(row.Bytes), reference.Properties, filePath: row.Pin.Path);
        }).ToArray();
        CSharpCompilation compilation = CSharpCompilation.Create(parsed.CompilationName, trees, referencesActual, parsed.CompilationOptions);
        if (compilation.GetDiagnostics().Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new InvalidDataException("Captured Local inputs do not compile under parsed Csc options.");
        string metadataType = selector?.MetadataType ?? "emu8080.Core.Utils";
        string member = selector?.Member ?? "GetValue";
        string[] parameterTypes = selector?.ParameterTypes.ToArray() ?? ["System.Byte", "System.Byte"];
        string returnType = selector?.ReturnType ?? "System.UInt16";
        var method = compilation.GetTypeByMetadataName(metadataType)?.GetMembers(member)
            .OfType<IMethodSymbol>().Where(m => m.DeclaringSyntaxReferences.Length == 1 &&
                m.Arity == (selector?.GenericArity ?? 0) &&
                m.Parameters.Select(p => RoslynHardwareSymbolFingerprint.CanonicalType(p.Type))
                    .SequenceEqual(parameterTypes, StringComparer.Ordinal) &&
                RoslynHardwareSymbolFingerprint.CanonicalType(m.ReturnType) == returnType).Take(2).ToArray() ?? [];
        if (method.Length != 1) throw new InvalidDataException("Local root is not a unique source symbol.");
        var symbol = method[0];
        var declaration = symbol.DeclaringSyntaxReferences.Single();
        string sourceDigest = RoslynHardwareSymbolFingerprint.ComputeSourceDigest(declaration.SyntaxTree);
        string logicalSource = sources.Single(row => string.Equals(row.Path, declaration.SyntaxTree.FilePath, StringComparison.Ordinal)).Path;
        var identity = new HardwareBindingSource { Repository = origin?.Repository ?? "local", Commit = origin?.Commit ?? manifest.ProjectSha256,
            Path = logicalSource, Assembly = symbol.ContainingAssembly.Name, Type = metadataType, Member = member,
            MemberKind = "method", ParameterTypes = parameterTypes, ReturnType = returnType,
            GenericArity = 0, SourceDigest = sourceDigest };
        string symbolSha = RoslynHardwareSymbolFingerprint.ComputeSymbolDigest(symbol, identity, sourceDigest);
        var symbolIdentity = new SymbolIdentity(identity.Repository, identity.Commit, symbol.ContainingAssembly.Name,
            metadataType, member, parameterTypes, returnType, logicalSource, sourceDigest);
        Request request = new(v3 ? "circuitweave.local-snapshot-request/v3" : manifest.GeneratorEvidence is null ? "circuitweave.local-snapshot-request/v1" :
            "circuitweave.local-snapshot-request/v2", manifest.InvocationId, manifest.AttemptId,
            project, manifest.ProjectSha256, manifest.SdkVersion, manifest.TargetFramework, manifest.Configuration,
            manifest.ResponseSha256, manifest.IntentSha256, manifest.ProjectionSha256, manifest.BinlogSha256, manifest.ExecutionSha256, "", symbolSha, symbolIdentity, sources, references, Select("analyzer"),
            Select("additionalFile"), Select("analyzerConfig"), embeddedRows, generated, manifest.GeneratorEvidence);
        return request with { SourceLink = sourceLink };

        void Match(string kind, IEnumerable<string> expected)
        {
            string[] declared = Ordered(kind);
            string[] actual = expected.Select(Path.GetFullPath).ToArray();
            if (!declared.SequenceEqual(actual, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException("Host ordered " + kind + " inputs differ from the pinned response.");
        }
    }

    private static CSharpCommandLineArguments ParseResponse(Manifest manifest) =>
        ParseResponse(manifest, out _);

    private static CSharpCommandLineArguments ParseResponse(Manifest manifest, out string[] argv)
    {
        string root = Path.GetDirectoryName(manifest.ProjectPath)!;
        byte[] response = Convert.FromBase64String(manifest.ResponseBase64);
        if (response.Length is < 1 or > 16 * 1024 * 1024 || Sha(response) != manifest.ResponseSha256)
            throw new InvalidDataException("Response bytes differ from the Host pin.");
        string text = new UTF8Encoding(false, true).GetString(response);
        if (text.StartsWith('\ufeff')) text = text[1..];
        argv = CommandLineParser.SplitCommandLineIntoArguments(text, removeHashComments: true).ToArray();
        if (argv.Length is < 1 or > 8192 || argv.Any(a => a.Length is 0 or > 32768 || a[0] == '@'))
            throw new InvalidDataException("Nested or excessive response arguments are unsupported.");
        CSharpCommandLineArguments parsed = CSharpCommandLineParser.Default.Parse(argv, root, null, null);
        if (parsed.Errors.Any(d => d.Severity == DiagnosticSeverity.Error) || parsed.EmbeddedFiles.Length > 512 ||
            parsed.SourceFiles.Length is < 1 or > 2048 || parsed.MetadataReferences.Length is < 1 or > 2048)
            throw new InvalidDataException("Roslyn rejected the captured response file.");
        // The Local snapshot profile admits UTF-8 source bytes only. An explicit
        // legacy code page must not be silently interpreted as UTF-8 during replay.
        if (parsed.Encoding is { CodePage: not 65001 } ||
            parsed.ChecksumAlgorithm is not (Microsoft.CodeAnalysis.Text.SourceHashAlgorithm.Sha1 or
                Microsoft.CodeAnalysis.Text.SourceHashAlgorithm.Sha256))
            throw new InvalidDataException("Local capture requires UTF-8 and a supported source checksum algorithm.");

        return parsed;
    }

    private static string[] ExplicitCompilerFileSwitches(string[] argv)
    {
        List<string> result = [];
        foreach (string argument in argv)
        {
            string value = argument;
            if (value.Length == 0 || value[0] is not ('/' or '-')) continue;
            int colon = value.IndexOf(':');
            string name = value[1..(colon < 0 ? value.Length : colon)];
            if (!name.Equals("sourcelink", StringComparison.OrdinalIgnoreCase) &&
                !name.Equals("embed", StringComparison.OrdinalIgnoreCase)) continue;
            if (colon < 0) throw new InvalidDataException("Implicit SourceLink or embedded-file switch is unsupported.");
            string path = value[(colon + 1)..];
            bool quoted = path.Length >= 2 && path[0] == '"' && path[^1] == '"';
            if (quoted) path = path[1..^1];
            if (string.IsNullOrWhiteSpace(path) || path.IndexOfAny([';', '*', '?', '"', '\0']) >= 0 ||
                path.Contains(',') && !name.Equals("sourcelink", StringComparison.OrdinalIgnoreCase) &&
                    !(quoted && name.Equals("embed", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidDataException("SourceLink and embedded-file switches require one explicit local path.");
            result.Add((name.Equals("sourcelink", StringComparison.OrdinalIgnoreCase) ? "sourceLink:" : "embeddedFile:") + path);
        }
        return result.ToArray();
    }

    private static void RequireContainedRegularFile(string root, string path)
    {
        string fullRoot = Path.GetFullPath(root);
        string fullPath = Path.GetFullPath(path);
        string relative = Path.GetRelativePath(fullRoot, fullPath);
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
            !File.Exists(fullPath) || (File.GetAttributes(fullPath) & FileAttributes.Directory) != 0)
            throw new InvalidDataException("SourceLink and embedded-file inputs must be regular files under the project root.");
        string? current = fullPath;
        while (current is not null)
        {
            if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("SourceLink and embedded-file paths cannot contain reparse points.");
            if (StringComparer.OrdinalIgnoreCase.Equals(current, fullRoot)) return;
            current = Path.GetDirectoryName(current);
        }
        throw new InvalidDataException("Local compiler input escaped its project root.");
    }

    private static SnapshotContent SnapshotProjection(Request request) => new(
        request.ResponseSha256, request.ProjectSha256, request.SdkVersion, request.TargetFramework, request.Configuration,
        request.Sources, request.MetadataReferences, request.Analyzers, request.AdditionalFiles, request.AnalyzerConfigs,
        request.EmbeddedFiles, request.GeneratedFiles, request.SourceLink);

    private static Microsoft.CodeAnalysis.Text.SourceText SourceText(FileRow row, CSharpCommandLineArguments parsed)
    {
        byte[] bytes = Convert.FromBase64String(row.Base64);
        // Validate the supported encoding before Roslyn consumes the original
        // bytes. Keeping the bytes preserves BOM handling and source checksums.
        _ = PinnedRoslynCandidateInputs.DecodeUtf8Source(bytes);
        return Microsoft.CodeAnalysis.Text.SourceText.From(bytes, bytes.Length, Encoding.UTF8, parsed.ChecksumAlgorithm);
    }
    private static string Full(string root, string path) => Path.GetFullPath(path, root);
    private static byte[] ReadPinned(string path, string sha, int max)
    {
        if (!ShaValid(sha)) throw new InvalidDataException("Invalid manifest pin.");
        byte[] bytes = ReadBounded(path, max);
        if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(sha))) throw new InvalidDataException("Manifest SHA-256 mismatch.");
        return bytes;
    }
    private static byte[] ReadBounded(string path, int max)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = stream.Length;
        if (length < 0 || length > max) throw new InvalidDataException("Input exceeds byte bound.");
        byte[] bytes = new byte[(int)length];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1 || stream.Length != length)
            throw new IOException("Input changed while reading.");
        return bytes;
    }
    private static string HashFile(string path) => Sha(ReadBounded(path, 2 * 1024 * 1024));
    private static void WriteNew(string path, byte[] bytes)
    {
        using var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 65536, FileOptions.WriteThrough);
        stream.Write(bytes); stream.Flush(flushToDisk: true);
    }
    private static void PublishNoOverwrite(string finalPath, byte[] bytes)
    {
        string temporaryPath = finalPath + ".tmp-" + Guid.NewGuid().ToString("N");
        WriteNew(temporaryPath, bytes);
        File.Move(temporaryPath, finalPath, overwrite: false);
    }
    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static bool ShaValid(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
}
