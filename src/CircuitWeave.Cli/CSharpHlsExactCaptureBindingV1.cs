using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;

namespace CircuitWeave.Cli;

internal static partial class CSharpHlsExactCaptureBindingV1
{
    // ExactEvaluationV1 applies these limits to both sidecar versions.
    private const int MaximumEvaluationInputs = 20_000;
    private const int MaximumEvaluationInputBytes = 128 * 1024 * 1024;
    private const int MaximumContractBytes = 2 * 1024 * 1024;
    private const string EvaluationSchema = "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v1";
    private const string EvaluationSchemaWithGeneratorInputs = "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation/v2";
    private const string GeneratorLineageSchema = "hardwarebridge.csharp-hls-generator-lineage/v1";
    private const string BindingSchema = "circuitweave.csharp-hls-exact-capture-binding/v1";
    private const string CandidateContractVersion = "1.0.0-rc.1";
    private const string CandidateContractOwner = "HardwareBridge";
    private const string CandidateApprovalStatus = "pending-owner-review";
    private static readonly JsonSerializerOptions StrictJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 64
    };

    private sealed record EvaluationDocument(string SchemaVersion, ContractPin Contract,
        EvaluatorPin Evaluator, IReadOnlyList<EvaluationInput> Inputs, EvaluationGraph Graph,
        string Disposition, IReadOnlyList<string> UnknownDependencies, JsonElement Limits);
    private sealed record ContractPin(string Version, string Path, string Sha256, string Owner,
        string ApprovalStatus, string ManifestPath, string ManifestSha256);
    private sealed record PinManifest(string Schema, string ContractVersion, string Owner,
        string ApprovalStatus, string ContractPath, string ContractSha256, string RootProject,
        string SdkDirectory, IReadOnlyDictionary<string, string> GlobalProperties,
        IReadOnlyList<PinRow> Pins);
    private sealed record PinRow(string Path, long ByteLength, string Sha256);
    private sealed record EvaluatorPin(string SdkDirectory, string SdkVersion,
        IReadOnlyList<SdkFile> SdkFiles, LoadedAssembly LoadedMicrosoftBuild,
        IReadOnlyDictionary<string, string> GlobalProperties);
    private sealed record SdkFile(string Path, string Sha256, long ByteLength);
    private sealed record LoadedAssembly(string Path, string Sha256, bool MatchesPinnedSdkBytes);
    internal sealed record EvaluationInput(string Path, string LogicalPath, string Kind, int Order,
        long ByteLength, string Sha256, string ArtifactPath);
    private sealed record EvaluationGraph(string RootNodeId, IReadOnlyList<EvaluationNode> Nodes,
        IReadOnlyList<EvaluationEdge> Edges);
    private sealed record EvaluationNode(string Id, string ProjectInputId,
        IReadOnlyDictionary<string, string> GlobalProperties, string TargetFramework,
        string Configuration, string DefineConstants, string CompileItemsMode,
        IReadOnlyList<CompileItem> CompileItems, IReadOnlyList<JsonElement> References,
        JsonElement GeneratorLineage, IReadOnlyList<JsonElement> PackageIdentities,
        string? AssetsInputId, IReadOnlyList<EvaluatedProjectReference> ProjectReferences,
        IReadOnlyList<EvaluatedImport> OrderedImports, IReadOnlyList<JsonElement> UpdateProvenance);
    private sealed record CompileItem(string Path, string Sha256, long ByteLength, int Order);
    private sealed record EvaluatedProjectReference(string Include, string Path, int Order,
        IReadOnlyDictionary<string, string> EvaluatedMetadata);
    private sealed record EvaluatedImport(int Order, string Path, string Owner, string Condition);
    private sealed record EvaluationEdge(string Kind, string FromNodeId, string ToNodeId,
        string Include, int Order, JsonElement EvaluatedMetadata);

    private static int RefuseGenerator(string? message)
    {
        Console.Error.WriteLine(JsonSerializer.Serialize(new
        {
            status = "Refused", code = "CWHLS1017",
            message = message ?? "Invalid generator trust inputs."
        }));
        return 2;
    }

    public static int Run(string[] args)
    {
        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
            {
                if (i + 1 >= args.Length || args[i] is not ("--evaluation" or "--evaluation-sha256" or
                    "--contract" or "--contract-sha256" or "--evidence-root" or
                    "--contract-manifest" or "--contract-manifest-sha256" or
                    "--capture" or "--capture-sha256" or "--context" or "--context-sha256" or
                    "--request" or "--request-sha256" or "--output" or
                    "--generator-attestation-public-key" or "--generator-attestation-public-key-sha256" or
                    "--generator-attestation-key-id" or "--generator-request-pins" or
                    "--generator-request-pins-sha256" or "--sdk-import-closure" or
                    "--sdk-import-closure-sha256" or "--sdk-input-manifest" or "--sdk-input-manifest-sha256" or
                    "--sdk-build-run-id" or "--evaluation-csc-binding" or "--evaluation-csc-binding-sha256" or
                    "--compiler-witness-key-sha256" or "--exact-evaluation-index" or "--exact-evaluation-index-sha256") &&
                    !ExecutionOptions.Contains(args[i], StringComparer.Ordinal) &&
                    !ScopeOptions.Contains(args[i], StringComparer.Ordinal) || !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown, duplicated or valueless exact-capture-bind option.");
            }
            foreach (string required in new[] { "--evaluation", "--evaluation-sha256", "--contract", "--contract-sha256", "--evidence-root",
                "--contract-manifest", "--contract-manifest-sha256",
                "--capture", "--capture-sha256",
                "--context", "--context-sha256", "--request", "--request-sha256", "--output" })
                if (!options.ContainsKey(required)) throw new ArgumentException("Missing option " + required + ".");
            string[] closureOptions = ["--sdk-import-closure", "--sdk-import-closure-sha256",
                "--sdk-input-manifest", "--sdk-input-manifest-sha256", "--sdk-build-run-id"];
            bool closurePathSupplied = closureOptions.Any(options.ContainsKey);
            bool exactIndex = options.ContainsKey("--exact-evaluation-index");
            bool cscBinding = options.ContainsKey("--evaluation-csc-binding");
            bool execution = ExecutionOptions.Any(options.ContainsKey);
            if (options.ContainsKey("--compiler-witness-key-sha256") && !ScopeOptions.All(options.ContainsKey))
                throw new ArgumentException("Compiler witness requires scoped execution.");
            if (ScopeOptions.Any(options.ContainsKey) && (!execution || !ScopeOptions.All(options.ContainsKey)))
                throw new ArgumentException("Scoped review requires all host scope pins and the complete observer bundle.");
            if (execution && (!cscBinding || !ExecutionOptions.All(options.ContainsKey)))
                throw new ArgumentException("Execution review requires a pinned Csc binding and all observer inputs.");
            if (cscBinding != options.ContainsKey("--evaluation-csc-binding-sha256") || cscBinding && !closurePathSupplied)
                throw new ArgumentException("Evaluation/Csc binding requires a digest and the complete graph option group.");
            if (closurePathSupplied && !closureOptions.All(options.ContainsKey))
                throw new ArgumentException("Expected the pinned HB graph, SDK input manifest and independent build run ID.");
            if (exactIndex != options.ContainsKey("--exact-evaluation-index-sha256") || exactIndex && !closurePathSupplied)
                throw new ArgumentException("Exact evaluation index requires a digest and the complete graph option group.");
            if (!CSharpHlsGeneratorAttestationTrustReaderV1.TryRead(options, out CSharpHlsGeneratorAttestationTrustV1? generatorTrust, out string? trustError))
                return RefuseGenerator(trustError);

            byte[] evaluationBytes = ReadPinned(options["--evaluation"], options["--evaluation-sha256"], 64 * 1024 * 1024, "evaluation sidecar");
            byte[] contractBytes = ReadPinned(options["--contract"], options["--contract-sha256"],
                MaximumContractBytes, "capture contract");
            byte[] contractManifestBytes = ReadPinned(options["--contract-manifest"],
                options["--contract-manifest-sha256"], MaximumContractBytes, "contract pin manifest");
            byte[] captureBytes = ReadPinned(options["--capture"], options["--capture-sha256"],
                CSharpHlsRequestReaderV2.MaxRequestBytes, "capture");
            byte[] contextBytes = ReadPinned(options["--context"], options["--context-sha256"],
                CSharpHlsSemanticRequestFactoryV1.MaxSemanticContextBytes, "semantic context");
            byte[] requestBytes = ReadPinned(options["--request"], options["--request-sha256"],
                CSharpHlsRequestReaderV2.MaxRequestBytes, "canonical request");

            RejectDuplicateProperties(evaluationBytes);
            EvaluationDocument evaluation = JsonSerializer.Deserialize<EvaluationDocument>(evaluationBytes, StrictJson)
                ?? throw new InvalidDataException("Evaluation sidecar is empty.");
            RejectDuplicateProperties(contractManifestBytes);
            PinManifest pinManifest = JsonSerializer.Deserialize<PinManifest>(contractManifestBytes, StrictJson)
                ?? throw new InvalidDataException("Contract pin manifest is empty.");
            ValidateEvaluation(evaluation, pinManifest, contractBytes, options["--contract-sha256"], contractManifestBytes,
                options["--contract-manifest-sha256"], options["--contract"], options["--contract-manifest"],
                options["--evidence-root"]);
            bool reportedComplete;
            if (closurePathSupplied)
            {
                byte[] closureBytes = ReadPinned(options["--sdk-import-closure"],
                    options["--sdk-import-closure-sha256"], 64 * 1024 * 1024, "SDK import closure");
                byte[] sdkManifest = ReadPinned(options["--sdk-input-manifest"], options["--sdk-input-manifest-sha256"],
                    2 * 1024 * 1024, "SDK input inventory");
                CSharpHlsSdkImportClosureV1Reader.Result closure = CSharpHlsSdkImportClosureV1Reader.Read(closureBytes, options["--sdk-import-closure-sha256"],
                    sdkManifest, options["--sdk-input-manifest-sha256"], options["--sdk-build-run-id"],
                    JsonSerializer.SerializeToElement(evaluation, StrictJson));
                IReadOnlyList<string> gaps = closure.RemainingEvidence;
                if (exactIndex)
                {
                    byte[] index = ReadPinned(options["--exact-evaluation-index"], options["--exact-evaluation-index-sha256"],
                        CSharpHlsExactEvaluationIndexV2.MaximumBytes, "exact evaluation index");
                    gaps = CSharpHlsExactEvaluationIndexV2.ReadDiagnostic(index, closureBytes,
                        options["--sdk-build-run-id"], closure.ManifestSha256);
                }
                if (cscBinding)
                {
                    byte[] report = ReadPinned(options["--evaluation-csc-binding"], options["--evaluation-csc-binding-sha256"],
                        1024 * 1024, "evaluation/Csc binding");
                    CSharpHlsRequestResultV2 parsed = CSharpHlsRequestReaderV2.Read(requestBytes, options["--request-sha256"]);
                    if (parsed.Code == "CWHLS1017") return RefuseGenerator(parsed.Message);
                    if (parsed.Status != "Ready" || parsed.Request is null)
                        throw new InvalidDataException(parsed.Code + ": " + parsed.Message);
                    CSharpHlsSdkImportClosureV1Reader.CorrelateCsc(report, closureBytes, requestBytes, parsed.Request,
                        options["--sdk-build-run-id"], options["--capture-sha256"].ToLowerInvariant(),
                        options["--request-sha256"].ToLowerInvariant(), closure.ManifestSha256);
                    // The diagnostic closure refusal below must not hide missing
                    // generator observations or unbound independently pinned inputs.
                    if (CSharpHlsGeneratorAttestationVerifierV1.HasUnconfirmedWithPinnedRequests(
                        parsed.Request.Snapshot, generatorTrust, generatorTrust?.PinnedSandboxRequests ??
                            new Dictionary<string, ReadOnlyMemory<byte>>(StringComparer.OrdinalIgnoreCase),
                        parsed.Request.Configuration))
                        return RefuseGenerator("Generator observations, signatures or request inventory differ from the captured graph.");
                    if (execution) ReviewExecution(options, report, closureBytes, parsed.SnapshotDigest, parsed.Request.Snapshot);
                }
                // Review can correlate target-time inputs even for an incomplete SDK graph.
                // Keep the independent admission check before any output.
                reportedComplete = ValidateAdmissionScope(evaluation);
                // All signed statement versions explicitly assert NotAdmitted
                // and an incomplete closure. Review can never authorize output.
                if (execution && closure.SdkClosureComplete)
                    throw new InvalidDataException("Observer statement contradicts a complete SDK closure.");
                if (reportedComplete != closure.SdkClosureComplete)
                    throw new InvalidDataException("Evaluation and pinned graph disagree on SDK closure completeness.");
                if (!closure.SdkClosureComplete)
                    throw new InvalidDataException((options.ContainsKey("--observer-attempt-id")
                        ? "Observer signature, invocation scope and interval correlated. Authority not established. "
                        : execution ? "Observer signature and interval correlated. Authority not established. " : "") +
                        "DiagnosticOnly sdkClosureComplete=false. Missing " +
                        string.Join(", ", gaps));
            }
            else reportedComplete = ValidateAdmissionScope(evaluation);
            if (reportedComplete && !closurePathSupplied)
                throw new InvalidDataException("A sidecar cannot establish SDK completeness without an independently pinned import graph.");
            if (!reportedComplete)
                throw new InvalidDataException("Exact capture binding requires a complete SDK/import closure; evaluator reports sdkClosureComplete=false.");

            CSharpHlsSemanticRequestContextV1 context = ReadContext(contextBytes);
            CSharpHlsSemanticRequestFactoryResultV1 generated = CSharpHlsSemanticRequestFactoryV1.Create(
                captureBytes, options["--capture-sha256"], context, generatorTrust);
            if (generated.Status != "Ready" || generated.RequestBytes is null)
            {
                Console.Error.WriteLine(JsonSerializer.Serialize(new
                    { status = "Refused", code = generated.Code, message = generated.Message }));
                return 2;
            }
            // ReadPinned already authenticated the exact request buffer.
            if (!generated.RequestBytes.AsSpan().SequenceEqual(requestBytes))
                throw new InvalidDataException("Supplied request does not match the canonical request generated from the pinned capture and typed context.");
            CSharpHlsRequestResultV2 inspected = CSharpHlsRequestReaderV2.Read(requestBytes, options["--request-sha256"]);
            if (inspected.Code == "CWHLS1017") return RefuseGenerator(inspected.Message);
            if (inspected.Status != "Ready" || inspected.Request is null)
                throw new InvalidDataException(inspected.Code + ": " + inspected.Message);
            ValidateCaptureCrosswalk(evaluation, captureBytes, options["--capture-sha256"], options["--evidence-root"]);

            byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = BindingSchema,
                status = "CandidateOnly",
                admission = "NotEstablished",
                evaluationSha256 = options["--evaluation-sha256"].ToLowerInvariant(),
                contractBytesSha256 = options["--contract-sha256"].ToLowerInvariant(),
                contractPinManifestSha256 = options["--contract-manifest-sha256"].ToLowerInvariant(),
                captureSha256 = options["--capture-sha256"].ToLowerInvariant(),
                semanticContextSha256 = options["--context-sha256"].ToLowerInvariant(),
                canonicalRequestSha256 = options["--request-sha256"].ToLowerInvariant(),
                contract = new { evaluation.Contract.Version, evaluation.Contract.Sha256, evaluation.Contract.Owner,
                    evaluation.Contract.ApprovalStatus },
                rootNodeId = evaluation.Graph.RootNodeId,
                graphNodeCount = evaluation.Graph.Nodes.Count,
                graphEdgeCount = evaluation.Graph.Edges.Count,
                captureSchemaVersion = JsonDocument.Parse(captureBytes).RootElement.GetProperty("schemaVersion").GetString(),
                requestSchemaVersion = inspected.Request.SchemaVersion
            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false });
            WriteNewFile(options["--output"], manifest);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "CandidateOnly", code = "CWHLS3010", admission = "NotEstablished",
                bindingSha256 = CSharpHlsSemanticRequestFactoryV1.Sha256(manifest), output = Path.GetFullPath(options["--output"])
            }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            ArgumentException or JsonException or CryptographicException or FormatException or OverflowException or
            InvalidOperationException or NullReferenceException or KeyNotFoundException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS3011", message = ex.Message }));
            return 2;
        }
    }

    private static void ValidateEvaluation(EvaluationDocument evaluation, PinManifest pinManifest,
        byte[] contractBytes, string contractSha256,
        byte[] contractManifestBytes, string contractManifestSha256, string contractPath,
        string contractManifestPath, string evidenceRoot)
    {
        if (evaluation.SchemaVersion is not (EvaluationSchema or EvaluationSchemaWithGeneratorInputs) ||
            evaluation.Disposition != "CandidateOnly" ||
            evaluation.Contract is null || string.IsNullOrWhiteSpace(evaluation.Contract.Version) ||
            !IsDigest(evaluation.Contract.Sha256) || string.IsNullOrWhiteSpace(evaluation.Contract.Owner) ||
            string.IsNullOrWhiteSpace(evaluation.Contract.ApprovalStatus) || evaluation.Evaluator is null ||
            evaluation.Inputs is null || evaluation.Graph is null || evaluation.Graph.Nodes is null ||
            evaluation.Graph.Edges is null || evaluation.UnknownDependencies is null)
            throw new InvalidDataException("Evaluation sidecar is unsupported, incomplete, or reports an unknown dependency.");
        if (!DigestMatches(contractBytes, contractSha256) || evaluation.Contract.Sha256 != contractSha256 ||
            evaluation.Contract.Version != CandidateContractVersion || evaluation.Contract.Owner != CandidateContractOwner ||
            evaluation.Contract.ApprovalStatus != CandidateApprovalStatus ||
            evaluation.Contract.ManifestSha256 != contractManifestSha256 ||
            !DigestMatches(contractManifestBytes, contractManifestSha256))
            throw new InvalidDataException("Sidecar contract identity does not match the externally pinned contract bytes.");
        if (evaluation.Inputs.Count is < 1 or > MaximumEvaluationInputs ||
            evaluation.Evaluator.SdkFiles is not { Count: > 0 and <= MaximumEvaluationInputs } ||
            string.IsNullOrWhiteSpace(evaluation.Evaluator.SdkVersion) ||
            !Path.IsPathFullyQualified(evaluation.Evaluator.SdkDirectory) ||
            evaluation.Evaluator.GlobalProperties is null || evaluation.Evaluator.LoadedMicrosoftBuild is null ||
            evaluation.Evaluator.LoadedMicrosoftBuild.MatchesPinnedSdkBytes != true ||
            evaluation.Graph.Nodes.Count == 0 ||
            evaluation.Graph.Nodes.Count > 256 || evaluation.Graph.Edges.Count > 4096 ||
            evaluation.Graph.Nodes.Any(node => node is null || node.CompileItems is null || node.References is null ||
                node.GeneratorLineage.ValueKind == JsonValueKind.Undefined || node.PackageIdentities is null || node.ProjectReferences is null ||
                node.OrderedImports is null || node.UpdateProvenance is null || node.GlobalProperties is null ||
                node.ProjectReferences.Any(reference => reference is null) ||
                node.OrderedImports.Any(import => import is null)) ||
            evaluation.Inputs.Any(input => input is null) || evaluation.Evaluator.SdkFiles.Any(input => input is null) ||
            evaluation.Graph.Nodes.Any(node => node is null) ||
            evaluation.Graph.Nodes.Select(node => node.Id).Distinct(StringComparer.OrdinalIgnoreCase).Count() != evaluation.Graph.Nodes.Count ||
            evaluation.Inputs.Select(input => input.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != evaluation.Inputs.Count)
            throw new InvalidDataException("Evaluation sidecar has empty or ambiguous SDK, input, or graph identity.");
        ValidatePinManifest(evaluation, pinManifest, contractSha256, contractPath, contractManifestPath);
        // The externally pinned manifest authenticates the inventory. Do not
        // accept a self-reported SDK list that omits or duplicates inventory rows.
        StringComparer sdkComparer = OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        Dictionary<string, (long Length, string Sha256)> sdkInventory = new(sdkComparer);
        foreach (SdkFile sdk in evaluation.Evaluator.SdkFiles)
        {
            if (sdk is null || !IsDigest(sdk.Sha256) ||
                sdk.ByteLength < 1 || !sdkInventory.TryAdd(sdk.Path, (sdk.ByteLength, sdk.Sha256)))
                throw new InvalidDataException("SDK inventory contains an invalid or duplicate identity.");
        }
        EvaluationInput[] sdkInputs = evaluation.Inputs.Where(input => input.Kind == "evaluator-sdk").ToArray();
        if (sdkInputs.Length != sdkInventory.Count || sdkInputs.Any(input =>
            !sdkInventory.TryGetValue(input.Path, out (long Length, string Sha256) pin) ||
            pin != (input.ByteLength, input.Sha256)))
            throw new InvalidDataException("SDK inventory does not exactly match the externally pinned input manifest.");
        // ValidatePinManifest checks invocation globals. The node has the additional
        // MSBuild-owned IsGraphBuild property, checked in ValidateCaptureCrosswalk.
        int ordinal = 0;
        HashSet<string> artifacts = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (evaluation.Inputs.Where(input => input.Kind == "normative-contract").ToArray() is not [var normative] ||
            normative.Path != evaluation.Contract.Path || normative.Sha256 != contractSha256 ||
            normative.ByteLength != contractBytes.LongLength)
            throw new InvalidDataException("Expected one exact normative contract input.");
        foreach (EvaluationInput input in evaluation.Inputs)
        {
            if (input is null || !IsDigest(input.Sha256) || input.ByteLength < 0 || input.Order != ordinal++ ||
                string.IsNullOrWhiteSpace(input.Path) || string.IsNullOrWhiteSpace(input.LogicalPath) ||
                input.Kind is not ("normative-contract" or "evaluator-sdk" or "evaluator-loaded-msbuild" or
                    "project" or "msbuild-import" or "compile-source" or "metadata-reference" or "analyzer" or
                    "project-assets" or "generator-input") ||
                string.IsNullOrWhiteSpace(input.ArtifactPath))
                throw new InvalidDataException("Evaluation sidecar contains an unpinned input row.");
            string name = Path.GetFileName(input.ArtifactPath);
            if (name.Length == 0 || name.Contains(':') || name.Contains('\\') || name.EndsWith('.') ||
                name.EndsWith(' ') || input.ArtifactPath != "inputs/" + name || !artifacts.Add(name))
                throw new InvalidDataException("Ambiguous exact input artifact path.");
            using FileStream stream = new FileStream(ResolveEvidencePath(evidenceRoot, input.ArtifactPath),
                FileMode.Open, FileAccess.Read, FileShare.Read, 65536, FileOptions.SequentialScan);
            if (input.ByteLength > MaximumEvaluationInputBytes || input.ByteLength == 0 && input.Kind != "generator-input" ||
                stream.Length != input.ByteLength ||
                !CryptographicOperations.FixedTimeEquals(SHA256.HashData(stream), Convert.FromHexString(input.Sha256)) ||
                stream.Position != input.ByteLength || stream.ReadByte() != -1)
                throw new InvalidDataException("An evaluation dependency differs from its declared byte length or SHA-256: " + input.LogicalPath);
        }
        Dictionary<string, EvaluationInput> inputsByPath = evaluation.Inputs.ToDictionary(input => input.Path, StringComparer.Ordinal);
        foreach (SdkFile sdkFile in evaluation.Evaluator.SdkFiles)
            if (!inputsByPath.TryGetValue(sdkFile.Path, out EvaluationInput? sdkInput) || sdkInput.Kind != "evaluator-sdk" ||
                sdkInput.ByteLength != sdkFile.ByteLength || sdkInput.Sha256 != sdkFile.Sha256)
                throw new InvalidDataException("Evaluator SDK file is absent from the pinned input inventory.");
        if (!evaluation.Inputs.Any(input => input.Path == evaluation.Evaluator.LoadedMicrosoftBuild.Path &&
            input.Kind == "evaluator-loaded-msbuild" && input.Sha256 == evaluation.Evaluator.LoadedMicrosoftBuild.Sha256))
            throw new InvalidDataException("Loaded Microsoft.Build assembly is absent from the pinned input inventory.");
        if (!evaluation.Evaluator.SdkFiles.Any(file => Path.GetFileName(file.Path) == "Microsoft.Build.dll" &&
            file.Sha256 == evaluation.Evaluator.LoadedMicrosoftBuild.Sha256))
            throw new InvalidDataException("Loaded Microsoft.Build assembly does not match the pinned SDK file bytes.");
        ValidateUnsupportedPackageInputs(evaluation, evidenceRoot);
        HashSet<string> usedSources = new HashSet<string>(StringComparer.Ordinal);
        foreach (EvaluationNode node in evaluation.Graph.Nodes)
        {
            int order = 0;
            HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (CompileItem? item in node.CompileItems)
            {
                if (item is null || item.Order != order++ || !seen.Add(item.Path) ||
                    !inputsByPath.TryGetValue(item.Path, out EvaluationInput? source) || source.Kind != "compile-source" ||
                    source.ByteLength != item.ByteLength || source.Sha256 != item.Sha256)
                    throw new InvalidDataException("Compile order, role or bytes differ from the exact input inventory.");
                usedSources.Add(item.Path);
            }
        }
        if (evaluation.Inputs.Any(input => input.Kind == "compile-source" && !usedSources.Contains(input.Path)))
            throw new InvalidDataException("Unused compile-source input in the exact evaluation.");
        if (evaluation.Graph.Nodes.Any(node => node is null || string.IsNullOrWhiteSpace(node.Id) ||
            string.IsNullOrWhiteSpace(node.ProjectInputId) || string.IsNullOrWhiteSpace(node.TargetFramework) ||
            string.IsNullOrWhiteSpace(node.Configuration) || node.DefineConstants is null ||
            string.IsNullOrWhiteSpace(node.CompileItemsMode) || node.CompileItems is null || node.References is null ||
            node.GeneratorLineage.ValueKind == JsonValueKind.Undefined || node.PackageIdentities is null || node.ProjectReferences is null ||
                node.OrderedImports is null || node.UpdateProvenance is null))
            throw new InvalidDataException("Evaluation graph node is missing compiler, package, or generator lineage fields.");
        HashSet<string> nodeIds = evaluation.Graph.Nodes.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        if (!nodeIds.Contains(evaluation.Graph.RootNodeId) || evaluation.Graph.Nodes.Any(node =>
            !evaluation.Inputs.Any(input => input.Kind == "project" && input.Path == node.ProjectInputId) ||
            node.AssetsInputId is not null && !evaluation.Inputs.Any(input => input.Path == node.AssetsInputId)))
            throw new InvalidDataException("Evaluation graph root or project/assets input binding is unresolved.");
        if (evaluation.Graph.Edges.Any(edge => edge is null))
            throw new InvalidDataException("Evaluation graph contains a null edge.");
        foreach (EvaluationEdge edge in evaluation.Graph.Edges)
        {
            if (edge is null || edge.Kind != "ProjectReference" || string.IsNullOrWhiteSpace(edge.FromNodeId) ||
                string.IsNullOrWhiteSpace(edge.ToNodeId) || !nodeIds.Contains(edge.FromNodeId) ||
                edge.Order < 0 || string.IsNullOrWhiteSpace(edge.Include) ||
                edge.EvaluatedMetadata.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Evaluated edge lacks ordered metadata.");
            if (!nodeIds.Contains(edge.ToNodeId))
                throw new InvalidDataException("Evaluated project edge points to an unknown node.");
        }
        // Every non-root must be reachable by project references. Reject cycles
        // before traversing generator or imported-project evidence.
        ILookup<string, string> successors = evaluation.Graph.Edges.ToLookup(e => e.FromNodeId, e => e.ToNodeId, StringComparer.Ordinal);
        HashSet<string> active = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
        void Visit(string id)
        {
            if (visited.Contains(id)) return;
            if (!active.Add(id)) throw new InvalidDataException("Cyclic evaluated project graph.");
            foreach (string child in successors[id]) Visit(child);
            active.Remove(id);
            visited.Add(id);
        }
        Visit(evaluation.Graph.RootNodeId);
        if (visited.Count != nodeIds.Count)
            throw new InvalidDataException("Unreachable node in the evaluated project graph.");
    }

    private static bool ValidateAdmissionScope(EvaluationDocument evaluation)
    {
        if (evaluation.UnknownDependencies.Count != 0)
            throw new InvalidDataException("Evaluation sidecar reports an unknown dependency.");
        JsonElement limits = evaluation.Limits;
        if (limits.ValueKind != JsonValueKind.Object || limits.EnumerateObject().Count() != 9 ||
            !limits.TryGetProperty("arbitraryTargetsExecuted", out JsonElement arbitraryTargetsExecuted) ||
            arbitraryTargetsExecuted.ValueKind != JsonValueKind.False ||
            !limits.TryGetProperty("arbitraryTasksExecuted", out JsonElement arbitraryTasksExecuted) ||
            arbitraryTasksExecuted.ValueKind != JsonValueKind.False ||
            !limits.TryGetProperty("evaluationOnly", out JsonElement evaluationOnly) ||
            evaluationOnly.ValueKind != JsonValueKind.True ||
            !limits.TryGetProperty("packageAssetsSupported", out JsonElement packageAssetsSupported) ||
            packageAssetsSupported.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            !limits.TryGetProperty("updateProbeSupported", out JsonElement updateProbeSupported) ||
            updateProbeSupported.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            !limits.TryGetProperty("sdkClosureComplete", out JsonElement sdkClosureComplete) ||
            sdkClosureComplete.ValueKind is not (JsonValueKind.True or JsonValueKind.False) ||
            !limits.TryGetProperty("projectGraphMode", out JsonElement projectGraphMode) ||
            projectGraphMode.ValueKind != JsonValueKind.String ||
            projectGraphMode.GetString() != "unconditional-literal-projectreferences" ||
            !limits.TryGetProperty("updateEvidence", out JsonElement updateEvidence) ||
            updateEvidence.ValueKind != JsonValueKind.String || updateEvidence.GetString() != "EvidenceUnavailable" ||
            !limits.TryGetProperty("packageAssetsEvidence", out JsonElement packageAssetsEvidence) ||
            packageAssetsEvidence.ValueKind != JsonValueKind.String || packageAssetsEvidence.GetString() != "EvidenceUnavailable")
            throw new InvalidDataException("Evaluation capability limits are absent or malformed.");
        if (packageAssetsSupported.GetBoolean() == false && evaluation.Graph.Nodes.Any(node => node.PackageIdentities.Count != 0) ||
            updateProbeSupported.GetBoolean() == false && evaluation.Graph.Nodes.Any(node => node.UpdateProvenance.Count != 0))
            throw new InvalidDataException("Evaluation reports unsupported package or Update coverage required by this graph.");
        if (evaluation.Graph.Nodes.Any(node => node.UpdateProvenance.Any(update =>
            update.ValueKind != JsonValueKind.Object ||
            update.TryGetProperty("status", out JsonElement status) && status.ValueKind == JsonValueKind.String &&
                status.GetString() == "EvidenceUnavailable")))
            throw new InvalidDataException("An evaluated Update lacks complete probe evidence.");
        if (evaluation.Graph.Nodes.Any(node => node.PackageIdentities.Count != 0 || node.UpdateProvenance.Count != 0))
            throw new InvalidDataException("Package identities and Update probes are outside this verifier's implemented scope.");
        if (evaluation.SchemaVersion == EvaluationSchema && evaluation.Graph.Nodes.Any(node =>
            node.GeneratorLineage.ValueKind != JsonValueKind.Array || node.GeneratorLineage.GetArrayLength() != 0))
            throw new InvalidDataException("Legacy v1 evaluation supports only an empty generatorLineage array.");
        if (evaluation.SchemaVersion == EvaluationSchemaWithGeneratorInputs && evaluation.Inputs.Any(input =>
            input.Kind == "generator-input" && string.IsNullOrWhiteSpace(input.ArtifactPath)))
            throw new InvalidDataException("Generator input identity is missing its evidence-pack bytes.");
        return sdkClosureComplete.ValueKind == JsonValueKind.True;
    }

    private static bool CanonicalInputPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && !path.Any(char.IsControl) &&
        Path.IsPathFullyQualified(path) && Path.GetFullPath(path) == path;

    private static void ValidatePinManifest(EvaluationDocument evaluation, PinManifest manifest,
        string contractSha256, string externalContractPath, string externalManifestPath)
    {
        if (manifest.Schema != "hybridcpu.hardwarebridge.csharp-hls-exact-evaluation-contract/v1" ||
            manifest.ContractVersion != CandidateContractVersion || manifest.Owner != CandidateContractOwner ||
            manifest.ApprovalStatus != CandidateApprovalStatus || manifest.ContractSha256 != contractSha256 ||
            manifest.GlobalProperties is null || manifest.Pins is null || manifest.Pins.Count is < 1 or > MaximumEvaluationInputs ||
            !CanonicalInputPath(manifest.ContractPath) || !CanonicalInputPath(manifest.RootProject) ||
            !CanonicalInputPath(manifest.SdkDirectory))
            throw new InvalidDataException("External contract pin manifest has an unsupported identity or is incomplete.");
        if (!PathsEqual(manifest.ContractPath, externalContractPath) ||
            !PathsEqual(manifest.ContractPath, evaluation.Contract.Path) ||
            !PathsEqual(externalManifestPath, evaluation.Contract.ManifestPath))
            throw new InvalidDataException("Contract path differs from the sidecar identity.");
        EvaluationNode root = evaluation.Graph.Nodes.Single(node => node.Id == evaluation.Graph.RootNodeId);
        if (!PathsEqual(manifest.RootProject, root.ProjectInputId))
            throw new InvalidDataException("External pin manifest root project differs from the evaluated graph.");
        if (!PathsEqual(manifest.SdkDirectory, evaluation.Evaluator.SdkDirectory) ||
            !DictionaryEqual(manifest.GlobalProperties, evaluation.Evaluator.GlobalProperties))
            throw new InvalidDataException("External pin manifest globals differ from the evaluation invocation.");
        foreach (SdkFile sdkFile in evaluation.Evaluator.SdkFiles)
            if (!CanonicalInputPath(sdkFile.Path) || !IsUnder(manifest.SdkDirectory, sdkFile.Path))
                throw new InvalidDataException("A pinned SDK file falls outside the declared SDK directory.");
        Dictionary<string, (long ByteLength, string Sha256)> evaluatedPins = new(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (EvaluationInput input in evaluation.Inputs)
            if (!CanonicalInputPath(input.Path) ||
                !evaluatedPins.TryAdd(input.Path, (input.ByteLength, input.Sha256)))
                throw new InvalidDataException("Evaluation sidecar contains a duplicate or non-absolute pinned input path.");
        Dictionary<string, (long ByteLength, string Sha256)> manifestPins = new(
            OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        // Enforce the import-closure aggregate budget before reading evidence files.
        long remaining = CSharpHlsSdkImportClosureV1Reader.MaximumInventoryBytes;
        foreach (PinRow pin in manifest.Pins)
        {
            if (pin is null || !CanonicalInputPath(pin.Path) || pin.ByteLength is < 0 or > MaximumEvaluationInputBytes ||
                pin.ByteLength > remaining || !IsDigest(pin.Sha256) ||
                !manifestPins.TryAdd(pin.Path, (pin.ByteLength, pin.Sha256)))
                throw new InvalidDataException("External pin manifest contains an invalid pin or exceeds the inventory budget.");
            remaining -= pin.ByteLength;
        }
        if (evaluatedPins.Count != manifestPins.Count || evaluatedPins.Any(pin =>
            !manifestPins.TryGetValue(pin.Key, out (long ByteLength, string Sha256) value) || value != pin.Value))
            throw new InvalidDataException("Evaluation input closure does not exactly match the externally pinned contract manifest.");
    }

    private static bool DictionaryEqual(IReadOnlyDictionary<string, string> left,
        IReadOnlyDictionary<string, string> right) => left.Count == right.Count && left.All(pair =>
        right.TryGetValue(pair.Key, out string? value) && value == pair.Value);

    private static bool IsUnder(string root, string path)
    {
        string normalizedRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(root));
        string normalizedPath = Path.GetFullPath(path);
        StringComparison comparison = OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
        return normalizedPath.StartsWith(normalizedRoot + Path.DirectorySeparatorChar, comparison);
    }

    private static bool IsPortableArtifactPath(string? path) =>
        !string.IsNullOrWhiteSpace(path) && !path.Contains('\\') && !path.Contains(':') &&
        !path.Any(char.IsControl) && path.Split('/').All(part =>
            part.Length != 0 && !part.EndsWith('.') && !part.EndsWith(' '));

    private static string ResolveEvidencePath(string evidenceRoot, string relativePath)
    {
        if (!Path.IsPathFullyQualified(evidenceRoot) || Path.IsPathFullyQualified(relativePath))
            throw new InvalidDataException("Evidence pack root must be absolute and artifact paths must be relative.");
        string root = Path.GetFullPath(evidenceRoot);
        for (DirectoryInfo? directory = new DirectoryInfo(root); directory is not null; directory = directory.Parent)
            if (!directory.Exists || directory.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new InvalidDataException("Evidence pack root or ancestor is missing or linked.");
        string normalizedRelative = relativePath.Replace('\\', '/');
        if (!IsPortableArtifactPath(normalizedRelative))
            throw new InvalidDataException("Evidence artifact path is not a normalized relative path.");
        string resolved = Path.GetFullPath(Path.Combine(root, normalizedRelative.Replace('/', Path.DirectorySeparatorChar)));
        string prefix = root.EndsWith(Path.DirectorySeparatorChar) ? root : root + Path.DirectorySeparatorChar;
        if (!resolved.StartsWith(prefix, OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Evidence artifact path escapes the supplied evidence root.");
        string current = root;
        foreach (string part in normalizedRelative.Split('/'))
        {
            current = Path.Combine(current, part);
            if ((File.Exists(current) || Directory.Exists(current)) &&
                (File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Evidence artifact path traverses a linked file or directory.");
        }
        return resolved;
    }

    private static void ValidateUnsupportedPackageInputs(EvaluationDocument evaluation, string evidenceRoot)
    {
        foreach (EvaluationNode node in evaluation.Graph.Nodes)
        {
            if (node.AssetsInputId is null) continue;
            EvaluationInput assets = evaluation.Inputs.Single(input => input.Path == node.AssetsInputId);
            if (assets.Kind != "project-assets") throw new InvalidDataException("Wrong assets input role.");
            byte[] bytes = ReadPinned(ResolveEvidencePath(evidenceRoot, assets.ArtifactPath),
                assets.Sha256, 128 * 1024 * 1024, "project assets file");
            RejectDuplicateProperties(bytes);
            using JsonDocument document = JsonDocument.Parse(bytes);
            if (!document.RootElement.TryGetProperty("libraries", out JsonElement libraries) ||
                libraries.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Pinned ProjectAssetsFile has no libraries object.");
            bool hasResolvedPackages = libraries.EnumerateObject().Any(library =>
                library.Value.ValueKind == JsonValueKind.Object &&
                library.Value.TryGetProperty("type", out JsonElement type) &&
                type.ValueKind == JsonValueKind.String && type.GetString() == "package");
            if (hasResolvedPackages)
                throw new InvalidDataException("Resolved NuGet package identities and assets are outside this verifier's implemented scope.");
        }
    }

    private static void ValidateCaptureCrosswalk(EvaluationDocument evaluation, byte[] captureBytes,
        string captureSha256, string evidenceRoot)
    {
        CSharpHlsProjectCaptureResultV1 capture = JsonSerializer.Deserialize<CSharpHlsProjectCaptureResultV1>(captureBytes,
            new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, PropertyNameCaseInsensitive = false,
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, MaxDepth = 64 })
            ?? throw new InvalidDataException("Project capture is empty.");
        CSharpHlsProjectCaptureV1.ValidateBuildImportClosure(capture);
        if (capture.Snapshot is null || capture.SchemaVersion is not (CSharpHlsProjectCaptureV1.Schema or
            CSharpHlsProjectCaptureV1.SchemaWithHostAttestation or CSharpHlsProjectCaptureV1.SchemaWithCompilerProfile or
            CSharpHlsProjectCaptureV1.SchemaWithGraphRoot or CSharpHlsProjectCaptureV1.SchemaWithSdkRoslynFalseProfile or
            CSharpHlsProjectCaptureV1.SchemaWithProjectLanguageVersion or CSharpHlsProjectCaptureV1.SchemaWithProjectOutputType or
            CSharpHlsProjectCaptureV1.SchemaWithNuGetBuildEffects or CSharpHlsProjectCaptureV1.SchemaWithProjectEdgeMetadata or
            CSharpHlsProjectCaptureV1.SchemaWithFrameworkReferenceProfile or CSharpHlsProjectCaptureV1.SchemaWithIncomingGlobalProperties) ||
            capture.Status != "CapturedSdkEvaluatedCompileItems" || capture.Coverage != "ProjectEvaluated" ||
            capture.Snapshot.ProjectSha256 != capture.ProjectSha256)
            throw new InvalidDataException("Capture is not a supported evaluated project snapshot.");
        ValidateImportCrosswalk(evaluation, capture, captureBytes, captureSha256, evidenceRoot);
        EvaluationNode root = evaluation.Graph.Nodes.Single(node => node.Id == evaluation.Graph.RootNodeId);
        EvaluationInput rootProjectInput = evaluation.Inputs.Single(input => input.Path == root.ProjectInputId);
        Dictionary<string, string> expectedRootGlobals = new(evaluation.Evaluator.GlobalProperties,
            StringComparer.Ordinal);
        // MSBuild ProjectGraph adds this engine-owned global when it materializes ProjectInstance,
        // even though it is not part of the externally supplied globalProperties map.
        if (expectedRootGlobals.TryGetValue("IsGraphBuild", out string? isGraphBuild))
        {
            if (isGraphBuild != "true")
                throw new InvalidDataException("The pinned root IsGraphBuild value must be true for ProjectGraph evaluation.");
        }
        else
        {
            expectedRootGlobals.Add("IsGraphBuild", "true");
        }
        if (!DictionaryEqual(expectedRootGlobals, root.GlobalProperties))
            throw new InvalidDataException("Root node global properties do not exactly match the externally pinned evaluator globals.");
        if (!DigestMatches(captureBytes, captureSha256) || capture.ProjectSha256 != rootProjectInput.Sha256 ||
            capture.TargetFramework != root.TargetFramework || capture.Configuration != root.Configuration ||
            capture.Snapshot.TargetFramework != root.TargetFramework || capture.Snapshot.CompileItemMode != CoreCompileItemMode(root.CompileItemsMode) ||
            !capture.Snapshot.Defines.OrderBy(value => value, StringComparer.Ordinal)
                .SequenceEqual(ParseDefines(root.DefineConstants).OrderBy(value => value, StringComparer.Ordinal), StringComparer.Ordinal))
            throw new InvalidDataException("Evaluation root does not match capture project bytes, TFM, configuration, defines, or compile-item mode.");
        if (evaluation.Graph.Nodes.Count > 1 && capture.Snapshot.ProjectReferences is null)
            throw new InvalidDataException("Evaluation contains child nodes but capture contains no project graph crosswalk.");
        List<CaptureNodeFacts> capturedNodes = FlattenCapture(capture);
        if (capturedNodes.Count != evaluation.Graph.Nodes.Count)
            throw new InvalidDataException("Evaluated and captured project graph node counts differ.");
        if (evaluation.Graph.Nodes.Any(node => !Path.IsPathFullyQualified(node.ProjectInputId)))
            throw new InvalidDataException("Evaluated project identities must use canonical absolute paths.");
        HashSet<string> matchedProjectPaths = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        Dictionary<CaptureNodeFacts, EvaluationNode> nodeBindings = [];
        HashSet<string> crosswalkedGeneratorInputIds = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        foreach (EvaluationNode node in evaluation.Graph.Nodes)
        {
            EvaluationInput projectInput = evaluation.Inputs.Single(input => input.Path == node.ProjectInputId);
            string projectPath = Path.GetFullPath(projectInput.Path);
            string projectRoot = Path.GetDirectoryName(projectPath)!;
            CaptureNodeFacts[] matches = capturedNodes.Where(facts => facts.ProjectSha256 == projectInput.Sha256 &&
                PathsEqual(facts.SourceRoot, projectRoot) && facts.TargetFramework == node.TargetFramework &&
                facts.Configuration == node.Configuration && facts.CompileItemMode == CoreCompileItemMode(node.CompileItemsMode) &&
                GlobalsMatch(node, facts)).ToArray();
            if (matches.Length != 1)
                throw new InvalidDataException("Evaluated project path, bytes, globals, and compiler profile do not identify exactly one captured graph node.");
            CaptureNodeFacts facts = matches[0];
            if (!PathsEqual(facts.SourceRoot, projectRoot) ||
                !matchedProjectPaths.Add(projectPath) ||
                facts.TargetFramework != node.TargetFramework || facts.Configuration != node.Configuration ||
                facts.CompileItemMode != CoreCompileItemMode(node.CompileItemsMode) ||
                !facts.Defines.OrderBy(value => value, StringComparer.Ordinal)
                    .SequenceEqual(ParseDefines(node.DefineConstants).OrderBy(value => value, StringComparer.Ordinal), StringComparer.Ordinal))
                throw new InvalidDataException("An evaluated node differs from captured project path, TFM, configuration, defines, or compile-item mode.");
            if (node.GlobalProperties.GetValueOrDefault("TargetFramework") != node.TargetFramework ||
                node.GlobalProperties.GetValueOrDefault("Configuration") != node.Configuration)
                throw new InvalidDataException("Evaluated node globals do not carry the node's TFM and configuration.");
            ValidateCompileItems(node, facts);
            ValidateReferences(node, facts, evaluation.Inputs);
            ValidateIncomingGlobals(node, facts);
            ValidateProjectReferences(node, facts, evaluation.Graph.Nodes, evaluation.Graph.Edges, evaluation.Inputs);
            crosswalkedGeneratorInputIds.UnionWith(ValidateGeneratorLineageCrosswalk(evaluation.SchemaVersion,
                node.GeneratorLineage, facts.SourceRoot, evaluation.Evaluator.SdkDirectory,
                facts.GeneratorInputs, evaluation.Inputs, evidenceRoot));
            nodeBindings.Add(facts, node);
        }
        if (capturedNodes.Any(facts => !nodeBindings.ContainsKey(facts)))
            throw new InvalidDataException("A captured project node has no evaluated node identity.");
        HashSet<string> evaluatedGeneratorInputIds = evaluation.Inputs.Where(input => input.Kind == "generator-input")
            .Select(input => input.Path).ToHashSet(OperatingSystem.IsWindows()
                ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
        if (!evaluatedGeneratorInputIds.SetEquals(crosswalkedGeneratorInputIds))
            throw new InvalidDataException("Generator input evidence-pack inventory does not exactly match the per-node capture crosswalk.");
        HashSet<(string From, string To)> expectedEdges = [];
        foreach (CaptureNodeFacts parent in capturedNodes)
            foreach (CSharpHlsProjectNodeSnapshotV1 child in parent.Children)
            {
                CaptureNodeFacts childFacts = capturedNodes.Single(facts => facts.ProjectSha256 == child.ProjectSha256 &&
                    PathsEqual(facts.SourceRoot, child.SourceRoot) && facts.TargetFramework == child.TargetFramework &&
                    facts.Configuration == child.Configuration && facts.CompileItemMode == CoreCompileItemMode(child.CompileItemMode) &&
                    facts.Defines.SequenceEqual(child.Defines, StringComparer.Ordinal));
                expectedEdges.Add((nodeBindings[parent].Id, nodeBindings[childFacts].Id));
            }
        HashSet<(string From, string To)> evaluatedProjectEdges = evaluation.Graph.Edges
            .Select(edge => (edge.FromNodeId, edge.ToNodeId)).ToHashSet();
        if (!evaluatedProjectEdges.SetEquals(expectedEdges) ||
            evaluation.Graph.Edges.Count != expectedEdges.Count)
            throw new InvalidDataException("Evaluated project-edge inventory does not exactly cover captured graph nodes.");
    }

    private static void ValidateImportCrosswalk(EvaluationDocument evaluation,
        CSharpHlsProjectCaptureResultV1 capture, byte[] captureBytes, string captureSha256, string evidenceRoot)
    {
        IReadOnlyList<CSharpHlsBuildImportCaptureV1> capturedImports = capture.BuildImports ?? [];
        Dictionary<string, CSharpHlsBuildImportCaptureV1> capturedByOwner = new(StringComparer.OrdinalIgnoreCase);
        foreach (CSharpHlsBuildImportCaptureV1 row in capturedImports)
        {
            if (row is null || row.Path != "SdkRoslynHost.targets" || !IsDigest(row.ProjectSha256) ||
                !IsDigest(row.Sha256) || !capturedByOwner.TryAdd(row.ProjectSha256.ToLowerInvariant(), row))
                throw new InvalidDataException("Only one canonical SdkRoslynHost.targets capture row per project is supported by this import crosswalk.");
        }

        HashSet<string> observedOwners = new(StringComparer.OrdinalIgnoreCase);
        foreach (EvaluationNode node in evaluation.Graph.Nodes)
        {
            EvaluationInput projectInput = evaluation.Inputs.Single(input => PathsEqual(input.Path, node.ProjectInputId));
            IReadOnlyList<EvaluatedImport> imports = node.OrderedImports;
            HashSet<string> nodeImportPaths = new(OperatingSystem.IsWindows()
                ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            HashSet<string> nodeProjectPathsForSameBytes = evaluation.Graph.Nodes
                .Where(candidate => evaluation.Inputs.Single(input => PathsEqual(input.Path, candidate.ProjectInputId)).Sha256 == projectInput.Sha256)
                .Select(candidate => Path.GetFullPath(candidate.ProjectInputId))
                .ToHashSet(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            if (imports.Count != 0 && nodeProjectPathsForSameBytes.Count != 1)
                throw new InvalidDataException("Build-import owner project bytes identify multiple paths and are ambiguous in the capture contract.");

            for (int index = 0; index < imports.Count; index++)
            {
                EvaluatedImport import = imports[index];
                if (import is null || import.Order != index || !Path.IsPathFullyQualified(import.Path) ||
                    !Path.IsPathFullyQualified(import.Owner) || !string.IsNullOrEmpty(import.Condition) ||
                    Path.GetFileName(import.Path) != "SdkRoslynHost.targets" ||
                    !PathsEqual(import.Owner, node.ProjectInputId))
                    throw new InvalidDataException("Only ordered, unconditional SdkRoslynHost.targets imports owned directly by their project are supported.");

                string ownerSha = projectInput.Sha256.ToLowerInvariant();
                if (!capturedByOwner.TryGetValue(ownerSha, out CSharpHlsBuildImportCaptureV1? captured))
                    throw new InvalidDataException("Evaluated SdkRoslynHost.targets import is absent from raw capture buildImports.");
                if (!nodeImportPaths.Add(Path.GetFullPath(import.Path)))
                    throw new InvalidDataException("Evaluated build-import path is duplicated for one project owner.");
                observedOwners.Add(ownerSha);

                EvaluationInput importedInput = evaluation.Inputs.SingleOrDefault(input => PathsEqual(input.Path, import.Path))
                    ?? throw new InvalidDataException("Evaluated build-import path is absent from the pinned input inventory.");
                if (importedInput.Kind != "msbuild-import" || importedInput.ByteLength < 1 ||
                    !IsDigest(importedInput.Sha256) || importedInput.Sha256 != captured.Sha256)
                    throw new InvalidDataException("Evaluator build-import pin differs from the raw capture row.");

                byte[] capturedBytes;
                try { capturedBytes = Convert.FromBase64String(captured.Base64); }
                catch (FormatException error) { throw new InvalidDataException("Raw capture build-import bytes are malformed.", error); }
                byte[] evaluatedBytes = ReadBounded(ResolveEvidencePath(evidenceRoot, importedInput.ArtifactPath),
                    16 * 1024 * 1024, "evaluated build import");
                if (capturedBytes.LongLength != importedInput.ByteLength ||
                    !DigestMatches(capturedBytes, captured.Sha256) ||
                    !capturedBytes.AsSpan().SequenceEqual(evaluatedBytes))
                    throw new InvalidDataException("Raw capture and evaluator import bytes are not identical.");
            }
        }

        if (observedOwners.Count != capturedByOwner.Count || capturedByOwner.Keys.Any(owner => !observedOwners.Contains(owner)))
            throw new InvalidDataException("Raw capture build-import closure does not exactly match the evaluated ordered import rows.");
        if (!DigestMatches(captureBytes, captureSha256))
            throw new InvalidDataException("Capture bytes changed while validating the import crosswalk.");
    }

    internal static IReadOnlySet<string> ValidateGeneratorLineageCrosswalk(string evaluationSchemaVersion,
        JsonElement lineage, string projectRoot, string sdkDirectory,
        CSharpHlsGeneratorInputCaptureV1? capturedInputs, IReadOnlyList<EvaluationInput> evaluationInputs,
        string evidenceRoot)
    {
        if (!Path.IsPathFullyQualified(projectRoot) || !Path.IsPathFullyQualified(sdkDirectory) ||
            !Path.IsPathFullyQualified(evidenceRoot))
            throw new InvalidDataException("Generator lineage crosswalk roots must be absolute paths.");

        List<(string Kind, string ItemType, string Category, CSharpHlsSnapshotFileV1 File)> capturedRows = [];
        if (capturedInputs is not null)
        {
            if (capturedInputs.AnalyzerDependencies is { Count: > 0 })
                throw new InvalidDataException("Analyzer dependency bytes are not represented by the candidate per-node generator-input inventory.");
            if (capturedInputs.NuGetBuildEffects is not null)
                throw new InvalidDataException("NuGet analyzer build effects are not represented by the candidate per-node generator-input inventory.");
            AddCapturedRows("analyzer", "Analyzer", "analyzers", capturedInputs.Analyzers);
            AddCapturedRows("additional-file", "AdditionalFiles", "additional", capturedInputs.AdditionalFiles);
            AddCapturedRows("analyzer-config", "AnalyzerConfigFiles", "analyzer-configs", capturedInputs.AnalyzerConfigs);
            AddCapturedRows("embedded-file", "EmbeddedFiles", "embedded", capturedInputs.EmbeddedFiles);
        }

        EvaluationInput[] generatorInputs = evaluationInputs.Where(input => input.Kind == "generator-input").ToArray();
        HashSet<string> coveredInputIds = new(OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);

        if (evaluationSchemaVersion == EvaluationSchema)
        {
            if (lineage.ValueKind != JsonValueKind.Array || lineage.GetArrayLength() != 0)
                throw new InvalidDataException("Legacy v1 evaluation supports only an empty generatorLineage array.");
            if (capturedRows.Count != 0 || generatorInputs.Length != 0)
                throw new InvalidDataException("Legacy v1 evaluation has no per-node generator-input crosswalk for captured generator inputs.");
            return coveredInputIds;
        }
        if (evaluationSchemaVersion != EvaluationSchemaWithGeneratorInputs)
            throw new InvalidDataException("Unsupported exact-evaluation schema for generator-lineage crosswalk.");

        RequireExactProperties(lineage, "generatorLineage", "schema", "inputStatus", "inputs",
            "generatedOutputs", "zeroOutputObservation");
        if (GetRequiredString(lineage, "schema", "generatorLineage") != GeneratorLineageSchema)
            throw new InvalidDataException("Unsupported generator-lineage schema.");
        if (!lineage.TryGetProperty("inputs", out JsonElement inputRows) || inputRows.ValueKind != JsonValueKind.Array)
            throw new InvalidDataException("Generator-lineage inputs must be a typed array.");
        string expectedInputStatus = inputRows.GetArrayLength() == 0 ? "NoInputsObserved" : "Pinned";
        if (GetRequiredString(lineage, "inputStatus", "generatorLineage") != expectedInputStatus)
            throw new InvalidDataException("Generator-lineage inputStatus disagrees with its per-node input rows.");

        bool hasAnalyzer = inputRows.EnumerateArray().Any(row =>
            row.ValueKind == JsonValueKind.Object && row.TryGetProperty("kind", out JsonElement kind) &&
            kind.ValueKind == JsonValueKind.String && kind.GetString() == "analyzer");
        string expectedOutputStatus = hasAnalyzer ? "EvidenceUnavailable" : "NotApplicable";
        ValidateGeneratorEvidenceStatus(lineage, "generatedOutputs", expectedOutputStatus);
        ValidateGeneratorEvidenceStatus(lineage, "zeroOutputObservation", expectedOutputStatus);

        if (inputRows.GetArrayLength() != capturedRows.Count)
            throw new InvalidDataException("Evaluator generator-input row count differs from the capture's per-node generator inputs.");
        HashSet<(string ItemType, int Order)> itemOrders = [];
        HashSet<(string ItemType, string CapturePath)> itemIdentities = new();
        HashSet<(string Kind, string ItemType, string CapturePath, string Sha256)> matchedCaptureRows = new();
        Dictionary<string, int> nextOrderByItemType = new(StringComparer.Ordinal);
        Dictionary<string, List<string>> evaluatedCaptureOrderByCategory = new(StringComparer.Ordinal);
        foreach (JsonElement row in inputRows.EnumerateArray())
        {
            RequireExactProperties(row, "generator input", "kind", "itemType", "include", "path", "inputId",
                "sha256", "byteLength", "order", "evaluatedMetadata");
            string kind = GetRequiredString(row, "kind", "generator input");
            string itemType = GetRequiredString(row, "itemType", "generator input");
            string include = GetRequiredString(row, "include", "generator input");
            string path = GetRequiredString(row, "path", "generator input");
            string inputId = GetRequiredString(row, "inputId", "generator input");
            string sha256 = GetRequiredString(row, "sha256", "generator input").ToLowerInvariant();
            if (!IsDigest(sha256) || !Path.IsPathFullyQualified(path) || !PathsEqual(path, inputId) ||
                !row.TryGetProperty("byteLength", out JsonElement lengthElement) ||
                !lengthElement.TryGetInt64(out long byteLength) || byteLength < 0 ||
                !row.TryGetProperty("order", out JsonElement orderElement) || !orderElement.TryGetInt32(out int order) || order < 0 ||
                !row.TryGetProperty("evaluatedMetadata", out JsonElement metadata) || metadata.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("Generator-lineage input has malformed path, size, order, digest, or metadata.");
            if (metadata.EnumerateObject().Any())
                throw new InvalidDataException("Generator item metadata is not represented in the Core capture input profile.");
            if (!itemOrders.Add((itemType, order)))
                throw new InvalidDataException("Generator-lineage item order is duplicated for an item type.");
            int expectedOrder = nextOrderByItemType.GetValueOrDefault(itemType);
            if (order != expectedOrder)
                throw new InvalidDataException("Generator-lineage input array order disagrees with its per-item-type order field.");
            nextOrderByItemType[itemType] = expectedOrder + 1;
            if (!TryMapGeneratorKind(kind, itemType, out string captureCategory))
                throw new InvalidDataException("Generator-lineage kind and itemType combination is unsupported.");

            string normalizedPath = Path.GetFullPath(path);
            string normalizedInclude = Path.IsPathFullyQualified(include)
                ? Path.GetFullPath(include) : Path.GetFullPath(Path.Combine(projectRoot, include));
            if (!PathsEqual(normalizedPath, normalizedInclude))
                throw new InvalidDataException("Generator-lineage include does not resolve to its pinned item path.");
            string capturePath = GetGeneratorCapturePath(captureCategory, normalizedPath, projectRoot, sdkDirectory);
            if (!itemIdentities.Add((itemType, capturePath)))
                throw new InvalidDataException("Generator-lineage repeats one captured path for an item type.");
            string category = captureCategory;
            if (!evaluatedCaptureOrderByCategory.TryGetValue(category, out List<string>? evaluatedOrder))
                evaluatedCaptureOrderByCategory[category] = evaluatedOrder = [];
            evaluatedOrder.Add(capturePath);

            EvaluationInput[] inputMatches = generatorInputs.Where(input => PathsEqual(input.Path, inputId)).ToArray();
            if (inputMatches.Length != 1)
                throw new InvalidDataException("Generator-lineage inputId does not identify exactly one pinned evaluation input.");
            EvaluationInput evaluatedInput = inputMatches[0];
            if (!PathsEqual(evaluatedInput.Path, normalizedPath) || evaluatedInput.ByteLength != byteLength ||
                !StringComparer.Ordinal.Equals(evaluatedInput.Sha256, sha256))
                throw new InvalidDataException("Generator-lineage identity differs from its pinned evaluation input row.");

            (string Kind, string ItemType, string Category, CSharpHlsSnapshotFileV1 File)[] captureMatches = capturedRows.Where(candidate =>
                candidate.Kind == kind && candidate.Category == captureCategory &&
                (kind == "analyzer-config" || candidate.ItemType == itemType) &&
                StringComparer.Ordinal.Equals(capturePath, candidate.File.Path) &&
                StringComparer.Ordinal.Equals(candidate.File.Sha256, sha256)).ToArray();
            if (captureMatches.Length != 1)
                throw new InvalidDataException("Generator-lineage input does not match exactly one byte-pinned Core capture input.");
            CSharpHlsSnapshotFileV1 capturedFile = captureMatches[0].File;
            byte[] capturedBytes;
            try { capturedBytes = Convert.FromBase64String(capturedFile.Base64); }
            catch (FormatException error) { throw new InvalidDataException("Captured generator-input bytes are malformed.", error); }
            byte[] evaluatedBytes = ReadBounded(ResolveEvidencePath(evidenceRoot, evaluatedInput.ArtifactPath),
                128 * 1024 * 1024, "generator input", allowEmpty: true);
            if (capturedBytes.LongLength != byteLength || evaluatedBytes.LongLength != byteLength ||
                !DigestMatches(capturedBytes, sha256) || !DigestMatches(evaluatedBytes, sha256) ||
                !capturedBytes.AsSpan().SequenceEqual(evaluatedBytes))
                throw new InvalidDataException("Generator-input bytes differ between the evaluation pack and Core capture.");
            matchedCaptureRows.Add((kind, itemType, capturedFile.Path, sha256));
            coveredInputIds.Add(evaluatedInput.Path);
        }

        if (matchedCaptureRows.Count != capturedRows.Count)
            throw new InvalidDataException("Core capture has generator-input bytes absent from the evaluated node lineage.");
        foreach (IGrouping<string, (string Kind, string ItemType, string Category, CSharpHlsSnapshotFileV1 File)> captureGroup in capturedRows.GroupBy(row => row.Category, StringComparer.Ordinal))
        {
            string[] capturedOrder = captureGroup.Select(row => row.File.Path).ToArray();
            string[] evaluatedOrder = evaluatedCaptureOrderByCategory.GetValueOrDefault(captureGroup.Key)?.ToArray() ?? [];
            if (!capturedOrder.SequenceEqual(evaluatedOrder, StringComparer.Ordinal))
                throw new InvalidDataException("Generator input order differs from the canonical Core capture order for " + captureGroup.Key + ".");
        }
        return coveredInputIds;

        void AddCapturedRows(string kind, string itemType, string category, IReadOnlyList<CSharpHlsSnapshotFileV1> rows)
        {
            foreach (CSharpHlsSnapshotFileV1? file in rows)
            {
                if (file is null || string.IsNullOrWhiteSpace(file.Path) || !IsDigest(file.Sha256))
                    throw new InvalidDataException("Captured generator input has an invalid path or digest.");
                byte[] bytes;
                try { bytes = Convert.FromBase64String(file.Base64); }
                catch (FormatException error) { throw new InvalidDataException("Captured generator-input bytes are malformed.", error); }
                if (!DigestMatches(bytes, file.Sha256) || itemType == "Analyzer" && bytes.Length == 0)
                    throw new InvalidDataException("Captured generator-input bytes differ from their digest.");
                capturedRows.Add((kind, itemType, category, file));
            }
        }
    }

    private static void ValidateGeneratorEvidenceStatus(JsonElement lineage, string property, string expectedStatus)
    {
        if (!lineage.TryGetProperty(property, out JsonElement evidence))
            throw new InvalidDataException("Generator-lineage is missing " + property + ".");
        RequireExactProperties(evidence, property, "status", "reason");
        if (GetRequiredString(evidence, "status", property) != expectedStatus ||
            string.IsNullOrWhiteSpace(GetRequiredString(evidence, "reason", property)))
            throw new InvalidDataException(property + " status is inconsistent with observed analyzer inputs.");
    }

    private static bool TryMapGeneratorKind(string kind, string itemType, out string captureCategory)
    {
        captureCategory = (kind, itemType) switch
        {
            ("analyzer", "Analyzer") => "analyzers",
            ("additional-file", "AdditionalFiles") => "additional",
            ("analyzer-config", "AnalyzerConfigFiles" or "EditorConfigFiles") => "analyzer-configs",
            ("embedded-file", "EmbeddedFiles") => "embedded",
            _ => string.Empty
        };
        return captureCategory.Length != 0;
    }

    private static string GetGeneratorCapturePath(string captureCategory, string inputPath,
        string projectRoot, string sdkDirectory)
    {
        string basePath;
        if (captureCategory == "analyzers")
        {
            if (IsUnder(projectRoot, inputPath))
                basePath = "analyzers/project/" + Path.GetRelativePath(projectRoot, inputPath).Replace('\\', '/');
            else
            {
                string dotnetRoot = Path.GetFullPath(Path.Combine(sdkDirectory, "..", ".."));
                if (!IsUnder(dotnetRoot, inputPath))
                    throw new InvalidDataException("Analyzer input origin is outside the project and pinned SDK roots; package analyzers are unsupported.");
                basePath = "analyzers/sdk/" + Path.GetRelativePath(dotnetRoot, inputPath).Replace('\\', '/');
            }
        }
        else
        {
            if (!IsUnder(projectRoot, inputPath))
                throw new InvalidDataException("Additional, analyzer-config, and embedded generator inputs must be within the captured project root.");
            basePath = captureCategory + "/" + Path.GetRelativePath(projectRoot, inputPath).Replace('\\', '/');
        }
        if (basePath.Split('/').Any(part => part is "" or "." or ".."))
            throw new InvalidDataException("Generator-input path is not a safe captured relative path.");
        return basePath;
    }

    private static void RequireExactProperties(JsonElement element, string label, params string[] expected)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new InvalidDataException(label + " must be a JSON object.");
        HashSet<string> actual = element.EnumerateObject().Select(property => property.Name).ToHashSet(StringComparer.Ordinal);
        if (actual.Count != expected.Length || expected.Any(name => !actual.Contains(name)))
            throw new InvalidDataException(label + " has missing or unknown properties.");
    }

    private static string GetRequiredString(JsonElement element, string property, string label)
    {
        if (!element.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.String ||
            string.IsNullOrWhiteSpace(value.GetString()))
            throw new InvalidDataException(label + " has a missing or empty " + property + ".");
        return value.GetString()!;
    }

    private sealed record CaptureNodeFacts(string SourceRoot, string ProjectSha256, string TargetFramework,
        string Configuration, string CompileItemMode, IReadOnlyList<string> Defines,
        IReadOnlyList<CSharpHlsSnapshotFileV1> Sources, IReadOnlyList<CSharpHlsSnapshotFileV1> MetadataReferences,
        IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> Children,
        CSharpHlsGeneratorInputCaptureV1? GeneratorInputs,
        IReadOnlyList<CSharpHlsProjectGlobalPropertyV1>? GlobalPropertiesToAdd,
        IReadOnlyList<string>? GlobalPropertiesToRemove, string? ProjectId = null);

    private static List<CaptureNodeFacts> FlattenCapture(CSharpHlsProjectCaptureResultV1 capture)
    {
        List<CaptureNodeFacts> result =
        [new(capture.Snapshot.SourceRoot, capture.ProjectSha256, capture.TargetFramework, capture.Configuration,
            capture.Snapshot.CompileItemMode ?? string.Empty, capture.Snapshot.Defines, capture.Snapshot.Sources,
            capture.Snapshot.MetadataReferences,
            capture.Snapshot.ProjectReferences ?? [], capture.Snapshot.GeneratorInputs, null, null)];
        void Visit(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> children)
        {
            foreach (CSharpHlsProjectNodeSnapshotV1 child in children)
            {
                result.Add(new(child.SourceRoot, child.ProjectSha256, child.TargetFramework, child.Configuration,
                    child.CompileItemMode, child.Defines, child.Sources, child.MetadataReferences, child.ProjectReferences,
                    child.GeneratorInputs, child.GlobalPropertiesToAdd, child.GlobalPropertiesToRemove, child.ProjectId));
                Visit(child.ProjectReferences);
            }
        }
        Visit(capture.Snapshot.ProjectReferences ?? []);
        return result;
    }

    private static void ValidateCompileItems(EvaluationNode node, CaptureNodeFacts captured)
    {
        CompileItem[] ordered = node.CompileItems.OrderBy(item => item.Order).ToArray();
        if (ordered.Select(item => item.Order).Distinct().Count() != ordered.Length)
            throw new InvalidDataException("Evaluated compile-item order is duplicated.");
        (string Path, string Sha256)[] normalized = ordered.Select(item =>
            (NormalizeSnapshotPath(captured.SourceRoot, item.Path), item.Sha256)).ToArray();
        (string Path, string Sha256)[] sources = captured.Sources.Select(source =>
            (NormalizeSnapshotPath(captured.SourceRoot, source.Path), source.Sha256)).ToArray();
        if (!normalized.SequenceEqual(sources, new SnapshotPathComparer()))
            throw new InvalidDataException("Ordered evaluated compile items do not exactly match the captured node source inventory.");
    }

    private static void ValidateReferences(EvaluationNode node, CaptureNodeFacts captured,
        IReadOnlyList<EvaluationInput> inputs)
    {
        StringComparer nameComparer = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        (string Name, string Sha256, long ByteLength)[] evaluated = node.References.Select(reference =>
        {
            RequireExactProperties(reference, "metadata reference", "identity", "path", "inputId", "sha256", "byteLength");
            string identity = GetRequiredString(reference, "identity", "metadata reference");
            string referencePath = GetRequiredString(reference, "path", "metadata reference");
            string inputId = GetRequiredString(reference, "inputId", "metadata reference");
            string sha256 = GetRequiredString(reference, "sha256", "metadata reference").ToLowerInvariant();
            if (!Path.IsPathFullyQualified(identity) || !Path.IsPathFullyQualified(referencePath) ||
                !PathsEqual(identity, referencePath) || !PathsEqual(referencePath, inputId) ||
                !IsDigest(sha256) ||
                !reference.TryGetProperty("byteLength", out JsonElement byteLength) ||
                !byteLength.TryGetInt64(out long length) || length < 0)
                throw new InvalidDataException("A metadata reference is missing its path, input identity, size, or digest.");
            EvaluationInput input = inputs.SingleOrDefault(input => PathsEqual(input.Path, inputId)) ??
                throw new InvalidDataException("A metadata reference input is absent from the evaluation inventory.");
            if (input.Kind != "metadata-reference" ||
                !PathsEqual(referencePath, input.Path) || !PathsEqual(identity, input.Path) ||
                input.Sha256 != sha256 || input.ByteLength != length)
                throw new InvalidDataException("A metadata reference differs from its typed pinned input row.");
            return (Name: Path.GetFileName(input.Path), input.Sha256, input.ByteLength);
        }).ToArray();
        (string Name, string Sha256, long ByteLength)[] capturedReferences = captured.MetadataReferences.Select(reference =>
            (Name: Path.GetFileName(reference.Path), Sha256: reference.Sha256,
                ByteLength: (long)Convert.FromBase64String(reference.Base64).Length)).ToArray();
        if (evaluated.Select(reference => reference.Name).Distinct(nameComparer).Count() != evaluated.Length ||
            capturedReferences.Select(reference => reference.Name).Distinct(nameComparer).Count() != capturedReferences.Length)
            throw new InvalidDataException("Metadata reference basenames are ambiguous in the evaluated or captured input set.");
        evaluated = evaluated.OrderBy(reference => reference.Name, nameComparer).ToArray();
        capturedReferences = capturedReferences.OrderBy(reference => reference.Name, nameComparer).ToArray();
        if (!evaluated.SequenceEqual(capturedReferences))
            throw new InvalidDataException("Evaluated metadata references do not match captured reference bytes.");
    }

    private static void ValidateProjectReferences(EvaluationNode node, CaptureNodeFacts captured,
        IReadOnlyList<EvaluationNode> evaluatedNodes, IReadOnlyList<EvaluationEdge> evaluatedEdges,
        IReadOnlyList<EvaluationInput> inputs)
    {
        EvaluatedProjectReference[] orderedReferences = node.ProjectReferences.OrderBy(reference => reference.Order).ToArray();
        if (orderedReferences.Select(reference => reference.Order).Distinct().Count() != orderedReferences.Length ||
            orderedReferences.Length != captured.Children.Count)
            throw new InvalidDataException("Evaluated ProjectReference count or ordering differs from captured child edges.");
        for (int index = 0; index < orderedReferences.Length; index++)
        {
            EvaluatedProjectReference reference = orderedReferences[index];
            CSharpHlsProjectNodeSnapshotV1 child = captured.Children[index];
            EvaluationNode childNode = evaluatedNodes.Single(candidate =>
            {
                EvaluationInput childProject = inputs.Single(input => input.Path == candidate.ProjectInputId);
                return childProject.Sha256 == child.ProjectSha256 &&
                    PathsEqual(Path.GetDirectoryName(childProject.Path)!, child.SourceRoot) &&
                    candidate.TargetFramework == child.TargetFramework && candidate.Configuration == child.Configuration &&
                    candidate.CompileItemsMode == CoreCompileItemMode(child.CompileItemMode) &&
                    ParseDefines(candidate.DefineConstants).SequenceEqual(child.Defines, StringComparer.Ordinal);
            });
            if (!Path.IsPathFullyQualified(reference.Path) || reference.Order < 0)
                throw new InvalidDataException("ProjectReference path or order is invalid.");
            EvaluationInput projectInput = inputs.SingleOrDefault(input => PathsEqual(input.Path, reference.Path)) ??
                throw new InvalidDataException("ProjectReference path is absent from the pinned input inventory.");
            EvaluationInput expectedProject = inputs.Single(input => input.Path == childNode.ProjectInputId);
            if (!PathsEqual(projectInput.Path, expectedProject.Path) || reference.Order != index ||
                reference.EvaluatedMetadata is null)
                throw new InvalidDataException("Evaluated ProjectReference identity or metadata differs from the captured child graph.");
            string expectedInclude = Path.GetRelativePath(Path.GetDirectoryName(node.ProjectInputId)!, expectedProject.Path)
                .Replace('\\', '/');
            if (!string.Equals(reference.Include.Replace('\\', '/'), expectedInclude,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
                throw new InvalidDataException("Evaluated ProjectReference Include differs from the captured child path.");
            Dictionary<string, string> expectedGlobals = new(node.GlobalProperties, StringComparer.OrdinalIgnoreCase);
            foreach (string removed in child.GlobalPropertiesToRemove ?? []) expectedGlobals.Remove(removed);
            if (reference.EvaluatedMetadata.TryGetValue("AdditionalProperties", out string? additionalProperties))
                foreach ((string name, string value) in ParseGlobalAssignments(additionalProperties)) expectedGlobals[name] = value;
            if (reference.EvaluatedMetadata.TryGetValue("UndefineProperties", out string? undefineProperties))
                foreach (string name in undefineProperties.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                    expectedGlobals.Remove(name);
            expectedGlobals["TargetFramework"] = childNode.TargetFramework;
            expectedGlobals["Configuration"] = childNode.Configuration;
            if (!DictionaryEqual(expectedGlobals, childNode.GlobalProperties))
                throw new InvalidDataException("Evaluated ProjectReference effects do not reproduce the child node's complete incoming globals.");
            EvaluationEdge edge = evaluatedEdges.SingleOrDefault(edge => edge.FromNodeId == node.Id &&
                edge.ToNodeId == childNode.Id) ?? throw new InvalidDataException("ProjectReference graph edge is missing.");
            if (edge.Include != reference.Include || edge.Order != reference.Order ||
                edge.EvaluatedMetadata.ValueKind != JsonValueKind.Object ||
                !DictionaryEqual(reference.EvaluatedMetadata, JsonSerializer.Deserialize<Dictionary<string, string>>(
                    edge.EvaluatedMetadata.GetRawText(), StrictJson) ?? throw new InvalidDataException("ProjectReference edge metadata is malformed.")))
                throw new InvalidDataException("ProjectReference graph edge metadata differs from evaluated node metadata.");
        }
    }

    private static IReadOnlyDictionary<string, string> ParseGlobalAssignments(string value)
    {
        Dictionary<string, string> result = new(StringComparer.OrdinalIgnoreCase);
        foreach (string assignment in value.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = assignment.IndexOf('=');
            if (equals <= 0 || equals == assignment.Length - 1 ||
                !result.TryAdd(assignment[..equals], assignment[(equals + 1)..]))
                throw new InvalidDataException("Evaluated AdditionalProperties is ambiguous or malformed.");
        }
        return result;
    }

    private static void ValidateIncomingGlobals(EvaluationNode node, CaptureNodeFacts captured)
    {
        foreach (CSharpHlsProjectGlobalPropertyV1 property in captured.GlobalPropertiesToAdd ?? [])
            if (node.GlobalProperties.GetValueOrDefault(property.Name) != property.Value)
                throw new InvalidDataException("An evaluated child global differs from captured ProjectReference incoming metadata.");
        foreach (string property in captured.GlobalPropertiesToRemove ?? [])
            if (node.GlobalProperties.ContainsKey(property))
                throw new InvalidDataException("A child global marked for removal remains in evaluated globals.");
    }

    private static bool GlobalsMatch(EvaluationNode node, CaptureNodeFacts captured)
    {
        if (node.GlobalProperties.GetValueOrDefault("TargetFramework") != node.TargetFramework ||
            node.GlobalProperties.GetValueOrDefault("Configuration") != node.Configuration)
            return false;
        return (captured.GlobalPropertiesToAdd ?? []).All(property =>
            node.GlobalProperties.GetValueOrDefault(property.Name) == property.Value);
    }

    private sealed class SnapshotPathComparer : IEqualityComparer<(string Path, string Sha256)>
    {
        private readonly StringComparer _paths = OperatingSystem.IsWindows()
            ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
        public bool Equals((string Path, string Sha256) x, (string Path, string Sha256) y) =>
            _paths.Equals(x.Path, y.Path) && StringComparer.Ordinal.Equals(x.Sha256, y.Sha256);
        public int GetHashCode((string Path, string Sha256) value) =>
            HashCode.Combine(_paths.GetHashCode(value.Path), StringComparer.Ordinal.GetHashCode(value.Sha256));
    }

    private static string NormalizeSnapshotPath(string sourceRoot, string path)
    {
        string root = Path.GetFullPath(sourceRoot);
        string normalized = Path.IsPathFullyQualified(path)
            ? Path.GetRelativePath(root, Path.GetFullPath(path)).Replace('\\', '/')
            : path.Replace('\\', '/');
        if (normalized.Length == 0 || normalized.StartsWith('/', StringComparison.Ordinal) ||
            normalized.Split('/').Any(part => part is "" or "." or ".."))
            throw new InvalidDataException("Compile item path is not a safe relative path within its captured source root.");
        return normalized;
    }

    private static string CoreCompileItemMode(string mode) => mode switch
    {
        "evaluated-explicit-items" => "ExplicitIncludes",
        _ => throw new InvalidDataException("Unsupported evaluated Compile item mode.")
    };

    private static IReadOnlyList<string> ParseDefines(string defineConstants) =>
        defineConstants.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static bool PathsEqual(string left, string right) =>
        string.Equals(Path.TrimEndingDirectorySeparator(Path.GetFullPath(left)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(right)),
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal);

    private static CSharpHlsSemanticRequestContextV1 ReadContext(byte[] bytes)
    {
        RejectDuplicateProperties(bytes);
        CSharpHlsSemanticRequestContextV1 context = JsonSerializer.Deserialize<CSharpHlsSemanticRequestContextV1>(bytes, StrictJson)
            ?? throw new InvalidDataException("Semantic context is empty.");
        byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(context, StrictJson);
        if (!canonical.AsSpan().SequenceEqual(bytes))
            throw new InvalidDataException("Typed semantic context is not in canonical Core JSON encoding.");
        return context;
    }

    private static byte[] ReadPinned(string path, string expectedSha256, int maximumBytes, string label)
    {
        byte[] bytes = ReadBounded(path, maximumBytes, label);
        if (!IsDigest(expectedSha256) || !DigestMatches(bytes, expectedSha256))
            throw new InvalidDataException("The " + label + " differs from its externally supplied SHA-256.");
        return bytes;
    }

    private static byte[] ReadBounded(string path, int maximumBytes, string label, bool allowEmpty = false)
    {
        if (!Path.IsPathFullyQualified(path)) throw new InvalidDataException("The " + label + " path must be absolute.");
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = stream.Length;
        if (length < (allowEmpty ? 0 : 1) || length > maximumBytes)
            throw new InvalidDataException("The " + label + " is outside its byte bound.");
        byte[] bytes = new byte[checked((int)length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1 || stream.Length != length)
            throw new InvalidDataException("The " + label + " changed while being read.");
        return bytes;
    }

    private static bool IsDigest(string value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool DigestMatches(ReadOnlySpan<byte> bytes, string digest) => IsDigest(digest) &&
        CryptographicOperations.FixedTimeEquals(SHA256.HashData(bytes), Convert.FromHexString(digest));
    private static void RejectDuplicateProperties(ReadOnlySpan<byte> bytes) =>
        CSharpHlsSemanticRequestFactoryV1.RejectDuplicateProperties(bytes);

    internal static void WriteNewFile(string path, byte[] bytes)
    {
        string output = Path.GetFullPath(path);
        if (!Path.IsPathFullyQualified(path) || !Directory.Exists(Path.GetDirectoryName(output)) || File.Exists(output))
            throw new InvalidDataException("Binding output must be a new file in an existing directory.");
        string temporary = output + ".tmp-" + Guid.NewGuid().ToString("N");
        bool owned = false;
        try
        {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { owned = true; stream.Write(bytes); stream.Flush(flushToDisk: true); }
            File.Move(temporary, output, overwrite: false);
            owned = false;
        }
        finally { if (owned) File.Delete(temporary); }
    }
}
