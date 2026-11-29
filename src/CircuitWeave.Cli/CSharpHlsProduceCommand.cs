using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization.Publishing;
using CircuitWeave.Visualization;
using CircuitWeave.ToolBridge;
using CircuitWeave.RoslynSandbox;

namespace CircuitWeave.Cli;

internal static class CSharpHlsProduceCommand
{
    private const string Usage = "Usage: csharp-hls produce --request <json> --request-sha256 <sha256> --workspace <existing-directory> --producer-image-sha256 <sha256> --producer-source-snapshot-sha256 <sha256> [--source-display-root <absolute-host-root>] [--generator-attestation-public-key <pem> --generator-attestation-public-key-sha256 <sha256> --generator-attestation-key-id <id>]";
    private static string? _sourceDisplayRoot;
    private sealed record AttestedGeneratorSet(RoslynGeneratorExecutionAttestationV1 Attestation,
        CSharpHlsGeneratorObservationV1 Observation, IReadOnlyList<CSharpHlsGeneratedSourceV1> Sources,
        IReadOnlyList<CSharpHlsSnapshotFileV1> Files);
    private sealed record CapturedSourceEntry(string Path, string DisplayPath, string AssemblyName,
        CSharpHlsSnapshotFileV1 File);
    private sealed record CapturedGeneratedSourceEntry(string Path, CSharpHlsGeneratedSourceV1 Source);
    private sealed record PinnedProjectNode(CSharpHlsProjectNodeSnapshotV1 Node,
        IReadOnlyList<PinnedProjectNode> Children);
    private sealed record CapturedGeneratorObservation(string? ProjectId,
        CSharpHlsGeneratorObservationV1 Observation);

    private static bool IsSdkGeneratedSource(string path) =>
        path.StartsWith(CSharpHlsProjectCaptureV1.SdkGeneratedSourcePrefix, StringComparison.Ordinal) ||
        path.Contains("/" + CSharpHlsProjectCaptureV1.SdkGeneratedSourcePrefix, StringComparison.Ordinal);

    private static IReadOnlyList<CapturedSourceEntry> EnumerateCapturedSources(CSharpHlsSnapshotV1 snapshot)
    {
        List<CapturedSourceEntry> result = snapshot.Sources.Select(file => new CapturedSourceEntry(
            file.Path, IsSdkGeneratedSource(file.Path) ? file.Path : SourceDisplayPath(snapshot.SourceRoot, file.Path),
            snapshot.AssemblyName, file)).ToList();
        void Add(PinnedProjectNode node)
        {
            foreach (CSharpHlsSnapshotFileV1 file in node.Node.Sources)
            {
                string path = "project/" + node.Node.ProjectId + "/" + file.Path;
                result.Add(new(path, IsSdkGeneratedSource(file.Path) ? path : SourceDisplayPath(node.Node.SourceRoot, file.Path),
                    node.Node.AssemblyName, file with { Path = path }));
            }
            foreach (PinnedProjectNode child in node.Children) Add(child);
        }
        foreach (PinnedProjectNode node in PinnedProjectGraph(snapshot.ProjectReferences ?? [])) Add(node);
        return result.OrderBy(entry => entry.Path, StringComparer.Ordinal).ToArray();
    }

    private static IReadOnlyList<CapturedGeneratedSourceEntry> EnumerateGeneratedSources(CSharpHlsSnapshotV1 snapshot)
    {
        List<CapturedGeneratedSourceEntry> result = (snapshot.GeneratedSources ?? [])
            .Select(source => new CapturedGeneratedSourceEntry(source.Path, source)).ToList();
        void Add(PinnedProjectNode node)
        {
            foreach (CSharpHlsGeneratedSourceV1 source in node.Node.GeneratedSources ?? [])
                result.Add(new("project/" + node.Node.ProjectId + "/" + source.Path,
                    source with { Path = "project/" + node.Node.ProjectId + "/" + source.Path }));
            foreach (PinnedProjectNode child in node.Children) Add(child);
        }
        foreach (PinnedProjectNode node in PinnedProjectGraph(snapshot.ProjectReferences ?? [])) Add(node);
        if (result.Select(row => row.Path).Distinct(StringComparer.OrdinalIgnoreCase).Count() != result.Count)
            throw new InvalidDataException("Generated-source paths collide across the captured project graph.");
        return result.OrderBy(row => row.Path, StringComparer.Ordinal).ToArray();
    }

    private static IReadOnlyList<PinnedProjectNode> PinnedProjectGraph(
        IReadOnlyList<CSharpHlsProjectNodeSnapshotV1> nodes) => nodes.Select(node =>
            new PinnedProjectNode(node, PinnedProjectGraph(node.ProjectReferences))).ToArray();

    private static IReadOnlyList<CapturedGeneratorObservation> EnumerateGeneratorObservations(
        CSharpHlsSnapshotV1 snapshot)
    {
        List<CapturedGeneratorObservation> result = [];
        if (snapshot.GeneratorObservation is { } root) result.Add(new(null, root));
        void Add(PinnedProjectNode node)
        {
            if (node.Node.GeneratorObservation is { } observation)
                result.Add(new(node.Node.ProjectId, observation));
            foreach (PinnedProjectNode child in node.Children) Add(child);
        }
        foreach (PinnedProjectNode node in PinnedProjectGraph(snapshot.ProjectReferences ?? [])) Add(node);
        return result.OrderBy(row => row.ProjectId, StringComparer.Ordinal).ToArray();
    }

    private static bool ContainsProjectAttestations(IReadOnlyList<CSharpHlsProjectNodeSnapshotV1>? nodes) =>
        nodes?.Any(node => node.GeneratorAttestation is not null || ContainsProjectAttestations(node.ProjectReferences)) == true;

    private static CSharpHlsGeneratorObservationV1 ResolveAttestedObservation(
        RoslynGeneratorExecutionAttestationV1 attestation, CSharpHlsGeneratorObservationV1? observation,
        IReadOnlyList<CSharpHlsGeneratedSourceV1> generatedSources)
    {
        if (observation is not null) return observation;
        if (generatedSources.Count == 0)
            throw new InvalidDataException("Signed zero-output generator result has no explicit observation record.");
        CSharpHlsGeneratedSourceV1 first = generatedSources[0];
        if (generatedSources.Any(source => source.InputSnapshotSha256 != first.InputSnapshotSha256 ||
                source.SandboxRequestSha256 != first.SandboxRequestSha256 || source.Evidence != first.Evidence ||
                source.Execution != first.Execution) ||
            first.InputSnapshotSha256 != attestation.InputSnapshotSha256 ||
            first.SandboxRequestSha256 != attestation.RequestDigest ||
            generatedSources.Count != attestation.GeneratedSourceCount)
            throw new InvalidDataException("Signed generated-source rows disagree with their host attestation.");
        return new(first.InputSnapshotSha256, first.SandboxRequestSha256, generatedSources.Count,
            first.Evidence, first.Execution);
    }

    private static void VerifyGeneratorAttestations(CSharpHlsSnapshotV1 snapshot,
        string publicKeyPath, string expectedPublicKeySha256, string trustedKeyId)
    {
        if (string.IsNullOrWhiteSpace(publicKeyPath) || !File.Exists(publicKeyPath) ||
            (File.GetAttributes(publicKeyPath) & FileAttributes.ReparsePoint) != 0 ||
            expectedPublicKeySha256 is not { Length: 64 } || !expectedPublicKeySha256.All(Uri.IsHexDigit))
            throw new InvalidDataException("Pinned generator attestation public key path or SHA-256 is invalid.");
        byte[] pem = File.ReadAllBytes(publicKeyPath);
        List<AttestedGeneratorSet> sets = [];
        if (snapshot.GeneratorAttestation is { } rootAttestation)
        {
            IReadOnlyList<CSharpHlsGeneratedSourceV1> generated = snapshot.GeneratedSources ?? [];
            sets.Add(new(rootAttestation, ResolveAttestedObservation(rootAttestation,
                snapshot.GeneratorObservation, generated), generated, snapshot.Sources));
        }
        void Add(CSharpHlsProjectNodeSnapshotV1 node)
        {
            if (node.GeneratorAttestation is { } attestation)
            {
                IReadOnlyList<CSharpHlsGeneratedSourceV1> generated = node.GeneratedSources ?? [];
                sets.Add(new(attestation, ResolveAttestedObservation(attestation,
                    node.GeneratorObservation, generated), generated, node.Sources));
            }
            foreach (CSharpHlsProjectNodeSnapshotV1 child in node.ProjectReferences) Add(child);
        }
        foreach (CSharpHlsProjectNodeSnapshotV1 node in snapshot.ProjectReferences ?? []) Add(node);
        if (sets.Count == 0) throw new InvalidDataException("No generator attestations were supplied.");
        foreach (AttestedGeneratorSet set in sets)
        {
            Dictionary<string, CSharpHlsSnapshotFileV1> byPath = set.Files.ToDictionary(row => row.Path, StringComparer.Ordinal);
            CSharpHlsGeneratedSourceEntryV1[] rows = set.Sources.OrderBy(row => row.Path, StringComparer.Ordinal).Select(source =>
            {
                if (!byPath.TryGetValue(source.Path, out CSharpHlsSnapshotFileV1? file))
                    throw new InvalidDataException("Attested generator output has no exact source bytes in the compiler snapshot.");
                return new CSharpHlsGeneratedSourceEntryV1(source.Path, source.HintName,
                    source.GeneratorTypeIdentity, source.AnalyzerPath, source.AnalyzerSha256, source.Sha256, file.Base64);
            }).ToArray();
            var manifest = new CSharpHlsGeneratedSourceManifestV1(
                CSharpHlsGeneratedSourceManifestV1.SchemaId, set.Observation.InputSnapshotSha256,
                set.Observation.SandboxRequestSha256, set.Observation.Evidence, set.Observation.Execution, rows);
            byte[] manifestBytes = CSharpHlsGeneratedSourceManifestV1.SerializeCanonical(manifest);
            if (!RoslynGeneratorExecutionAttestationV1Codec.VerifyBound(set.Attestation, trustedKeyId,
                    pem, expectedPublicKeySha256, set.Attestation.RequestDocumentSha256,
                    set.Observation.SandboxRequestSha256, set.Observation.InputSnapshotSha256,
                    manifestBytes, rows.Length, DateTimeOffset.UtcNow))
                throw new InvalidDataException("CWHLS1017: generator execution signature, key pin, request, input snapshot, output manifest or freshness check failed.");
        }
    }

    public static int Run(string[] args)
    {
        if (args.Length < 8 || args.Length % 2 != 0 || args[0] != "csharp-hls" || args[1] != "produce" ||
            args[2] != "--request" || args[4] != "--request-sha256" || args[6] != "--workspace")
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }
        Dictionary<string, string> optional = new(StringComparer.Ordinal);
        for (int i = 8; i < args.Length; i += 2)
            if (args[i] is not ("--generator-attestation-public-key" or "--generator-attestation-public-key-sha256" or
                    "--generator-attestation-key-id" or "--producer-image-sha256" or "--producer-source-snapshot-sha256" or
                    "--source-display-root") ||
                !optional.TryAdd(args[i], args[i + 1]))
            {
                Console.Error.WriteLine(Usage);
                return 2;
            }
        string[] attestationNames = ["--generator-attestation-public-key", "--generator-attestation-public-key-sha256", "--generator-attestation-key-id"];
        bool hasAnyAttestationOption = attestationNames.Any(optional.ContainsKey);
        bool hasAllAttestationOptions = attestationNames.All(optional.ContainsKey);
        string[] imageNames = ["--producer-image-sha256", "--producer-source-snapshot-sha256"];
        bool hasAnyImageIdentity = imageNames.Any(optional.ContainsKey);
        bool hasAllImageIdentity = imageNames.All(optional.ContainsKey);
        if (hasAnyAttestationOption != hasAllAttestationOptions || hasAnyImageIdentity != hasAllImageIdentity ||
            hasAllImageIdentity && imageNames.Any(name => !Digest(optional[name])))
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            { status = "Refused", code = "CWHLS2003", message = "Producer image identity and generator attestation options must each be supplied as complete, valid groups." }));
            return 2;
        }
        bool signedOptions = hasAllAttestationOptions;
        string? producerImageSha256 = hasAllImageIdentity ? optional["--producer-image-sha256"].ToLowerInvariant() : null;
        string? producerSourceSnapshotSha256 = hasAllImageIdentity ? optional["--producer-source-snapshot-sha256"].ToLowerInvariant() : null;
        _sourceDisplayRoot = optional.TryGetValue("--source-display-root", out string? displayRoot) && IsPortableAbsoluteRoot(displayRoot)
            ? displayRoot : null;
        if (optional.ContainsKey("--source-display-root") && _sourceDisplayRoot is null)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new
            { status = "Refused", code = "CWHLS2003", message = "Source display root must be a bounded absolute Windows, UNC or POSIX path." }));
            return 2;
        }
        string path = Path.GetFullPath(args[3]);
        try
        {
            byte[] bytes = File.ReadAllBytes(path);
            CSharpHlsRequestResultV2 parsed = CSharpHlsRequestReaderV2.Read(bytes, args[5]);
            if (parsed.Status != "Ready" || parsed.Inputs is null || parsed.Request is null)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { status = parsed.Status, code = parsed.Code, message = parsed.Message }));
                return 2;
            }
            if (!hasAllImageIdentity)
                throw new InvalidDataException("CWHLS2003: producer image and source snapshot SHA-256 pins are required for publication receipts.");
            CSharpHlsRequestV2 request = parsed.Request;
            bool hasGeneratorAttestations = request.Snapshot.GeneratorAttestation is not null ||
                ContainsProjectAttestations(request.Snapshot.ProjectReferences);
            bool schemaSupportsGeneratorAttestations = request.SchemaVersion is
                CSharpHlsRequestReaderV2.SchemaWithGeneratorAttestations or
                CSharpHlsRequestReaderV2.SchemaWithCaptureIdentity;
            if (hasGeneratorAttestations)
            {
                if (!signedOptions || !schemaSupportsGeneratorAttestations)
                    throw new InvalidDataException("CWHLS1017: request schema with generator attestations requires the externally pinned public key and key id.");
                VerifyGeneratorAttestations(request.Snapshot, optional["--generator-attestation-public-key"],
                    optional["--generator-attestation-public-key-sha256"], optional["--generator-attestation-key-id"]);
            }
            else if (request.SchemaVersion == CSharpHlsRequestReaderV2.SchemaWithGeneratorAttestations)
                throw new InvalidDataException("CWHLS1017: request schema v9 has no signed generator observation.");
            CSharpHlsRootSelectorV1 root = request.Root;
            CSharpHlsIntentV1 intent = request.Intent;
            HwToolchainIdentity toolchain = new(request.Toolchain.SdkVersion, request.Toolchain.LanguageVersion,
                CSharpHlsRequestReaderV2.Profile, request.Toolchain.BackendId, request.Toolchain.RoslynVersion);
            if (request.Toolchain.RoslynVersion != typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation)
                    .Assembly.GetName().Version?.ToString())
                throw new InvalidDataException("Pinned Roslyn version differs from the loaded compiler.");
            byte[] companionBytes = Convert.FromBase64String(request.Companion.Base64);
            CSharpHlsCompanionSetV1 companionSet = CSharpHlsCompanionResolverV1.Parse(companionBytes);
            IReadOnlyList<CSharpHlsUncompanionedIntentV1> discoveredIntents =
                CSharpHlsCompanionResolverV1.DiscoverUncompanionedIntents(parsed.Inputs, companionSet);
            if (companionSet.Roots.Count + discoveredIntents.Count > CSharpHlsDesignIndexCodecV1.MaxRoots)
                throw new InvalidDataException("Companion roots and discovered hardware-intent methods exceed the publication root bound.");
            CSharpHlsCompanionRootV1 selectedRoot = companionSet.Roots.Single(r =>
                r.MetadataType == root.MetadataType && r.Member == root.Member &&
                r.ParameterTypes.SequenceEqual(root.ParameterTypes) && r.ReturnType == root.ReturnType &&
                r.GenericArity == root.GenericArity && r.ModuleName == intent.ModuleName && r.SemanticId == intent.SemanticId);
            CSharpHlsCompanionResolutionV1 resolution = CSharpHlsCompanionResolverV1.Resolve(
                companionBytes, parsed.SnapshotDigest!, request.SourceIdentity.Repository,
                request.SourceIdentity.Commit, parsed.Inputs, toolchain);
            HardwareBindingEntry? selectedBinding = resolution.Bindings.SingleOrDefault(b => b.BindingId == selectedRoot.RootId);
            object[] rootResolution = (resolution.RootOutcomes ?? Array.Empty<CSharpHlsRootResolutionOutcomeV1>())
                .Select(o => (object)new { rootId = o.RootId,
                    symbolStatus = o.Code is "CWHLS1202" or "CWHLS1203" ? "NeedsContract" : o.Status,
                    code = o.Code, message = BoundMessage(o.Message),
                    sourcePath = o.SourcePath, start = o.Start, length = o.Length,
                    selected = o.RootId == selectedRoot.RootId })
                .Concat(discoveredIntents.Select(o => (object)new { rootId = o.RootId,
                    symbolStatus = "NeedsContract", code = o.Code,
                    message = BoundMessage(o.Code == "CWHLS1203"
                        ? "HwIgnore requires a non-empty explicit reason; the declaration remains visible: " + o.MetadataType + "." + o.Member
                        : o.IntentAttribute.Contains("HwIgnore", StringComparison.Ordinal)
                            ? "HwIgnore exclusion remains visible with reason: " + o.IgnoreReason
                            : "Explicit " + o.IntentAttribute + " hardware intent has no exact companion; a profile-specific contract is required."),
                    sourcePath = o.SourcePath, start = (int?)o.DeclarationStart, length = (int?)o.DeclarationLength,
                    selected = false })).ToArray();
            if (selectedBinding is null)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { status = "NeedsContract", code = resolution.RootOutcomes?
                    .SingleOrDefault(o => o.RootId == selectedRoot.RootId)?.Code ?? resolution.Code,
                    selectedRoot = selectedRoot.RootId, rootResolution, diagnostics = resolution.Diagnostics }));
                return 2;
            }
            HardwareBindingEntry binding = selectedBinding;
            HardwareSourceRequest sourceRequest = parsed.Inputs.CreateRequest(toolchain, parsed.RootSelector!);
            HardwareFrontendResult result = new BoundedRoslynHardwareFrontend(parsed.Inputs).Extract(sourceRequest, binding);
            if (result.Admission.Verdict != HwAdmissionVerdict.Admitted || result.CandidateDesign is null)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { status = "NeedsContract", code = "CWHLS2001",
                    diagnostics = result.Admission.Diagnostics, snapshotDigest = parsed.SnapshotDigest, rootResolution }));
                return 2;
            }
            HwValidationResult validated = new FailClosedHardwareIrValidator().Validate(result.CandidateDesign);
            if (!validated.Accepted || validated.Validated is null)
            {
                Console.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS2002", diagnostics = validated.Diagnostics }));
                return 2;
            }
            var canonicalSerializer = new CanonicalHwirSerializer();
            CSharpHlsRtlAttemptV1 rtlAttempt = EmitSelectedRootRtl(validated.Validated, request.Toolchain);
            var bindingById = resolution.Bindings.ToDictionary(b => b.BindingId, StringComparer.Ordinal);
            var symbolOutcomeById = (resolution.RootOutcomes ?? Array.Empty<CSharpHlsRootResolutionOutcomeV1>())
                .ToDictionary(o => o.RootId, StringComparer.Ordinal);
            List<CSharpHlsDesignIndexEntryV1> designIndexEntries = [];
            List<StudioSupplementArtifact> designArtifacts = [];
            Dictionary<string, CSharpHlsRtlAttemptV1> rootRtlAttempts = new(StringComparer.Ordinal);
            Dictionary<string, HwValidatedDesign> rootValidatedDesigns = new(StringComparer.Ordinal);
            Dictionary<string, IReadOnlyList<string>> rootSourceDependencies = new(StringComparer.Ordinal)
            {
                [binding.BindingId] = result.OwnedBodySourcePaths ?? []
            };
            foreach (CSharpHlsCompanionRootV1 companionRoot in companionSet.Roots.OrderBy(r => r.RootId, StringComparer.Ordinal))
            {
                if (!bindingById.TryGetValue(companionRoot.RootId, out HardwareBindingEntry? rootBinding))
                {
                    CSharpHlsRootResolutionOutcomeV1 symbolOutcome = symbolOutcomeById[companionRoot.RootId];
                    bool needsContract = symbolOutcome.Code is "CWHLS1202" or "CWHLS1203";
                    designIndexEntries.Add(new(companionRoot.RootId, needsContract ? "NeedsContract" : "Refused",
                        symbolOutcome.Code, BoundMessage(symbolOutcome.Message),
                        null, companionRoot.SourcePath, companionRoot.SourceSha256, companionRoot.DeclarationStart,
                        companionRoot.DeclarationLength, companionRoot.ModuleName, null, null, null, null,
                        Diagnostics: [new(symbolOutcome.Code, needsContract ? "Warning" : "Error", BoundMessage(symbolOutcome.Message),
                            symbolOutcome.SourcePath ?? companionRoot.SourcePath,
                            symbolOutcome.Start ?? companionRoot.DeclarationStart,
                            symbolOutcome.Length ?? companionRoot.DeclarationLength)],
                        SourceHwirMappings: []));
                    continue;
                }

                HardwareFrontendResult rootResult;
                HwValidatedDesign rootValidated;
                if (rootBinding.BindingId == binding.BindingId)
                {
                    rootResult = result;
                    rootValidated = validated.Validated;
                }
                else
                {
                    string selector = rootBinding.Source.Type + "." + rootBinding.Source.Member + "(" +
                        string.Join(",", rootBinding.Source.ParameterTypes) + "):" + rootBinding.Source.ReturnType;
                    HardwareSourceRequest rootRequest = parsed.Inputs.CreateRequest(toolchain, selector);
                    rootResult = new BoundedRoslynHardwareFrontend(parsed.Inputs).Extract(rootRequest, rootBinding);
                    rootSourceDependencies[companionRoot.RootId] = rootResult.OwnedBodySourcePaths ?? [];
                    if (rootResult.Admission.Verdict != HwAdmissionVerdict.Admitted || rootResult.CandidateDesign is null)
                    {
                        string detail = string.Join(" | ", rootResult.Admission.Diagnostics.Take(
                            CSharpHlsDesignIndexCodecV1.MaxDiagnosticsPerRoot).Select(d => d.Message));
                        CSharpHlsDesignDiagnosticV1[] diagnostics = BoundDiagnostics(rootResult.Admission.Diagnostics, out bool admissionDiagnosticsTruncated);
                        designIndexEntries.Add(new(companionRoot.RootId, "NeedsContract", "CWHLS2001",
                            BoundMessage(detail), rootBinding.Source.SymbolDigest, companionRoot.SourcePath,
                            companionRoot.SourceSha256, companionRoot.DeclarationStart, companionRoot.DeclarationLength,
                            companionRoot.ModuleName, null, null, null, null,
                            Diagnostics: diagnostics, DiagnosticsTruncated: admissionDiagnosticsTruncated,
                            SourceHwirMappings: []));
                        continue;
                    }
                    HwValidationResult rootValidation = new FailClosedHardwareIrValidator().Validate(rootResult.CandidateDesign);
                    if (!rootValidation.Accepted || rootValidation.Validated is null)
                    {
                        string detail = string.Join(" | ", rootValidation.Diagnostics.Take(
                            CSharpHlsDesignIndexCodecV1.MaxDiagnosticsPerRoot).Select(d => d.Message));
                        CSharpHlsDesignDiagnosticV1[] diagnostics = BoundDiagnostics(rootValidation.Diagnostics, out bool validationDiagnosticsTruncated);
                        designIndexEntries.Add(new(companionRoot.RootId, "Refused", "CWHLS2002",
                            BoundMessage(detail), rootBinding.Source.SymbolDigest, companionRoot.SourcePath,
                            companionRoot.SourceSha256, companionRoot.DeclarationStart, companionRoot.DeclarationLength,
                            companionRoot.ModuleName, null, null, null, null,
                            Diagnostics: diagnostics, DiagnosticsTruncated: validationDiagnosticsTruncated,
                            SourceHwirMappings: []));
                        continue;
                    }
                    rootValidated = rootValidation.Validated;
                }

                CSharpHlsRtlAttemptV1 rootRtlAttempt = rootBinding.BindingId == binding.BindingId
                    ? rtlAttempt : EmitSelectedRootRtl(rootValidated, request.Toolchain);
                rootRtlAttempts[companionRoot.RootId] = rootRtlAttempt;
                rootValidatedDesigns[companionRoot.RootId] = rootValidated;
                byte[] canonicalHwir = canonicalSerializer.Serialize(rootValidated);
                string canonicalHwirSha256 = Sha(canonicalHwir);
                (string Status, CSharpHlsSourceHwirMappingV1[] Rows, int Omitted) sourceHwirMap =
                    BuildSourceHwirMappings(request, parsed, rootValidated, rootResult, canonicalHwirSha256);
                string rootArtifactSuffix = Sha(System.Text.Encoding.UTF8.GetBytes(companionRoot.RootId))[..32];
                string rootArtifactId = "csharp-hls-design-" + rootArtifactSuffix;
                string rootArtifactFile = rootArtifactId + ".hwir.json";
                string artifactSha = canonicalHwirSha256;
                designArtifacts.Add(new(rootArtifactId, StudioArtifactKind.HardwareIr, rootArtifactFile,
                    canonicalHwir, artifactSha));
                designIndexEntries.Add(new(companionRoot.RootId, "CandidateHwirPublished", "CWHLS0000", "Scalar HWIR candidate validated.",
                    rootBinding.Source.SymbolDigest, companionRoot.SourcePath, companionRoot.SourceSha256,
                    companionRoot.DeclarationStart, companionRoot.DeclarationLength, companionRoot.ModuleName,
                    rootArtifactId, artifactSha, artifactSha, rootValidated.CanonicalDigest,
                    Diagnostics: BoundDiagnostics(rootValidated.Diagnostics, out bool publishedDiagnosticsTruncated),
                    DiagnosticsTruncated: publishedDiagnosticsTruncated,
                    SourceHwirMappingStatus: sourceHwirMap.Status, SourceHwirMappings: sourceHwirMap.Rows,
                    SourceHwirMappingsOmitted: sourceHwirMap.Omitted));
            }
            string? backendRootId = rootRtlAttempts.TryGetValue(binding.BindingId,
                    out CSharpHlsRtlAttemptV1? defaultRtlAttempt) &&
                defaultRtlAttempt.Status == "CandidateOnly" && defaultRtlAttempt.Backend is not null
                    ? binding.BindingId : null;
            List<StudioSupplementArtifact> rtlSupplements = [];
            foreach ((string rootId, CSharpHlsRtlAttemptV1 attempt) in rootRtlAttempts
                .Where(pair => pair.Value.Status == "CandidateOnly" && pair.Value.Backend is not null)
                .OrderBy(pair => pair.Key, StringComparer.Ordinal))
            {
                if (rootId == backendRootId) continue;
                RtlSourceFile rtlFile = attempt.Backend!.Files.Single();
                byte[] rtlBytes = System.Text.Encoding.UTF8.GetBytes(rtlFile.Content);
                string artifactId = RtlSupplementArtifactId(rootId);
                rtlSupplements.Add(new(artifactId, StudioArtifactKind.SystemVerilog,
                    artifactId + ".sv", rtlBytes, Sha(rtlBytes)));
            }
            bool anyRtlCandidate = rootRtlAttempts.Values.Any(a => a.Status == "CandidateOnly" && a.Backend is not null);
            bool anyRtlRefusal = rootRtlAttempts.Values.Any(a => a.Status == "Refused");
            string stageRtlMessage = anyRtlCandidate
                ? $"Pinned firtool emitted candidate RTL for {rootRtlAttempts.Values.Count(a => a.Status == "CandidateOnly")} independent roots; source locations are candidate metadata."
                : anyRtlRefusal
                    ? "Pinned firtool refused all attempted scalar roots; validated HWIR remains published."
                    : "No qualified firtool execution was available; RTL was not run.";
            for (int i = 0; i < designIndexEntries.Count; i++)
            {
                CSharpHlsDesignIndexEntryV1 entry = designIndexEntries[i];
                if (rootRtlAttempts.TryGetValue(entry.RootId, out CSharpHlsRtlAttemptV1? rootRtl))
                {
                    bool hasRtl = rootRtl.Status == "CandidateOnly" && rootRtl.Backend is not null;
                    string? artifactId = hasRtl
                        ? entry.RootId == backendRootId ? "rtl-000" : RtlSupplementArtifactId(entry.RootId)
                        : null;
                    string? artifactSha = !hasRtl ? null : entry.RootId == backendRootId
                        ? rootRtl.Backend!.Files.Single().Sha256
                        : rtlSupplements.Single(a => a.Id == artifactId).Sha256;
                    designIndexEntries[i] = entry with
                    {
                        RtlStatus = rootRtl.Status,
                        RtlMapping = "Unmapped",
                        RtlArtifactId = artifactId,
                        RtlArtifactSha256 = artifactSha,
                        RtlCode = rootRtl.Code,
                        RtlMessage = BoundMessage(rootRtl.Message),
                        Message = BoundMessage("Scalar HWIR candidate validated; RTL status: " + rootRtl.Status + ".")
                    };
                }
                else if (entry.RtlCode == "CWHLS2100")
                    designIndexEntries[i] = entry with
                    {
                        RtlCode = "CWHLS2102",
                        RtlMessage = "RTL was not attempted for this non-default root."
                    };
            }
            foreach (CSharpHlsUncompanionedIntentV1 discovered in discoveredIntents)
            {
                string message = discovered.Code == "CWHLS1203"
                    ? BoundMessage("HwIgnore requires a non-empty explicit reason; the declaration remains visible: " + discovered.MetadataType + "." + discovered.Member)
                    : BoundMessage(discovered.IntentAttribute.Contains("HwIgnore", StringComparison.Ordinal)
                        ? "HwIgnore exclusion remains visible with reason: " + discovered.IgnoreReason
                        : "Explicit " + discovered.IntentAttribute + " hardware intent has no exact companion; a profile-specific contract is required.");
                designIndexEntries.Add(new(discovered.RootId, "NeedsContract", discovered.Code, message,
                    null, discovered.SourcePath, discovered.SourceSha256, discovered.DeclarationStart,
                    discovered.DeclarationLength, discovered.ModuleName, null, null, null, null,
                    RtlCode: "CWHLS2102", RtlMessage: "RTL was not attempted because this root needs a supported profile contract.",
                    Diagnostics: [new(discovered.Code, "Warning", message, discovered.SourcePath,
                        discovered.DeclarationStart, discovered.DeclarationLength)], SourceHwirMappings: []));
            }
            CSharpHlsRtlLocationMapV1 rtlLocationMap = BuildRtlLocationMap(request, parsed,
                designIndexEntries, rootRtlAttempts, rootValidatedDesigns);
            HashSet<string> exactLocationRoots = rtlLocationMap.Roots
                .Where(row => row.Status == "ExactLocationCandidate")
                .Select(row => row.RootId).ToHashSet(StringComparer.Ordinal);
            for (int i = 0; i < designIndexEntries.Count; i++)
                designIndexEntries[i] = designIndexEntries[i] with
                { RtlMapping = exactLocationRoots.Contains(designIndexEntries[i].RootId) ? "ExactLocationCandidate" : "Unmapped" };
            byte[] rtlLocationMapBytes = CSharpHlsRtlLocationMapCodecV1.Serialize(rtlLocationMap);
            designArtifacts.Add(new(CSharpHlsRtlLocationMapCodecV1.ArtifactId,
                StudioArtifactKind.CandidateRunProvenance, CSharpHlsRtlLocationMapCodecV1.FileName,
                rtlLocationMapBytes, Sha(rtlLocationMapBytes)));
            var designIndex = new CSharpHlsDesignIndexV1(CSharpHlsDesignIndexCodecV1.Schema,
                parsed.SnapshotDigest!, request.Companion.Sha256, binding.BindingId,
                designIndexEntries.Select(entry => entry with
                { SourceHwirMappings = entry.SourceHwirMappings ?? [] }).ToArray());
            byte[] designIndexBytes = CSharpHlsDesignIndexCodecV1.Serialize(designIndex);
            string designIndexSha = Sha(designIndexBytes);
            byte[] sourceClassificationBytes = CreateSourceClassification(request, parsed, companionSet,
                rootSourceDependencies, discoveredIntents);
            designArtifacts.Add(new("csharp-hls-source-classification", StudioArtifactKind.CandidateRunProvenance,
                "csharp-hls-source-classification.json", sourceClassificationBytes, Sha(sourceClassificationBytes)));
            designArtifacts.Add(new("csharp-hls-design-index", StudioArtifactKind.CandidateRunProvenance,
                "csharp-hls-design-index.json", designIndexBytes, designIndexSha));
            CompilationStageRecord[] stages = Enum.GetValues<CompilationStage>().Select(stage =>
                new CompilationStageRecord(stage, stage switch
                {
                    CompilationStage.BindingAuthorization or CompilationStage.SymbolResolution or
                    CompilationStage.SourceAdmission or CompilationStage.HardwareIrValidation => CompilationStageStatus.Completed,
                    CompilationStage.RtlEmission when anyRtlCandidate => CompilationStageStatus.Completed,
                    CompilationStage.RtlEmission when anyRtlRefusal => CompilationStageStatus.Refused,
                    _ => CompilationStageStatus.NotRun
                }, stage switch
                {
                    CompilationStage.BindingAuthorization => "Explicit request intent; candidate only.",
                    CompilationStage.SymbolResolution => "Exact Roslyn overload resolved from pinned source bytes.",
                    CompilationStage.SourceAdmission => "Bounded scalar frontend admitted source-owned body.",
                    CompilationStage.HardwareIrValidation => "Fail-closed HWIR validation completed.",
                    CompilationStage.RtlEmission => stageRtlMessage,
                    _ => "Not run by the C# HLS candidate producer."
                })).ToArray();
            var publication = new StudioCompilerPublicationRequest("csharp-hls-" + intent.SemanticId,
                "C# HLS candidate " + intent.ModuleName, "csharp-hls-" + parsed.SnapshotDigest![..12],
                validated.Validated, new HwTargetDescription(request.Target.Name, request.Target.Family,
                    request.Target.Backend, ToolchainDigest: anyRtlCandidate
                        ? request.Toolchain.CirctExecutableSha256 : null), stages, Backend: rtlAttempt.Backend,
                Supplements: CreateSourceSupplements(request, parsed, result.SourceMaps).Concat(designArtifacts)
                    .Concat(rtlSupplements).ToArray(),
                SourceDigest: parsed.SnapshotDigest);
            StudioPublicationReceipt receipt = new StudioSnapshotPublisher().PublishAsync(
                publication, Path.GetFullPath(args[7])).GetAwaiter().GetResult();
            byte[] hwir = new CanonicalHwirSerializer().Serialize(validated.Validated);
            byte[] manifestBytes = File.ReadAllBytes(receipt.StableManifestPath);
            string manifestSha = Sha(manifestBytes);
            using JsonDocument manifest = JsonDocument.Parse(manifestBytes);
            JsonElement artifacts = manifest.RootElement.GetProperty("artifacts");
            string ArtifactSha(string id)
            {
                JsonElement artifact = artifacts.EnumerateArray().Single(a => a.GetProperty("id").GetString() == id);
                string relative = artifact.GetProperty("relativePath").GetString()!;
                byte[] artifactBytes = File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(receipt.StableManifestPath)!, relative));
                string actual = Sha(artifactBytes);
                if (!string.Equals(actual, artifact.GetProperty("sha256").GetString(), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Published artifact changed before receipt creation: " + id);
                return actual;
            }
            string hwirPreviewSha = ArtifactSha("hwir");
            string sourceMapSha = ArtifactSha("source-map");
            string publishedDesignIndexSha = ArtifactSha("csharp-hls-design-index");
            string sourceClassificationSha = ArtifactSha("csharp-hls-source-classification");
            string? selectedRtlArtifactId = rootRtlAttempts.TryGetValue(binding.BindingId,
                out CSharpHlsRtlAttemptV1? selectedRtl) && selectedRtl.Status == "CandidateOnly"
                ? binding.BindingId == backendRootId ? "rtl-000" : RtlSupplementArtifactId(binding.BindingId)
                : null;
            string? rtlArtifactSha = selectedRtlArtifactId is null ? null : ArtifactSha(selectedRtlArtifactId);
            Console.WriteLine(JsonSerializer.Serialize(new { status = "CandidateOnly", code = "CWHLS0000",
                snapshotDigest = parsed.SnapshotDigest, hwirSha256 = Convert.ToHexString(SHA256.HashData(hwir)).ToLowerInvariant(),
                publication = receipt.StableManifestPath, studioSnapshot = receipt.SnapshotDigest,
                receipt = new { schema = "circuitweave.csharp-hls-receipt/v1", status = "CandidateOnly",
                    requestSha256 = Sha(bytes), snapshotSha256 = parsed.SnapshotDigest,
                    captureSha256 = request.CaptureSha256,
                    companionSha256 = request.Companion.Sha256, profileId = request.ProfileId,
                    configuration = request.Configuration, targetFramework = request.Snapshot.TargetFramework,
                    producerVersion = typeof(CSharpHlsProduceCommand).Assembly.GetName().Version?.ToString() ?? "0.0.0.0",
                    producerImageSha256, producerSourceSnapshotSha256,
                    toolchain = new { sdkVersion = request.Toolchain.SdkVersion,
                        languageVersion = request.Toolchain.LanguageVersion, roslynVersion = request.Toolchain.RoslynVersion,
                        backendId = request.Toolchain.BackendId,
                        firtoolVersion = rtlAttempt.Status == "CandidateOnly" ? "1.160.0" : null,
                        firtoolSha256 = rtlAttempt.CirctExecutableSha256 },
                    root = new { id = binding.BindingId, selector = parsed.RootSelector,
                        symbolIdentitySha256 = binding.Source.SymbolDigest, sourcePath = binding.Source.Path,
                        sourceSha256 = binding.Source.SourceDigest, module = intent.ModuleName },
                    sourceIdentity = new { repository = request.SourceIdentity.Repository, commit = request.SourceIdentity.Commit },
                    generatedSources = EnumerateGeneratedSources(request.Snapshot).Select(entry =>
                    {
                        CSharpHlsGeneratedSourceV1 source = entry.Source;
                        return new { path = entry.Path, sha256 = source.Sha256, hintName = source.HintName,
                        generatorTypeIdentity = source.GeneratorTypeIdentity, analyzerPath = source.AnalyzerPath,
                        analyzerSha256 = source.AnalyzerSha256, inputSnapshotSha256 = source.InputSnapshotSha256,
                        sandboxRequestSha256 = source.SandboxRequestSha256,
                        evidence = source.Evidence, execution = source.Execution };
                    }).ToArray(),
                    generatorObservations = EnumerateGeneratorObservations(request.Snapshot).Select(row => new
                    {
                        projectId = row.ProjectId,
                        inputSnapshotSha256 = row.Observation.InputSnapshotSha256,
                        sandboxRequestSha256 = row.Observation.SandboxRequestSha256,
                        generatedSourceCount = row.Observation.GeneratedSourceCount,
                        evidence = row.Observation.Evidence, execution = row.Observation.Execution
                    }).ToArray(),
                    rootResolution,
                    designIndex = new { schema = CSharpHlsDesignIndexCodecV1.Schema,
                        artifactId = "csharp-hls-design-index", sha256 = publishedDesignIndexSha,
                        defaultRootId = designIndex.DefaultRootId,
                        roots = designIndex.Roots.Select(r => new { rootId = r.RootId, status = r.Status, code = r.Code,
                            designArtifactId = r.DesignArtifactId, designArtifactSha256 = r.DesignArtifactSha256,
                            canonicalHwirSha256 = r.CanonicalHwirSha256, validatorDigest = r.ValidatorDigest,
                            sourceHwirMappingStatus = r.SourceHwirMappingStatus,
                            sourceHwirMappingCount = r.SourceHwirMappings.Count,
                            sourceHwirMappingsOmitted = r.SourceHwirMappingsOmitted,
                            rtlStatus = r.RtlStatus, rtlMapping = r.RtlMapping, rtlCode = r.RtlCode,
                            rtlArtifactId = r.RtlArtifactId, rtlArtifactSha256 = r.RtlArtifactSha256,
                            diagnosticCount = r.Diagnostics.Count, diagnosticsTruncated = r.DiagnosticsTruncated }) },
                    sourceClassification = new { schema = CSharpHlsSourceClassificationCodecV1.Schema,
                        artifactId = "csharp-hls-source-classification", sha256 = sourceClassificationSha,
                        fileCount = EnumerateCapturedSources(request.Snapshot).Count },
                    hwir = new { canonicalSha256 = Convert.ToHexString(SHA256.HashData(hwir)).ToLowerInvariant(),
                        validatorDigest = validated.Validated.CanonicalDigest, artifactId = "hwir", previewSha256 = hwirPreviewSha },
                    sourceMap = new { artifactId = "source-map", previewSha256 = sourceMapSha, disposition = "Partial" },
                    rtl = new { status = rtlAttempt.Status, code = rtlAttempt.Code, message = BoundMessage(rtlAttempt.Message),
                        mapping = designIndex.Roots.Single(r => r.RootId == binding.BindingId).RtlMapping,
                        artifactId = selectedRtlArtifactId,
                        sha256 = rtlArtifactSha,
                        firtoolSha256 = rtlAttempt.CirctExecutableSha256, mlirSha256 = rtlAttempt.MlirSha256,
                        fileListSha256 = rtlAttempt.WorkspaceReceipt?.FileListSha256,
                        versionAuditSha256 = rtlAttempt.WorkspaceReceipt?.VersionAuditSha256,
                        exportAuditSha256 = rtlAttempt.WorkspaceReceipt?.ExportAuditSha256 },
                    verification = new { status = "NotRun", independentlyVerified = false },
                    manifestSha256 = manifestSha, studioSnapshotSha256 = receipt.SnapshotDigest },
                sourceMaps = result.SourceMaps, independentlyVerified = false,
                rtlEmitted = anyRtlCandidate }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS2003", message = ex.Message }));
            return 2;
        }
    }

    private sealed record CSharpHlsRtlAttemptV1(string Status, string Code, string Message,
        HardwareBackendResult? Backend = null, string? CirctExecutableSha256 = null,
        string? MlirSha256 = null, CirctCandidateWorkspace.Receipt? WorkspaceReceipt = null);

    private static string RtlSupplementArtifactId(string rootId) =>
        "csharp-hls-rtl-" + Sha(System.Text.Encoding.UTF8.GetBytes(rootId))[..32];

    private static CSharpHlsRtlAttemptV1 EmitSelectedRootRtl(HwValidatedDesign design,
        CSharpHlsToolchainV1 toolchain)
    {
        if (toolchain.CirctExecutablePath is null || toolchain.CirctExecutableSha256 is null)
            return new("NotRun", "CWHLS2100", "No qualified firtool pin was supplied.");
        if (!OperatingSystem.IsLinux())
            return new("NotRun", "CWHLS2101", "The qualified firtool candidate path requires a supported Linux host.");

        // The general HWIR validator admits profiles the scalar CIRCT lowerer
        // does not. Re-admit here and pass that validator's digest-bearing
        // value to the lowerer, which independently repeats the same check.
        HwValidationResult scalarValidation = new ScalarCombinationalHardwareIrValidator()
            .Validate(design.Design);
        if (!scalarValidation.Accepted || scalarValidation.Validated is null)
            return new("Refused", "CWHLS2102",
                "Selected root is outside hwp-scalar-v1: " +
                BoundMessage(string.Join("; ", scalarValidation.Diagnostics.Select(d => d.Code + " " + d.Message))));
        design = scalarValidation.Validated;

        string tempRoot = Path.GetFullPath(Path.GetTempPath());
        string workspace = Path.GetFullPath(Path.Combine(tempRoot, "cw-hls-circt-" + Guid.NewGuid().ToString("N")));
        string tempPrefix = tempRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
        if (!workspace.StartsWith(tempPrefix, StringComparison.Ordinal))
            return new("Refused", "CWHLS2103", "Temporary CIRCT workspace escaped the system temporary root.");
        Directory.CreateDirectory(workspace);
        try
        {
            EnsureNoReparse(workspace);
            var bridge = new PinnedProcessToolBridge(
                [new PinnedTool("firtool", toolchain.CirctExecutablePath, toolchain.CirctExecutableSha256)],
                new ToolBridgeSecurityOptions { MaxConcurrentProcesses = 1, MaximumTimeout = TimeSpan.FromMinutes(2) });
            CirctScalarCandidateArtifacts emitted = new CirctScalarCandidateEmitter(bridge)
                .EmitCandidateAsync(design, workspace, "firtool").GetAwaiter().GetResult();
            CirctCandidateWorkspace.Receipt materialized = CirctCandidateWorkspace.Materialize(design,
                emitted, workspace);
            CirctCandidateWorkspace.RecheckAgainstDesign(design, materialized, workspace);
            return new("CandidateOnly", "CWHLS0000", "Pinned firtool 1.160.0 emitted candidate RTL; source locations are candidate metadata.",
                materialized.CandidateRtl, emitted.CirctExecutableSha256, emitted.MlirSha256, materialized);
        }
        catch (CirctScalarCandidateException ex)
        {
            return new("Refused", ex.Code, BoundMessage(ex.Message));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            InvalidOperationException or TimeoutException or System.ComponentModel.Win32Exception)
        {
            return new("Refused", "CWHLS2104", BoundMessage("Pinned firtool emission failed: " + ex.Message));
        }
        finally
        {
            EnsureNoReparse(workspace);
            Directory.Delete(workspace, recursive: true);
        }
    }

    private static void EnsureNoReparse(string path)
    {
        DirectoryInfo? current = new(Path.GetFullPath(path));
        while (current is not null)
        {
            if ((current.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Reparse point in temporary CIRCT workspace: " + path);
            current = current.Parent;
        }
    }

    private static string BoundMessage(string value) => value.Length <= CSharpHlsDesignIndexCodecV1.MaxDiagnosticMessageLength
        ? value : value[..(CSharpHlsDesignIndexCodecV1.MaxDiagnosticMessageLength - 1)] + "…";

    private static CSharpHlsDesignDiagnosticV1[] BoundDiagnostics(IEnumerable<HwDiagnostic> diagnostics,
        out bool truncated)
    {
        truncated = false;
        List<HwDiagnostic> bounded = [];
        foreach (HwDiagnostic diagnostic in diagnostics)
        {
            if (bounded.Count == CSharpHlsDesignIndexCodecV1.MaxDiagnosticsPerRoot)
            {
                truncated = true;
                break;
            }
            bounded.Add(diagnostic);
        }
        return bounded.Select(d => new CSharpHlsDesignDiagnosticV1(d.Code, d.Severity.ToString(),
                BoundMessage(d.Message), d.SourcePath, d.Start, d.Length))
            .OrderBy(d => d.SourcePath, StringComparer.Ordinal).ThenBy(d => d.Start)
            .ThenBy(d => d.Code, StringComparer.Ordinal).ThenBy(d => d.Message, StringComparer.Ordinal).ToArray();
    }

    private static string Sha(byte[] value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();

    private static bool Digest(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static CSharpHlsRtlLocationMapV1 BuildRtlLocationMap(CSharpHlsRequestV2 request,
        CSharpHlsRequestResultV2 parsed, IReadOnlyList<CSharpHlsDesignIndexEntryV1> roots,
        IReadOnlyDictionary<string, CSharpHlsRtlAttemptV1> rtlAttempts,
        IReadOnlyDictionary<string, HwValidatedDesign> validatedDesigns)
    {
        Dictionary<string, CapturedSourceEntry> sources = EnumerateCapturedSources(request.Snapshot)
            .ToDictionary(source => source.Path, StringComparer.Ordinal);
        List<CSharpHlsRtlLocationRowV1> rows = [];
        foreach (CSharpHlsDesignIndexEntryV1 root in roots.OrderBy(item => item.RootId, StringComparer.Ordinal))
        {
            CSharpHlsRtlLocationRowV1 Unmapped(string why) => new(root.RootId, "Unmapped", BoundMessage(why),
                null, null, null, null, null, null, null, null, null, null, null,
                null, null, null, null, null, null);
            if (IsSdkGeneratedSource(root.SourcePath))
            {
                rows.Add(Unmapped("SDK-generated source has no editable project source location."));
                continue;
            }
            if (root.Status != "CandidateHwirPublished" || root.RtlStatus != "CandidateOnly" ||
                root.RtlArtifactId is null || root.RtlArtifactSha256 is null ||
                !rtlAttempts.TryGetValue(root.RootId, out CSharpHlsRtlAttemptV1? attempt) ||
                attempt.Backend is null || !validatedDesigns.TryGetValue(root.RootId, out HwValidatedDesign? validated))
            {
                rows.Add(Unmapped("Root, RTL or validated HWIR is unavailable."));
                continue;
            }

            HwModule module = validated.Design.Modules.Single();
            HwOutputDriveNode[] drives = module.Nodes.OfType<HwOutputDriveNode>().ToArray();
            if (drives.Length != 1 || module.Origin is not { } moduleOrigin ||
                drives[0].Origin is not { } outputOrigin ||
                !SameRootOrigin(moduleOrigin, outputOrigin) ||
                root.SymbolIdentitySha256 != moduleOrigin.IdentityDigest ||
                moduleOrigin.Path != root.SourcePath || moduleOrigin.Assembly is null ||
                moduleOrigin.SpanStart is not int spanStart || moduleOrigin.SpanLength is not int spanLength ||
                moduleOrigin.Line is not int sourceLine || moduleOrigin.Column is not int sourceColumn ||
                !sources.TryGetValue(moduleOrigin.Path, out CapturedSourceEntry? source) ||
                source.File.Sha256 != root.SourceSha256 ||
                !string.Equals(source.File.Sha256, Sha(Convert.FromBase64String(source.File.Base64)), StringComparison.OrdinalIgnoreCase))
            {
                rows.Add(Unmapped("Root source span or HWIR output origin is absent or ambiguous."));
                continue;
            }

            string sourceText;
            try { sourceText = PinnedRoslynCandidateInputs.DecodeUtf8Source(Convert.FromBase64String(source.File.Base64)); }
            catch (Exception error) when (error is FormatException or InvalidDataException or ArgumentException)
            { rows.Add(Unmapped("Captured source bytes cannot be decoded for span binding.")); continue; }
            if (spanStart < 0 || spanLength < 1 || spanStart > sourceText.Length || spanLength > sourceText.Length - spanStart)
            {
                rows.Add(Unmapped("Root source span is outside the captured source."));
                continue;
            }
            string sourceSpanSha = Sha(System.Text.Encoding.UTF8.GetBytes(sourceText.Substring(spanStart, spanLength)));
            RtlSourceFile[] rtlFiles = attempt.Backend.Files.ToArray();
            if (rtlFiles.Length != 1 || !string.Equals(rtlFiles[0].Sha256, root.RtlArtifactSha256, StringComparison.OrdinalIgnoreCase) ||
                !string.Equals(Sha(System.Text.Encoding.UTF8.GetBytes(rtlFiles[0].Content)), root.RtlArtifactSha256, StringComparison.OrdinalIgnoreCase) ||
                !TryFindRtlAssignmentLocation(rtlFiles[0].Content, drives[0].OutputPort, outputOrigin,
                    out int rtlLine, out int rtlColumn))
            {
                rows.Add(Unmapped("Pinned backend output has no unique assignment with the exact source location."));
                continue;
            }

            rows.Add(new(root.RootId, "ExactLocationCandidate", null,
                root.SymbolIdentitySha256, moduleOrigin.Path, source.File.Sha256,
                spanStart, spanLength, sourceSpanSha, sourceLine, sourceColumn,
                root.DesignArtifactId, root.CanonicalHwirSha256, module.Id + ":" + drives[0].Id,
                root.RtlArtifactId, root.RtlArtifactSha256, module.Name, drives[0].OutputPort,
                rtlLine, rtlColumn));
        }
        return new(CSharpHlsRtlLocationMapCodecV1.Schema, parsed.SnapshotDigest!,
            request.Companion.Sha256, rows);
    }

    private static bool SameRootOrigin(HwSourceOrigin left, HwSourceOrigin right) =>
        left.Repository == right.Repository && left.Commit == right.Commit && left.Path == right.Path &&
        left.Assembly == right.Assembly && left.Type == right.Type && left.Member == right.Member &&
        left.IdentityDigest == right.IdentityDigest && left.SpanStart == right.SpanStart &&
        left.SpanLength == right.SpanLength;

    private static bool TryFindRtlAssignmentLocation(string rtl, string signal, HwSourceOrigin origin,
        out int rtlLine, out int rtlColumn)
    {
        rtlLine = 0;
        rtlColumn = 0;
        if (string.IsNullOrWhiteSpace(rtl) || rtl.Length > 1_048_576 ||
            string.IsNullOrWhiteSpace(origin.Path) || origin.Line is not int sourceLine ||
            origin.Column is not int sourceColumn || origin.Path.Contains('"') || origin.Path.Contains('\\'))
            return false;
        string[] lines = rtl.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        Regex assignment = new(@"^\s*assign\s+" + Regex.Escape(signal) + @"\s*=", RegexOptions.CultureInvariant);
        List<(int Line, int Column, string Text)> matches = [];
        for (int i = 0; i < lines.Length; i++)
        {
            Match match = assignment.Match(lines[i]);
            if (match.Success) matches.Add((i + 1, match.Index + lines[i][match.Index..].IndexOf("assign", StringComparison.Ordinal) + 1, lines[i]));
        }
        if (matches.Count != 1) return false;
        string row = matches[0].Text;
        int commentStart = row.IndexOf("//", StringComparison.Ordinal);
        if (commentStart < 0) return false;
        string comment = row[(commentStart + 2)..];
        string token = origin.Path + ":" + sourceLine.ToString(System.Globalization.CultureInfo.InvariantCulture) + ":";
        int tokenAt = comment.IndexOf(token, StringComparison.Ordinal);
        if (tokenAt < 0 || comment.IndexOf(token, tokenAt + token.Length, StringComparison.Ordinal) >= 0) return false;
        string columns = comment[(tokenAt + token.Length)..].TrimStart();
        if (columns.StartsWith('{'))
        {
            int end = columns.IndexOf('}');
            if (end < 0) return false;
            int[] parsed = columns[1..end].Split(',', StringSplitOptions.TrimEntries)
                .Select(value => int.TryParse(value, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int column) ? column : -1).ToArray();
            if (parsed.Contains(sourceColumn) == false) return false;
        }
        else
        {
            string digits = new(columns.TakeWhile(char.IsAsciiDigit).ToArray());
            if (!int.TryParse(digits, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int column) || column != sourceColumn)
                return false;
        }
        rtlLine = matches[0].Line;
        rtlColumn = matches[0].Column;
        return true;
    }

    private static (string Status, CSharpHlsSourceHwirMappingV1[] Rows, int Omitted) BuildSourceHwirMappings(
        CSharpHlsRequestV2 request, CSharpHlsRequestResultV2 parsed,
        HwValidatedDesign design, HardwareFrontendResult frontend, string canonicalHwirSha256)
    {
        List<(string Kind, string Id, HwSourceOrigin? Origin)> elements = [];
        foreach (HwModule module in design.Design.Modules.OrderBy(m => m.Id, StringComparer.Ordinal))
        {
            elements.Add(("module", module.Id, module.Origin));
            foreach (HwNode node in module.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal))
                elements.Add(("node", module.Id + ":" + node.Id, node.Origin));
        }
        if (elements.Count > CSharpHlsDesignIndexCodecV1.MaxSourceHwirMappingsPerRoot)
            return ("Unmapped", [], elements.Count);

        Dictionary<string, CapturedSourceEntry> sources = EnumerateCapturedSources(request.Snapshot)
            .ToDictionary(s => s.Path, StringComparer.Ordinal);
        HashSet<HwSourceOrigin> frontendOrigins = frontend.SourceMaps.ToHashSet();
        List<CSharpHlsSourceHwirMappingV1> rows = [];
        int omitted = 0;
        foreach ((string kind, string id, HwSourceOrigin? origin) in elements)
        {
            if (origin is null || !frontendOrigins.Contains(origin) || origin.SpanStart is not int start ||
                origin.SpanLength is not int length || origin.Line is not int line || origin.Column is not int column ||
                start < 0 || length < 1 || line < 1 || column < 1 ||
                !sources.TryGetValue(origin.Path, out CapturedSourceEntry? source) ||
                !string.Equals(origin.Assembly, source.AssemblyName, StringComparison.Ordinal) ||
                !source.File.Sha256.Equals(Sha(Convert.FromBase64String(source.File.Base64)), StringComparison.OrdinalIgnoreCase) ||
                origin.IdentityDigest.Length != 64 || !origin.IdentityDigest.All(Uri.IsHexDigit) ||
                origin.Role is not (HwSourceRole.Primary or HwSourceRole.DependencyBody))
            {
                omitted++;
                continue;
            }
            string text = PinnedRoslynCandidateInputs.DecodeUtf8Source(Convert.FromBase64String(source.File.Base64));
            if (start < 0 || length < 0 || start > text.Length || length > text.Length - start)
            {
                omitted++;
                continue;
            }
            string span = text.Substring(start, length);
            string spanSha = Sha(System.Text.Encoding.UTF8.GetBytes(span));
            rows.Add(new(origin.Path, source.File.Sha256, start, length, spanSha, line, column,
                origin.Type + "." + origin.Member, origin.IdentityDigest, origin.Role.ToString(),
                kind, id, canonicalHwirSha256));
        }
        CSharpHlsSourceHwirMappingV1[] frozen = rows.OrderBy(r => r.SourcePath, StringComparer.Ordinal)
            .ThenBy(r => r.SourceSpanStart).ThenBy(r => r.HwirElementKind, StringComparer.Ordinal)
            .ThenBy(r => r.HwirElementId, StringComparer.Ordinal).ToArray();
        return (frozen.Length > 0 ? "Partial" : "Unmapped", frozen, omitted);
    }

    private static IReadOnlyList<StudioSupplementArtifact> CreateSourceSupplements(
        CSharpHlsRequestV2 request, CSharpHlsRequestResultV2 parsed, IReadOnlyList<HwSourceOrigin> sourceMaps)
    {
        IReadOnlyList<CapturedSourceEntry> capturedSources = EnumerateCapturedSources(request.Snapshot);
        Dictionary<string, CSharpHlsGeneratedSourceV1> generatedByPath =
            EnumerateGeneratedSources(request.Snapshot).ToDictionary(entry => entry.Path,
                entry => entry.Source, StringComparer.Ordinal);
        CapturedSourceEntry[] generatedSources = capturedSources.Where(source => generatedByPath.ContainsKey(source.Path)).ToArray();
        CapturedSourceEntry[] sdkGeneratedSources = capturedSources.Where(source => IsSdkGeneratedSource(source.Path)).ToArray();
        CapturedSourceEntry[] ordinarySources = capturedSources.Where(source =>
            !generatedByPath.ContainsKey(source.Path) && !IsSdkGeneratedSource(source.Path)).ToArray();
        if (generatedSources.Length != generatedByPath.Count)
            throw new InvalidDataException("Generated-source inventory does not match the frozen project snapshot files.");
        using var inventoryStream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(inventoryStream))
        {
            writer.WriteStartObject();
            writer.WriteString("schema", "circuitweave.source-coverage-index/v1");
            writer.WriteString("disposition", "incomplete-unqualified");
            writer.WriteString("project", request.SourceIdentity.Repository);
            writer.WriteString("configuration", request.Configuration);
            writer.WriteString("semanticReportSha256", parsed.SnapshotDigest);
            writer.WritePropertyName("captureVerification");
            JsonSerializer.Serialize(writer, new { schema = "circuitweave.source-capture-check/v1",
                status = "producer-reported-listed-inputs-match", semanticReportSha256 = parsed.SnapshotDigest,
                sourceCaptureSha256 = parsed.SnapshotDigest, projectGraphSha256 = parsed.SnapshotDigest,
                checkedFiles = capturedSources.Count,
                rootProject = request.Snapshot.ProjectSha256 is null ? "not-captured" : "matched",
                scope = "Pinned request snapshot bytes, including every captured project graph node; this does not independently verify a working-tree checkout." });
            writer.WritePropertyName("capturedSourceFiles"); writer.WriteStartArray();
            foreach (CapturedSourceEntry sourceEntry in ordinarySources)
            {
                CSharpHlsSnapshotFileV1 source = sourceEntry.File;
                byte[] data = Convert.FromBase64String(source.Base64);
                if (data.Length > 2 * 1024 * 1024)
                    throw new InvalidDataException("Studio captured-source preview limit is 2 MiB per file.");
                writer.WriteStartObject(); writer.WriteString("path", sourceEntry.DisplayPath);
                writer.WriteString("relativePath", sourceEntry.Path.Replace('\\', '/'));
                writer.WriteString("sha256", source.Sha256); writer.WriteNumber("length", data.LongLength); writer.WriteEndObject();
            }
            writer.WriteEndArray();
            if (sdkGeneratedSources.Length > 0)
            {
                writer.WritePropertyName("sdkGeneratedSourceFiles"); writer.WriteStartArray();
                foreach (CapturedSourceEntry sourceEntry in sdkGeneratedSources)
                {
                    byte[] data = Convert.FromBase64String(sourceEntry.File.Base64);
                    writer.WriteStartObject(); writer.WriteString("path", sourceEntry.Path);
                    writer.WriteString("sha256", sourceEntry.File.Sha256); writer.WriteNumber("length", data.LongLength);
                    writer.WriteString("origin", "PinnedSdkTargets"); writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            if (generatedSources.Length > 0)
            {
                writer.WritePropertyName("generatedSourceFiles"); writer.WriteStartArray();
                foreach (CapturedSourceEntry sourceEntry in generatedSources)
                {
                    CSharpHlsGeneratedSourceV1 generated = generatedByPath[sourceEntry.Path];
                    byte[] data = Convert.FromBase64String(sourceEntry.File.Base64);
                    writer.WriteStartObject(); writer.WriteString("path", sourceEntry.Path);
                    writer.WriteString("sha256", sourceEntry.File.Sha256); writer.WriteNumber("length", data.LongLength);
                    writer.WriteString("generator", generated.GeneratorTypeIdentity); writer.WriteString("hintName", generated.HintName);
                    writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            writer.WritePropertyName("symbols"); writer.WriteStartArray();
            PinnedRoslynTypeDeclarationV1[] typeDeclarations = parsed.Inputs!
                .GetSourceTypeDeclarations().ToArray();
            PinnedRoslynMethodDeclarationV1[] methods = parsed.Inputs.GetSourceMethodDeclarations().ToArray();
            foreach (IGrouping<string, PinnedRoslynTypeDeclarationV1> type in typeDeclarations
                .GroupBy(d => d.AssemblyName + "\n" + d.Symbol, StringComparer.Ordinal).OrderBy(g => g.Key, StringComparer.Ordinal))
            {
                PinnedRoslynTypeDeclarationV1 firstType = type.First();
                writer.WriteStartObject(); writer.WriteString("symbol", firstType.Symbol);
                writer.WriteString("assembly", firstType.AssemblyName);
                writer.WriteString("kind", type.First().Kind);
                writer.WriteNumber("memberCount", methods.Count(m => m.AssemblyName == firstType.AssemblyName &&
                    m.ContainingType == firstType.Symbol));
                writer.WritePropertyName("coverage");
                JsonSerializer.Serialize(writer, new { inventory = "partial-semantic", hardwareRole = "unclassified",
                    hwir = "not-established", rtl = "not-established", simulation = "not-run",
                    independentVerification = "not-run", studio = "not-published" });
                writer.WritePropertyName("declarations"); writer.WriteStartArray();
                foreach (PinnedRoslynTypeDeclarationV1 declaration in type)
                {
                    writer.WriteStartObject(); writer.WritePropertyName("location"); writer.WriteStartObject();
                    writer.WriteString("file", SourceDisplayPath(request.Snapshot.SourceRoot, declaration.RelativePath));
                    writer.WriteNumber("startLine", declaration.StartLine);
                    writer.WriteNumber("startColumn", declaration.StartColumn);
                    writer.WriteEndObject(); writer.WritePropertyName("memberIds"); writer.WriteStartArray();
                    foreach (PinnedRoslynMethodDeclarationV1 method in methods.Where(m => m.AssemblyName == declaration.AssemblyName &&
                        m.ContainingType == declaration.Symbol && m.RelativePath == declaration.RelativePath))
                        writer.WriteStringValue(method.MemberId);
                    writer.WriteEndArray(); writer.WriteEndObject();
                }
                writer.WriteEndArray(); writer.WritePropertyName("members"); writer.WriteStartArray();
                foreach (PinnedRoslynMethodDeclarationV1 method in methods.Where(m => m.AssemblyName == firstType.AssemblyName &&
                    m.ContainingType == firstType.Symbol))
                {
                    writer.WriteStartObject(); writer.WriteString("id", method.MemberId); writer.WriteString("kind", method.Kind);
                    writer.WriteString("accessibility", method.Accessibility); writer.WriteBoolean("isStatic", method.IsStatic);
                    writer.WritePropertyName("locations"); writer.WriteStartArray();
                    string methodPath = SourceDisplayPath(request.Snapshot.SourceRoot, method.RelativePath);
                    var locations = new List<(int Line, int Column)>();
                    int signatureStart = method.MemberId.IndexOf('(');
                    string methodPrefix = method.MemberId.StartsWith("M:", StringComparison.Ordinal) && signatureStart > 2
                        ? method.MemberId[2..signatureStart] : "";
                    foreach (HwSourceOrigin origin in sourceMaps.Where(o => o.Type + "." + o.Member == methodPrefix &&
                        string.Equals(o.Path.Replace('\\', '/'), method.RelativePath.Replace('\\', '/'), StringComparison.Ordinal) &&
                        o.Line is not null && o.Column is not null))
                        locations.Add((origin.Line!.Value, origin.Column!.Value));
                    if (locations.Count == 0) locations.Add((method.StartLine, method.StartColumn));
                    foreach ((int line, int column) in locations.Distinct().OrderBy(l => l.Line).ThenBy(l => l.Column))
                    {
                        writer.WriteStartObject(); writer.WriteString("file", methodPath);
                        writer.WriteNumber("startLine", line); writer.WriteNumber("startColumn", column);
                        writer.WriteEndObject();
                    }
                    writer.WriteEndArray(); writer.WriteEndObject();
                }
                writer.WriteEndArray(); writer.WriteEndObject();
            }
            writer.WriteEndArray();
            writer.WriteEndObject(); writer.Flush();
        }
        byte[] inventory = inventoryStream.ToArray();
        string inventorySha = Convert.ToHexString(SHA256.HashData(inventory)).ToLowerInvariant();
        using var capturedStream = new MemoryStream();
        using (var writer = new Utf8JsonWriter(capturedStream))
        {
            writer.WriteStartObject(); writer.WriteString("schema", "circuitweave.captured-sources/v1");
            writer.WriteString("inventorySha256", inventorySha); writer.WritePropertyName("files"); writer.WriteStartArray();
            foreach (CapturedSourceEntry sourceEntry in ordinarySources)
            {
                writer.WriteStartObject(); writer.WriteString("path", sourceEntry.DisplayPath);
                CSharpHlsSnapshotFileV1 source = sourceEntry.File;
                writer.WriteString("bytes", source.Base64); writer.WriteEndObject();
            }
            writer.WriteEndArray();
            if (sdkGeneratedSources.Length > 0)
            {
                writer.WritePropertyName("sdkGeneratedFiles"); writer.WriteStartArray();
                foreach (CapturedSourceEntry sourceEntry in sdkGeneratedSources)
                {
                    writer.WriteStartObject(); writer.WriteString("path", sourceEntry.Path);
                    writer.WriteString("bytes", sourceEntry.File.Base64); writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            if (generatedSources.Length > 0)
            {
                writer.WritePropertyName("generatedFiles"); writer.WriteStartArray();
                foreach (CapturedSourceEntry sourceEntry in generatedSources)
                {
                    writer.WriteStartObject(); writer.WriteString("path", sourceEntry.Path);
                    writer.WriteString("bytes", sourceEntry.File.Base64); writer.WriteEndObject();
                }
                writer.WriteEndArray();
            }
            writer.WriteEndObject(); writer.Flush();
        }
        byte[] captured = capturedStream.ToArray();
        static string Sha(byte[] value) => Convert.ToHexString(SHA256.HashData(value)).ToLowerInvariant();
        return [new("csharp-hls-source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Sha(inventory)),
            new("csharp-hls-captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", captured, Sha(captured))];
    }

    private static string SourceDisplayPath(string root, string relative)
    {
        if (IsSdkGeneratedSource(relative)) return relative.Replace('\\', '/');
        const string projectMount = "/input/project";
        if (_sourceDisplayRoot is { } hostRoot &&
            (string.Equals(root.TrimEnd('/'), projectMount, StringComparison.Ordinal) ||
             root.StartsWith(projectMount + "/", StringComparison.Ordinal)))
        {
            string suffix = root.Length == projectMount.Length ? "" : root[projectMount.Length..].Trim('/');
            string mappedRoot = suffix.Length == 0 ? hostRoot : hostRoot.TrimEnd('\\', '/') + "\\" + suffix.Replace('/', '\\');
            return mappedRoot.TrimEnd('\\', '/') + "\\" + relative.Replace('/', '\\');
        }
        if (string.Equals(root.TrimEnd('/'), projectMount, StringComparison.Ordinal) ||
            root.StartsWith(projectMount + "/", StringComparison.Ordinal))
            throw new InvalidDataException("CWHLS2003: sandbox project source root has no capture-receipt-bound host display mapping.");
        if (root.Length >= 3 && char.IsAsciiLetter(root[0]) && root[1] == ':' && root[2] is '\\' or '/')
            return root.TrimEnd('\\', '/') + "\\" + relative.Replace('/', '\\');
        if (root.StartsWith("\\\\", StringComparison.Ordinal) || root.StartsWith("//", StringComparison.Ordinal))
            return root.TrimEnd('\\', '/') + "\\" + relative.Replace('/', '\\');
        return root.TrimEnd('/') + "/" + relative.Replace('\\', '/');
    }

    private static bool IsPortableAbsoluteRoot(string value)
    {
        bool drive = value.Length >= 3 && char.IsAsciiLetter(value[0]) && value[1] == ':' && value[2] is '\\' or '/';
        bool unc = value.StartsWith("\\\\", StringComparison.Ordinal) || value.StartsWith("//", StringComparison.Ordinal);
        bool posix = value.StartsWith('/', StringComparison.Ordinal);
        return (drive || unc || posix) && value.Length <= 4096 && !value.Any(char.IsControl) &&
            !value.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries).Any(part => part is "." or "..");
    }

    private static byte[] CreateSourceClassification(CSharpHlsRequestV2 request,
        CSharpHlsRequestResultV2 parsed, CSharpHlsCompanionSetV1 companions,
        IReadOnlyDictionary<string, IReadOnlyList<string>> sourceDependencies,
        IReadOnlyList<CSharpHlsUncompanionedIntentV1> discoveredIntents)
    {
        CSharpHlsSourceClassificationFileV1[] files = EnumerateCapturedSources(request.Snapshot).Select(sourceEntry =>
        {
            string path = sourceEntry.Path.Replace('\\', '/');
            CSharpHlsSnapshotFileV1 source = sourceEntry.File;
            if (IsSdkGeneratedSource(path))
                return new CSharpHlsSourceClassificationFileV1(path, source.Sha256, "UnreferencedSource", [],
                    "Pinned Microsoft.NET.Sdk generated Compile input; it has no editable project source location.");
            string[] rootIds = companions.Roots.Where(root =>
                    string.Equals(root.SourcePath.Replace('\\', '/'), path, StringComparison.Ordinal))
                .Select(root => root.RootId).Concat(discoveredIntents.Where(root =>
                    string.Equals(root.SourcePath, path, StringComparison.Ordinal)).Select(root => root.RootId))
                .Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray();
            string[] dependentRoots = sourceDependencies.Where(pair => pair.Value.Any(dependencyPath =>
                    string.Equals(dependencyPath.Replace('\\', '/'), path, StringComparison.Ordinal)))
                .Select(pair => pair.Key).Order(StringComparer.Ordinal).ToArray();
            if (rootIds.Length > 0)
                return new CSharpHlsSourceClassificationFileV1(path, source.Sha256, "HardwareRootSource",
                    rootIds.Concat(dependentRoots).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToArray(),
                    "Contains explicit companion roots or discovered hardware-intent methods; each root disposition and diagnostic is in csharp-hls-design-index/v2.");

            return dependentRoots.Length > 0
                ? new CSharpHlsSourceClassificationFileV1(path, source.Sha256, "DependencyOnly", dependentRoots,
                    "Referenced in the source-owned method-call closure observed for the listed roots.")
                : new CSharpHlsSourceClassificationFileV1(path, source.Sha256, "UnreferencedSource", [],
                    "Captured explicit compile input; no companion/discovered hardware-intent root or observed owned-body closure refers to this file.");
        }).ToArray();
        return CSharpHlsSourceClassificationCodecV1.Serialize(new(CSharpHlsSourceClassificationCodecV1.Schema,
            parsed.SnapshotDigest!, request.Companion.Sha256, files));
    }
}
