using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using HybridCPU.Compiler.HardwareBridge.Hwir;

namespace CircuitWeave.Cli;

/// <summary>
/// Bounded CLI-only interchange for one pinned, source-projected scalar candidate.
/// This is a versioned CLI interchange, not a substitute for CanonicalHwirSerializer.
/// </summary>
internal static class CandidateCliWorkflow
{
    private const int MaxSourceBytes = 2 * 1024 * 1024;
    private const int MaxManifestBytes = 4 * 1024 * 1024;
    private const int MaxArtifactBytes = 256 * 1024;
    private const string CandidateSchema = "cwcli.addword-candidate/v1";
    private const string ReportSchema = "cwcli.stage-report/v1";
    private const string BindingId = "hybridcpu.scalar.addword.v1";
    private const string AddWordSemanticId = "scalar.addw.signextend32.wrap.v1";
    // Exact SHA-256 of the same Golden blob that the frontend currently pins by Git SHA-1.
    // Independently checked against the committed fixture in the P14 CI run.
    private const string GoldenSourceSha256 =
        "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe";
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        ReadCommentHandling = JsonCommentHandling.Disallow,
        AllowTrailingCommas = false,
        MaxDepth = 32,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    public static async Task<int> RunAsync(string[] args)
    {
        string command = args.Length >= 2 ? args[0] + " " + args[1] : "unknown";
        try
        {
            if (args.Length >= 2 && args[0] == "candidate" && args[1] == "addword")
                return await AddWordAsync(args).ConfigureAwait(false);
            if (args.Length >= 2 && args[0] == "studio" && args[1] == "publish-scheduler-prefix")
                return await PublishSchedulerPrefixAsync(args).ConfigureAwait(false);
            if (args.Length >= 2 && args[0] == "studio" && args[1] == "publish-scheduler-cycle-counter")
                return await PublishSchedulerCycleCounterAsync(args).ConfigureAwait(false);
            if (args.Length >= 2 && args[0] == "studio" && args[1] == "publish-scheduler-outer-gate-refresh")
                return await PublishSchedulerOuterGateRefreshAsync(args).ConfigureAwait(false);
            if (args.Length >= 2 && args[0] == "studio" && args[1] == "publish-csr-access")
                return await PublishCsrAccessAsync(args).ConfigureAwait(false);
            if (args.Length >= 2 && args[0] == "studio" && args[1] == "publish-working-word-dispatch")
                return await PublishWordDispatchAsync(args).ConfigureAwait(false);
            if (args.Length >= 2 && args[0] == "studio" && args[1] is "publish-addword" or "publish-subword" or "publish-multiplyword" or "publish-working-addword" or "publish-working-subword" or "publish-working-multiplyword")
                return await PublishAddWordAsync(args, args[1] is "publish-subword" or "publish-working-subword", args[1] is "publish-working-addword" or "publish-working-subword" or "publish-working-multiplyword", args[1] is "publish-multiplyword" or "publish-working-multiplyword").ConfigureAwait(false);
            if (args.Length == 3 && args[0] == "hwir" && args[1] is "inspect" or "validate")
                return InspectOrValidate(args[1], args[2]);
            throw new CliRefusal("HWC1400", "Unsupported candidate/HWIR request; use --help.");
        }
        catch (GoldenAddWordCandidateException ex)
        {
            return Refused(command, ex.Code, ex.Message);
        }
        catch (StudioVisualizationException ex)
        {
            return Refused(command, "HWC1412", ex.Message);
        }
        catch (HardwareManifestException ex)
        {
            return Refused(command, ex.Code, ex.Message);
        }
        catch (CliRefusal ex)
        {
            return Refused(command, ex.Code, ex.Message);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or
            ArgumentException or DecoderFallbackException or JsonException or InvalidDataException or
            KeyNotFoundException or FormatException or OverflowException or InvalidOperationException or NotSupportedException or System.ComponentModel.Win32Exception)
        {
            return Refused(command, "HWC1403", "Bounded CLI operation failed: " + ex.Message);
        }
    }

    public static int Unsupported(string[] args) =>
        Refused(args.Length == 0 ? "unknown" : string.Join(" ", args.Take(2)),
            "HWC1400", "Unsupported command; accepted RTL and formal/equivalence commands are unavailable.");

    private static async Task<int> AddWordAsync(string[] args)
    {
        Dictionary<string, string> options = ParseOptions(args,
            ["--golden-source", "--manifest", "--output"]);
        string workspace = Workspace(options["--output"]);
        (GoldenAddWordCandidate? candidate, HardwareBindingsManifest? manifest, byte[]? manifestBytes, BridgeHwirAddWordResult? bridge) = CompileAddWord(options);

        CandidateArtifact artifact = Encode(candidate, HardwareManifestCodec.Sha256(manifest),
            Sha(manifestBytes));
        byte[] artifactBytes = Bytes(artifact);
        if (artifactBytes.Length > MaxArtifactBytes)
            throw new CliRefusal("HWC1404", "Candidate artifact exceeds 256 KiB.");
        string artifactSha = Sha(artifactBytes);
        string artifactName = "candidate-" + artifactSha + ".json";
        string report = JsonSerializer.Serialize(new
        {
            schemaVersion = ReportSchema,
            command = "candidate addword",
            status = "candidateOnly",
            exitCode = 0,
            diagnostic = new { code = "HWC1401", message = "Pinned Golden AddWord candidate generated; no RTL or proof." },
            digests = new
            {
                manifestInputSha256 = artifact.ManifestInputSha256,
                manifestCanonicalSha256 = artifact.ManifestCanonicalSha256,
                sourceSha256 = artifact.SourceSha256,
                sourceGitBlobSha1 = artifact.SourceGitBlobSha1,
                projectionSourceSha256 = artifact.ProjectionSourceSha256,
                ownedClosureSha256 = artifact.OwnedClosureSha256,
                selectedSymbolSha256 = artifact.SelectedSymbolSha256,
                hwirSha256 = artifact.HwirSha256,
                artifactSha256 = artifactSha,
                bridgeSnapshotSha256 = bridge.SourceSnapshot.SnapshotDigest,
                bridgeMetadataSha256 = bridge.MetadataSha256
            },
            hwirSchemaVersion = artifact.Hwir.SchemaVersion,
            artifactSchemaVersion = CandidateSchema,
            stages = SuccessStages(),
            artifacts = new[] { artifactName, "report-" + artifactSha + ".json" }
        }, Json);
        string reportName = "report-" + artifactSha + ".json";

        // Only two fixed basenames below this existing, non-linked workspace.
        // Immutable, byte-checked reuse and CreateNew prevent accidental clobber.
        string lockPath = Path.Combine(workspace, ".cw-p14.lock");
        using (FileStream workspaceLock = new FileStream(lockPath, FileMode.CreateNew,
                   FileAccess.Write, FileShare.None))
        {
            try
            {
                await PublishAsync(workspace, artifactName, artifactBytes).ConfigureAwait(false);
                await PublishAsync(workspace, reportName, StrictUtf8.GetBytes(report + "\n"))
                    .ConfigureAwait(false);
            }
            finally
            {
                // Close the exclusive handle before unlinking (also required on Windows).
                workspaceLock.Dispose();
                File.Delete(lockPath);
            }
        }
        Console.WriteLine(report);
        return 0;
    }

    // Both CLI projections use the same bounded identity, source admission and
    // semantic validation path; neither grants accepted RTL or verification.
    private static (GoldenAddWordCandidate Candidate, HardwareBindingsManifest Manifest,
        byte[] ManifestBytes, BridgeHwirAddWordResult Bridge) CompileAddWord(Dictionary<string, string> options, bool isSubWord = false, CapturedWordContext? captured = null, bool isMultiplyWord = false)
    {
        byte[] source = ReadLimited(options["--golden-source"], MaxSourceBytes);
        byte[] manifestBytes = ReadLimited(options["--manifest"], MaxManifestBytes);
        HardwareBindingsManifest manifest = HardwareManifestCodec.Parse(StrictUtf8.GetString(manifestBytes));
        string bindingId = isMultiplyWord ? "hybridcpu.scalar.multiplyword.v1" : isSubWord ? "hybridcpu.scalar.subword.v1" : BindingId;
        HardwareBindingEntry[] matches = manifest.Bindings.Where(x => x.BindingId == bindingId).ToArray();
        if (matches.Length != 1 || matches[0].Status != HwBindingStatus.Proposed)
            throw new CliRefusal("HWC1405",
                "Exactly one proposed Golden AddWord binding is required; blocked/verified selectors are refused.");

        // The compiler independently checks the exact Git blob SHA-1, commit,
        // source identity, bounded Roslyn-owned closure, effects and typed HWIR.
        BridgeHwirAddWordCompiler compiler = new BridgeHwirAddWordCompiler();
        if (captured is not null && (matches[0].Source.Commit != GoldenAddWordCandidateCompiler.GoldenCommit ||
            matches[0].Source.SourceDigest is not null || matches[0].Source.SymbolDigest is not null))
            throw new CliRefusal("HWC1416", "Captured source requires the original unpinned proposed selector.");
        HardwareBindingEntry selectedBinding = captured is null ? matches[0] : matches[0] with { Source = matches[0].Source with { Commit = captured.BaseCommit } };
        BridgeHwirAddWordResult bridge = isMultiplyWord ? (captured is not null
            ? compiler.CompileCapturedMultiplyWord(source, selectedBinding, manifest.Toolchain, captured.BaseCommit, captured.SourceSha256)
            : compiler.CompileMultiplyWord(source, selectedBinding, manifest.Toolchain)) : captured is not null
            ? compiler.CompileCapturedWord(source, selectedBinding, manifest.Toolchain, isSubWord, captured.BaseCommit, captured.SourceSha256)
            : isSubWord ? compiler.CompileSubWord(source, selectedBinding, manifest.Toolchain)
            : compiler.Compile(source, selectedBinding, manifest.Toolchain);
        GoldenAddWordCandidate candidate = bridge.Candidate;
        // The owned projection digests replace optional source symbol pins inside
        // the Roslyn frontend. Do not silently discard a user-supplied stale pin.
        if (candidate.OriginalSourceSha256 != (captured?.SourceSha256 ?? GoldenSourceSha256) ||
            matches[0].Source.SourceDigest is { } sourcePin &&
                sourcePin != candidate.ProjectionSourceSha256 ||
            matches[0].Source.SymbolDigest is { } symbolPin &&
                symbolPin != candidate.SelectedSymbolSha256)
            throw new CliRefusal("HWC1411",
                "Golden source SHA-256 or supplied projection source/symbol pin mismatches actual compiler output.");
        HwValidationResult verified = new ScalarCombinationalHardwareIrValidator()
            .Validate(candidate.ValidatedHwir.Design);
        if (!verified.Accepted || verified.Validated is null ||
            verified.Validated.CanonicalDigest != candidate.ValidatedHwir.CanonicalDigest)
            throw new CliRefusal("HWC1408", "Candidate scalar HWIR replay disagrees with the compiler.");
        // Enforce the same exact bounded v1 profile on the producer and importer.
        VerifyPinnedAddWordShape(verified.Validated.Design.Modules.Single(), isSubWord, isMultiplyWord);

        return (candidate, manifest, manifestBytes, bridge);
    }

    private static async Task<int> PublishSchedulerPrefixAsync(string[] args)
    {
        List<string> names = new List<string> { "--git-root", "--output", "--source-inventory", "--inventory-report", "--source-capture", "--project-graph", "--dependency-index", "--msbuild-imports" };
        if (args.Contains("--candidate-run", StringComparer.Ordinal)) names.Add("--candidate-run");
        if (args.Contains("--csc-crosscheck", StringComparer.Ordinal)) names.Add("--csc-crosscheck");
        Dictionary<string, string> options = ParseOptions(args, names.ToArray());
        string root = Path.GetFullPath(options["--git-root"]); string workspace = Workspace(options["--output"]);
        string compilerRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(root)!, "HybridCPU Compilers"));
        foreach (string? protectedRoot in new[] { root, compilerRoot })
            if (workspace.Equals(protectedRoot, StringComparison.OrdinalIgnoreCase) || workspace.StartsWith(Path.TrimEndingDirectorySeparator(protectedRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Publication output inside protected source tree is forbidden.");
        string aluPath = Path.Combine(root, "HybridCPU_ISE", "CloseToHSL", "Core", "Execution", "Scalar", "ALU", "ScalarAluOps.cs");
        CapturedWordContext captured = CapturedWordContext.Create(root, aluPath, options["--source-capture"]);
        byte[] captureBytes = ReadLimited(options["--source-capture"], 32 * 1024 * 1024);
        using JsonDocument capture = JsonDocument.Parse(captureBytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? captureBytes.AsMemory(3) : captureBytes.AsMemory());
        byte[] CapturedFile(string relative, out string hash)
        {
            string path = Path.GetFullPath(Path.Combine(root, relative));
            JsonElement[] matches = capture.RootElement.GetProperty("files").EnumerateArray().Where(f => string.Equals(Path.GetFullPath(f.GetProperty("path").GetString()!), path, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1 || matches[0].GetProperty("status").GetString() != "captured") throw new InvalidDataException("Scheduler file not uniquely captured.");
            byte[] bytes = ReadLimited(path, MaxSourceBytes); hash = matches[0].GetProperty("sha256").GetString()!;
            if (Sha(bytes) != hash || bytes.LongLength != matches[0].GetProperty("length").GetInt64()) throw new InvalidDataException("Scheduler source changed.");
            return bytes;
        }
        const string schedulerPath = "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs";
        const string methodPath = "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs";
        byte[] scheduler = CapturedFile(schedulerPath, out string? schedulerSha); byte[] method = CapturedFile(methodPath, out string? methodSha);
        string projectPath = Path.Combine(root, "HybridCPU_ISE", "HybridCPU_ISE.csproj");
        if (!string.Equals(Path.GetFullPath(capture.RootElement.GetProperty("project").GetString()!), Path.GetFullPath(projectPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Captured project path differs from scheduler project.");
        string[] capturedCompile = capture.RootElement.GetProperty("files").EnumerateArray().Select(f => Path.GetFullPath(f.GetProperty("path").GetString()!)).ToArray();
        if (capturedCompile.Length == 0 || capturedCompile.Distinct(StringComparer.OrdinalIgnoreCase).Count() != capturedCompile.Length)
            throw new InvalidDataException("Captured Compile list is empty or duplicated.");
        string projectHash = Sha(ReadLimited(projectPath, MaxSourceBytes));
        string evaluationBefore = await EvaluateSchedulerProjectAsync(projectPath, Path.Combine(root, schedulerPath), Path.Combine(root, methodPath), capturedCompile).ConfigureAwait(false);
        SchedulerCounterCallCandidate candidate = BridgeHwirSchedulerCounterCall.Compile(scheduler, method, schedulerSha, methodSha, captured.BaseCommit,
            new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli"), false);
        HardwareMlirModule mlir = new HierarchicalCirctMlirLowerer().LowerToMlir(candidate.Design, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string,string>()));
        byte[] mlirBytes = Encoding.UTF8.GetBytes(mlir.Text);
        byte[] inventory = InventoryEvidenceValidator.ValidateAndAnnotate(ReadLimited(options["--source-inventory"], 32 * 1024 * 1024), options["--inventory-report"], options["--source-capture"], options["--project-graph"], options["--msbuild-imports"], options.GetValueOrDefault("--csc-crosscheck"));
        byte[] sources = InventoryEvidenceValidator.CreateCapturedSources(inventory, options["--inventory-report"]);
        byte[] dependencies = ReadLimited(options["--dependency-index"], 32 * 1024 * 1024);
        InventoryEvidenceValidator.ValidateDependencies(dependencies, options["--inventory-report"]);
        List<StudioSupplementArtifact> supplements = new List<StudioSupplementArtifact> { new("hierarchy-mlir", StudioArtifactKind.Mlir, "hierarchy.mlir", mlirBytes, Sha(mlirBytes)),
            new("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Sha(inventory)),
            new("captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", sources, Sha(sources)),
            new("source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencies, Sha(dependencies)) };
        if (options.TryGetValue("--csc-crosscheck", out string? cscCrosscheckPath))
        {
            byte[] cscCrosscheck = ReadLimited(cscCrosscheckPath, 32 * 1024 * 1024);
            using JsonDocument annotated = JsonDocument.Parse(inventory);
            if (annotated.RootElement.GetProperty("captureVerification").GetProperty("cscCrosscheckSha256").GetString() != Sha(cscCrosscheck))
                throw new InvalidDataException("Csc crosscheck changed during publication preparation.");
            supplements.Add(new("captured-csc-argv-crosscheck", StudioArtifactKind.CandidateRunProvenance,
                "csc-argv-crosscheck.json", cscCrosscheck, Sha(cscCrosscheck)));
        }
        byte[] canonicalHwir = new CanonicalHwirSerializer().Serialize(candidate.Design);
        supplements.Add(new("scheduler-canonical-hwir", StudioArtifactKind.CandidateRunProvenance, "scheduler-canonical-hwir.json", canonicalHwir, Sha(canonicalHwir)));
        if (options.TryGetValue("--candidate-run", out string? runPath))
        {
            if (!Path.IsPathFullyQualified(runPath) || !Directory.Exists(runPath) || (File.GetAttributes(runPath) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Candidate run directory is missing, relative or linked.");
            string run = Path.GetFullPath(runPath);
            using JsonDocument receipt = JsonDocument.Parse(ReadLimited(Path.Combine(run, "receipt.json"), 64 * 1024));
            RejectDuplicateProperties(receipt.RootElement);
            JsonElement report = receipt.RootElement;
            byte[] rtl = ReadLimited(Path.Combine(run, "prefix.sv"), 1024 * 1024);
            byte[] vectors = ReadLimited(Path.Combine(run, "vectors.txt"), 16 * 1024 * 1024);
            byte[] waveform = ReadLimited(Path.Combine(run, "prefix.vcd"), 16 * 1024 * 1024);
            if (report.GetProperty("schema").GetString() != "circuitweave.scheduler-prefix-source-oracle/v1" ||
                report.GetProperty("status").GetString() != "finite-candidate" || report.GetProperty("cases").GetInt32() != 32768 ||
                report.GetProperty("schedulerSha256").GetString() != schedulerSha || report.GetProperty("methodSha256").GetString() != methodSha ||
                report.GetProperty("mlirSha256").GetString() != mlir.ContentDigest || report.GetProperty("rtlSha256").GetString() != Sha(rtl) ||
                report.GetProperty("vectorsSha256").GetString() != Sha(vectors) || report.GetProperty("waveformSha256").GetString() != Sha(waveform) ||
                report.GetProperty("evaluatedProperties").GetProperty("CheckForOverflowUnderflow").GetString() != "false")
                throw new InvalidDataException("Scheduler candidate run identity differs.");
            byte[] note = Bytes(new { schema = "circuitweave.imported-windows-candidate/v1", status = "unattested-candidate",
                scope = "Caller-supplied receipt and hashes match; producer did not execute or attest MSBuild, simulation, RTL, waveform or equivalence.", receipt = report.Clone() });
            supplements.Add(new("windows-candidate-rtl", StudioArtifactKind.SystemVerilog, "candidate.sv", rtl, Sha(rtl)));
            supplements.Add(new("windows-candidate-waveform", StudioArtifactKind.VcdWaveform, "candidate.vcd", waveform, Sha(waveform)));
            supplements.Add(new("windows-candidate-receipt", StudioArtifactKind.CandidateRunProvenance, "candidate-receipt.json", note, Sha(note)));
        }
        captured.Recheck(root); _ = CapturedFile(schedulerPath, out _); _ = CapturedFile(methodPath, out _);
        string evaluationAfter = await EvaluateSchedulerProjectAsync(projectPath, Path.Combine(root, schedulerPath), Path.Combine(root, methodPath), capturedCompile).ConfigureAwait(false);
        if (Sha(ReadLimited(projectPath, MaxSourceBytes)) != projectHash || evaluationBefore != evaluationAfter)
            throw new InvalidDataException("Scheduler project or evaluated properties changed during publication.");
        byte[] evaluationNote = Bytes(new { schema = "circuitweave.scheduler-project-evaluation/v1", status = "producer-reported-evaluation",
            projectSha256 = projectHash, properties = JsonDocument.Parse(evaluationBefore).RootElement.Clone(),
            scope = "MSBuild evaluation before and after; Compile paths match captured list. Target-time compiler invocation and independent timing are not established." });
        supplements.Add(new("scheduler-project-evaluation", StudioArtifactKind.CandidateRunProvenance, "scheduler-evaluation.json", evaluationNote, Sha(evaluationNote)));
        byte[] callProvenance = Bytes(new { schema = "circuitweave.scheduler-call-provenance/v1", status = "candidate-unqualified",
            repository = "https://github.com/yuriyyak23/HybridCPU-v2", baseCommit = captured.BaseCommit,
            sourceCaptureSha256 = captured.CaptureSha256, hwirSha256 = candidate.Design.CanonicalDigest,
            sources = new[] { new { path = schedulerPath, sha256 = schedulerSha, symbol = "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.GlobalCycleCounter", role = "field-declaration" },
                              new { path = methodPath, sha256 = methodSha, symbol = "YAKSys_Hybrid_CPU.Core.MicroOpScheduler.PackBundleIntraCoreSmt", role = "call-prefix" } },
            scope = "Captured bytes and MSBuild evaluation checked by producer; source-call prefix only, no clock/reset/stall or independent equivalence." });
        supplements.Add(new("scheduler-call-provenance", StudioArtifactKind.CandidateRunProvenance, "scheduler-call-provenance.json", callProvenance, Sha(callProvenance)));
        CompilationStageRecord[] stages = [new(CompilationStage.SymbolResolution, CompilationStageStatus.Completed, "Captured source call-prefix projection; MSBuild evaluation before and after reports unchecked overflow."),
            new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Combinational call prefix only; no clock/reset/stall contract."),
            new(CompilationStage.RtlEmission, CompilationStageStatus.NotRun, options.ContainsKey("--candidate-run") ? "Unattested external RTL imported; producer emission not run." : "No RTL published."),
            new(CompilationStage.IndependentVerification, CompilationStageStatus.NotRun, "No independent cycle or complete method proof."),
            new(CompilationStage.EvidencePromotion, CompilationStageStatus.NotRun, "No evidence promotion.")];
        StudioCompilerPublicationRequest request = new StudioCompilerPublicationRequest("hybridcpu-scheduler-call-prefix", "Scheduler source call prefix (not clocked)", candidate.Design.CanonicalDigest,
            candidate.Design, new HwTargetDescription("portable", "generic", "circt"), stages, Supplements: supplements, SourceDigest: methodSha);
        StudioPublicationReceipt published = await new StudioSnapshotPublisher().PublishAsync(request, workspace).ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new { schemaVersion = ReportSchema, command = "studio publish-scheduler-prefix", status = "candidateOnly",
            manifestPath = published.StableManifestPath, hwirSha256 = candidate.Design.CanonicalDigest,
            diagnostic = "Source call prefix only; unchecked overflow reported by MSBuild evaluation; no clock/reset/stall or independent proof." }, Json));
        return 0;
    }

    private static async Task<int> PublishSchedulerCycleCounterAsync(string[] args)
    {
        string[] names = ["--git-root", "--output", "--source-inventory", "--inventory-report", "--source-capture", "--project-graph", "--dependency-index", "--msbuild-imports", "--candidate-run"];
        Dictionary<string, string> options = ParseOptions(args, names);
        string root = Path.GetFullPath(options["--git-root"]);
        string workspace = Workspace(options["--output"]);
        string compilerRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(root)!, "HybridCPU Compilers"));
        foreach (string protectedRoot in new[] { root, compilerRoot })
            if (workspace.Equals(protectedRoot, StringComparison.OrdinalIgnoreCase) ||
                workspace.StartsWith(Path.TrimEndingDirectorySeparator(protectedRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Publication output inside protected source tree is forbidden.");

        const string schedulerRelative = "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs";
        const string methodRelative = "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs";
        const string aluRelative = "HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs";
        string schedulerPath = Path.GetFullPath(Path.Combine(root, schedulerRelative.Replace('/', Path.DirectorySeparatorChar)));
        string methodPath = Path.GetFullPath(Path.Combine(root, methodRelative.Replace('/', Path.DirectorySeparatorChar)));
        string aluPath = Path.GetFullPath(Path.Combine(root, aluRelative.Replace('/', Path.DirectorySeparatorChar)));
        CapturedWordContext captured = CapturedWordContext.Create(root, aluPath, options["--source-capture"]);
        byte[] captureBytes = ReadLimited(options["--source-capture"], 32 * 1024 * 1024);
        using JsonDocument capture = JsonDocument.Parse(captureBytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? captureBytes.AsMemory(3) : captureBytes.AsMemory());
        byte[] CapturedFile(string absolutePath, out string sha)
        {
            JsonElement[] matches = capture.RootElement.GetProperty("files").EnumerateArray()
                .Where(f => string.Equals(Path.GetFullPath(f.GetProperty("path").GetString()!), absolutePath, StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1 || matches[0].GetProperty("status").GetString() != "captured")
                throw new InvalidDataException("Scheduler counter source not uniquely captured.");
            byte[] bytes = ReadLimited(absolutePath, MaxSourceBytes);
            sha = matches[0].GetProperty("sha256").GetString()!;
            if (Sha(bytes) != sha || bytes.LongLength != matches[0].GetProperty("length").GetInt64())
                throw new InvalidDataException("Scheduler counter source bytes differ from capture.");
            return bytes;
        }
        byte[] scheduler = CapturedFile(schedulerPath, out string schedulerSha);
        byte[] method = CapturedFile(methodPath, out string methodSha);
        string projectPath = Path.Combine(root, "HybridCPU_ISE", "HybridCPU_ISE.csproj");
        if (!string.Equals(Path.GetFullPath(capture.RootElement.GetProperty("project").GetString()!), Path.GetFullPath(projectPath), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Captured project path differs from scheduler counter project.");
        string[] capturedCompile = capture.RootElement.GetProperty("files").EnumerateArray().Select(f => Path.GetFullPath(f.GetProperty("path").GetString()!)).ToArray();
        if (capturedCompile.Length == 0 || capturedCompile.Distinct(StringComparer.OrdinalIgnoreCase).Count() != capturedCompile.Length)
            throw new InvalidDataException("Captured Compile list is empty or duplicated.");
        string projectHash = Sha(ReadLimited(projectPath, MaxSourceBytes));
        string evaluationBefore = await EvaluateSchedulerProjectAsync(projectPath, schedulerPath, methodPath, capturedCompile).ConfigureAwait(false);
        SchedulerCycleCounterCandidate candidate = BridgeHwirSchedulerCycleCounter.Compile(scheduler, method, captured.BaseCommit,
            new HwToolchainIdentity("11.0.100", "15.0", "hwp-clocked-init-enable-v1", "candidate"), checkedOverflow: false);
        if (candidate.SchedulerSha256 != schedulerSha || candidate.MethodSha256 != methodSha || candidate.SmtWays != 4 || candidate.TdmPeriod != 64)
            throw new InvalidDataException("Scheduler counter candidate differs from captured source identities or constants.");

        string runPath = Path.GetFullPath(options["--candidate-run"]);
        if (!Path.IsPathFullyQualified(options["--candidate-run"]) || !Directory.Exists(runPath) ||
            (File.GetAttributes(runPath) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Scheduler counter run directory is missing, relative or linked.");
        byte[] receiptBytes = ReadLimited(Path.Combine(runPath, "receipt.json"), 64 * 1024);
        using JsonDocument runReceipt = JsonDocument.Parse(receiptBytes);
        RejectDuplicateProperties(runReceipt.RootElement);
        JsonElement report = runReceipt.RootElement;
        byte[] rtl = ReadLimited(Path.Combine(runPath, "scheduler_counter.sv"), 1024 * 1024);
        byte[] vectors = ReadLimited(Path.Combine(runPath, "vectors.txt"), 16 * 1024 * 1024);
        byte[] simulationLog = ReadLimited(Path.Combine(runPath, "simulation.log"), 64 * 1024);
        byte[] testbench = ReadLimited(Path.Combine(runPath, "tb_scheduler_counter.sv"), 64 * 1024);
        if (report.GetProperty("schema").GetString() != "circuitweave.hybridcpu-scheduler-cycle-counter-evidence/v1" ||
            report.GetProperty("status").GetString() != "candidate-structural-only" ||
            report.GetProperty("source").GetProperty("schedulerSha256").GetString() != schedulerSha ||
            report.GetProperty("source").GetProperty("methodSha256").GetString() != methodSha ||
            report.GetProperty("source").GetProperty("selectedHead").GetString() != captured.BaseCommit ||
            report.GetProperty("source").GetProperty("smtWays").GetInt32() != 4 ||
            report.GetProperty("source").GetProperty("tdmPeriod").GetInt32() != 64 ||
            report.GetProperty("source").GetProperty("runtimeReset").GetBoolean() ||
            report.GetProperty("hwir").GetProperty("profile").GetString() != "hwp-clocked-init-enable-v1" ||
            report.GetProperty("hwir").GetProperty("canonicalSha256").GetString() != candidate.Design.CanonicalDigest ||
            report.GetProperty("hwir").GetProperty("rtlSha256").GetString() != Sha(rtl) ||
            report.GetProperty("sourceProjection").GetProperty("vectorCount").GetInt32() != 32768 ||
            report.GetProperty("sourceProjection").GetProperty("vectorSha256").GetString() != Sha(vectors) ||
            report.GetProperty("simulation").GetProperty("testbenchSha256").GetString() != Sha(testbench) ||
            report.GetProperty("simulation").GetProperty("logSha256").GetString() != Sha(simulationLog) ||
            report.GetProperty("simulation").GetProperty("attempts").GetInt32() != 1028 ||
            report.GetProperty("simulation").GetProperty("acceptedCalls").GetInt32() != 736 ||
            report.GetProperty("simulation").GetProperty("tdmHits").GetInt32() != 11 ||
            report.GetProperty("simulation").GetProperty("finalCount").GetInt32() != 736 ||
            report.GetProperty("simulation").GetProperty("result").GetString() != "PASS" ||
            !StrictUtf8.GetString(simulationLog).Contains("PASS attempts=1028 accepted=736 tdm_hits=11 final=736", StringComparison.Ordinal))
            throw new InvalidDataException("Scheduler counter receipt, source projection or simulation artifacts do not match the current candidate.");
        HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(candidate.Design.Design);
        if (!validation.Accepted || validation.Validated is null || validation.Validated.CanonicalDigest != candidate.Design.CanonicalDigest)
            throw new InvalidDataException("Scheduler counter candidate failed independent bounded HWIR validation.");
        byte[] inventory = InventoryEvidenceValidator.ValidateAndAnnotate(ReadLimited(options["--source-inventory"], 32 * 1024 * 1024), options["--inventory-report"], options["--source-capture"], options["--project-graph"], options["--msbuild-imports"]);
        byte[] sources = InventoryEvidenceValidator.CreateCapturedSources(inventory, options["--inventory-report"]);
        byte[] dependencies = ReadLimited(options["--dependency-index"], 32 * 1024 * 1024);
        InventoryEvidenceValidator.ValidateDependencies(dependencies, options["--inventory-report"]);
        byte[] canonicalHwir = new CanonicalHwirSerializer().Serialize(candidate.Design);
        List<StudioSupplementArtifact> supplements =
        [
            new("scheduler-cycle-counter-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Sha(inventory)),
            new("scheduler-cycle-counter-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", sources, Sha(sources)),
            new("scheduler-cycle-counter-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencies, Sha(dependencies)),
            new("scheduler-cycle-counter-canonical-hwir", StudioArtifactKind.CandidateRunProvenance, "scheduler-counter-canonical-hwir.json", canonicalHwir, Sha(canonicalHwir)),
            new("scheduler-cycle-counter-rtl", StudioArtifactKind.SystemVerilog, "scheduler_counter.sv", rtl, Sha(rtl)),
            new("scheduler-cycle-counter-vectors", StudioArtifactKind.CandidateRunProvenance, "scheduler-counter-vectors.txt", vectors, Sha(vectors)),
            new("scheduler-cycle-counter-testbench", StudioArtifactKind.CandidateRunProvenance, "tb_scheduler_counter.sv", testbench, Sha(testbench)),
            new("scheduler-cycle-counter-simulation-log", StudioArtifactKind.CandidateRunProvenance, "simulation.log", simulationLog, Sha(simulationLog)),
            new("scheduler-cycle-counter-receipt", StudioArtifactKind.CandidateRunProvenance, "scheduler-counter-receipt.json", receiptBytes, Sha(receiptBytes))
        ];
        captured.Recheck(root);
        _ = CapturedFile(schedulerPath, out _); _ = CapturedFile(methodPath, out _);
        string evaluationAfter = await EvaluateSchedulerProjectAsync(projectPath, schedulerPath, methodPath, capturedCompile).ConfigureAwait(false);
        if (Sha(ReadLimited(projectPath, MaxSourceBytes)) != projectHash || evaluationBefore != evaluationAfter)
            throw new InvalidDataException("Scheduler project or MSBuild evaluation changed during counter publication.");
        byte[] provenance = Bytes(new
        {
            schema = "circuitweave.scheduler-cycle-counter-publication-provenance/v1",
            status = "candidateOnly",
            repository = "https://github.com/yuriyyak23/HybridCPU-v2",
            baseCommit = captured.BaseCommit,
            sourceCaptureSha256 = captured.CaptureSha256,
            projectSha256 = projectHash,
            schedulerSha256 = schedulerSha,
            methodSha256 = methodSha,
            hwirSha256 = candidate.Design.CanonicalDigest,
            profile = candidate.Design.Design.Toolchain.HardwareLanguageProfile,
            eventContract = "A rising abstract call_clock edge represents one PackBundleIntraCoreSmt invocation attempt; enable is bundle_present && bundle_count == 8, matching the source guard.",
            stateContract = "64-bit GlobalCycleCounter initialized to 0; no source runtime reset. Target physical clock and target power-up initialization remain unqualified.",
            included = new[] { "GlobalCycleCounter", "PackBundleIntraCoreSmt null/eight-slot early-return guard", "increment state" },
            excluded = new[] { "full scheduler", "TDM/forceTdm output consumers", "credit/fairness admission", "Processor integration", "retire/replay", "physical clock mapping", "Golden equivalence" },
            simulation = new { attempts = 1028, acceptedCalls = 736, tdmHits = 11, finalCount = 736, vectorsSha256 = Sha(vectors), rtlSha256 = Sha(rtl), receiptSha256 = Sha(receiptBytes) }
        });
        supplements.Add(new("scheduler-cycle-counter-source-provenance", StudioArtifactKind.CandidateRunProvenance, "scheduler-counter-source-provenance.json", provenance, Sha(provenance)));
        byte[] evaluationNote = Bytes(new { schema = "circuitweave.scheduler-project-evaluation/v1", status = "producer-reported-evaluation", projectSha256 = projectHash,
            properties = JsonDocument.Parse(evaluationBefore).RootElement.Clone(), scope = "MSBuild properties and captured Compile membership checked before and after publication; no final Csc invocation claim." });
        supplements.Add(new("scheduler-cycle-counter-project-evaluation", StudioArtifactKind.CandidateRunProvenance, "scheduler-counter-evaluation.json", evaluationNote, Sha(evaluationNote)));
        CompilationStageRecord[] stages =
        [
            new(CompilationStage.SymbolResolution, CompilationStageStatus.Completed, "Captured source, exact counter field/method source checks, and MSBuild evaluation verified."),
            new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Bounded initialized 64-bit register with explicit abstract call_clock, enable, and no reset."),
            new(CompilationStage.RtlEmission, CompilationStageStatus.NotRun, "Checksummed external candidate RTL imported; producer did not run firtool for this snapshot."),
            new(CompilationStage.IndependentVerification, CompilationStageStatus.Completed, "Imported receipt binds finite Icarus simulation and 32,768 source projection vectors; no physical-clock or whole-scheduler equivalence."),
            new(CompilationStage.EvidencePromotion, CompilationStageStatus.NotRun, "Candidate remains StructuralOnly; no evidence promotion.")
        ];
        StudioCompilerPublicationRequest request = new("hybridcpu-scheduler-cycle-counter", "HybridCPU scheduler cycle counter (abstract invocation clock; candidate only)", candidate.Design.CanonicalDigest,
            candidate.Design, new HwTargetDescription("portable", "generic", "circt"), stages, Supplements: supplements, SourceDigest: methodSha);
        StudioPublicationReceipt published = await new StudioSnapshotPublisher().PublishAsync(request, workspace).ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new { schemaVersion = ReportSchema, command = "studio publish-scheduler-cycle-counter", status = "candidateOnly",
            manifestPath = published.StableManifestPath, snapshotSha256 = published.SnapshotDigest, hwirSha256 = candidate.Design.CanonicalDigest,
            modules = candidate.Design.Design.Modules.Count, receiptSha256 = Sha(receiptBytes), diagnostic = "Source-bound initialized counter candidate with an abstract per-invocation call_clock; no physical clock, full scheduler, Golden equivalence or Verified claim." }, Json));
        return 0;
    }

    private static async Task<int> PublishSchedulerOuterGateRefreshAsync(string[] args)
    {
        string[] names = ["--git-root", "--output", "--source-inventory", "--inventory-report", "--source-capture", "--project-graph", "--dependency-index", "--msbuild-imports", "--candidate-run"];
        Dictionary<string, string> options = ParseOptions(args, names);
        string root = Path.GetFullPath(options["--git-root"]);
        string workspace = Workspace(options["--output"]);
        string compilerRoot = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(root)!, "HybridCPU Compilers"));
        foreach (string protectedRoot in new[] { root, compilerRoot })
            if (workspace.Equals(protectedRoot, StringComparison.OrdinalIgnoreCase) ||
                workspace.StartsWith(Path.TrimEndingDirectorySeparator(protectedRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Publication output inside protected source tree is forbidden.");

        const string schema = "circuitweave.hybridcpu-scheduler-outer-gate-refresh/v1";
        const string runSchema = "circuitweave.hybridcpu-scheduler-outer-gate-refresh-run/v1";
        const string expectedHead = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f";
        string projectPath = Path.GetFullPath(Path.Combine(root, "HybridCPU_ISE", "HybridCPU_ISE.csproj"));
        string runPath = Path.GetFullPath(options["--candidate-run"]);
        if (!Path.IsPathFullyQualified(options["--candidate-run"]) || !Directory.Exists(runPath) ||
            (File.GetAttributes(runPath) & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Candidate run directory is missing, relative or linked.");

        string[] relativeSources =
        [
            "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs",
            "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs",
            "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs",
            "HybridCPU_ISE/CloseToHSL/Core/Memory/IHardwareOccupancyInput.cs"
        ];
        string[] expectedSourceHashes =
        [
            "4ecfa34a01d71033b9d6c0b3f2ce752cb50ff8d6004b3a2ba3d6f1c5710e340d",
            "6cdd37f43a0a58c0b887f9e8bffe9d2d17abb5d404f7ace70fead05db4edbe25",
            "c7e675d76bb4eed9ecccb0b20c13c973895cce556e93c21457d966add731d8bf",
            "fbf74223e62df20d1c74963925e063d25b00080deb5a3ffba15c2a008acc8e7d"
        ];
        string[] classRelativeSources =
        [
            "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/SlotLegality/SlotClassDefinitions.cs",
            "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/SlotLegality/SlotClassCapacity.cs",
            "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Certificates/ReplayPhaseSubstrate.cs",
            "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs",
            "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs",
            "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs",
            "HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/LaneChoice/DeterministicLaneChooser.cs"
        ];
        string[] classExpectedHashes =
        [
            "489edf25fe528393aba2e298c259e7929f59260430b4946ccea4c713065d9ff1",
            "54dcc1597997bab5fbea400c2f2ab61f2da750b29db5592e2048a05adc49ade1",
            "d65e7306e12ef18b9dd7171f6df796fa3cb1a6165a9835a5f6bb29dbbb66a1c8",
            "c7e675d76bb4eed9ecccb0b20c13c973895cce556e93c21457d966add731d8bf",
            "6cdd37f43a0a58c0b887f9e8bffe9d2d17abb5d404f7ace70fead05db4edbe25",
            "4ecfa34a01d71033b9d6c0b3f2ce752cb50ff8d6004b3a2ba3d6f1c5710e340d",
            "7bb9602c10dc8dde50793cbe0c2f49f8cda7dd4779ba3f7757446be5894a4f28"
        ];
        string[] sourcePaths = relativeSources.Select(p => Path.GetFullPath(Path.Combine(root, p.Replace('/', Path.DirectorySeparatorChar)))).ToArray();
        byte[] sourceProjectionBytes = ReadLimited(Path.Combine(runPath, "source-projection-receipt.json"), 64 * 1024);
        using JsonDocument sourceProjection = JsonDocument.Parse(sourceProjectionBytes);
        RejectDuplicateProperties(sourceProjection.RootElement);
        JsonElement sr = sourceProjection.RootElement;
        if (sr.GetProperty("schema").GetString() != schema ||
            sr.GetProperty("status").GetString() != "source-bounded-combinational-candidate" ||
            sr.GetProperty("cases").GetInt32() != 521)
            throw new InvalidDataException("Source projection receipt schema, status or vector count differs.");
        JsonElement sourceEntries = sr.GetProperty("source");
        if (sourceEntries.ValueKind != JsonValueKind.Array || sourceEntries.GetArrayLength() != sourcePaths.Length)
            throw new InvalidDataException("Source projection receipt must pin exactly four source files.");
        for (int i = 0; i < sourcePaths.Length; i++)
        {
            JsonElement[] matches = sourceEntries.EnumerateArray().Where(x =>
                string.Equals(Path.GetFullPath(x.GetProperty("path").GetString()!), sourcePaths[i], StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1 || matches[0].GetProperty("sha256").GetString() != expectedSourceHashes[i])
                throw new InvalidDataException("Source receipt paths/hashes do not match the pinned active projection.");
        }

        byte[] captureBytes = ReadLimited(options["--source-capture"], 32 * 1024 * 1024);
        using JsonDocument capture = JsonDocument.Parse(captureBytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf }) ? captureBytes.AsMemory(3) : captureBytes.AsMemory());
        if (!string.Equals(Path.GetFullPath(capture.RootElement.GetProperty("project").GetString()!), projectPath, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Captured project path differs from active HybridCPU_ISE project.");
        if (!File.Exists(projectPath) || Sha(ReadLimited(projectPath, MaxSourceBytes)) != capture.RootElement.GetProperty("projectSha256").GetString())
            throw new InvalidDataException("Active project bytes differ from the selected source capture.");
        JsonElement[] capturedFiles = capture.RootElement.GetProperty("files").EnumerateArray().ToArray();
        string[] activeCompilePaths = capturedFiles.Select(f => Path.GetFullPath(f.GetProperty("path").GetString()!)).ToArray();
        if (activeCompilePaths.Length == 0 || activeCompilePaths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != activeCompilePaths.Length)
            throw new InvalidDataException("Captured active Compile list is empty or contains duplicate paths.");
        for (int i = 0; i < sourcePaths.Length; i++)
        {
            JsonElement[] matches = capturedFiles.Where(f => string.Equals(Path.GetFullPath(f.GetProperty("path").GetString()!), sourcePaths[i], StringComparison.OrdinalIgnoreCase)).ToArray();
            if (matches.Length != 1 || matches[0].GetProperty("status").GetString() != "captured")
                throw new InvalidDataException("Candidate source is absent or not captured in the active project closure: " + relativeSources[i]);
            byte[] current = ReadLimited(sourcePaths[i], MaxSourceBytes);
            if (Sha(current) != expectedSourceHashes[i] || Sha(current) != matches[0].GetProperty("sha256").GetString() ||
                current.LongLength != matches[0].GetProperty("length").GetInt64())
                throw new InvalidDataException("Active candidate source differs from its pinned capture: " + relativeSources[i]);
        }
        string[] classSourcePaths = classRelativeSources.Select(p => Path.GetFullPath(Path.Combine(root, p.Replace('/', Path.DirectorySeparatorChar)))).ToArray();
        JsonElement classProjection = sr.GetProperty("classAdmissionProjection");
        if (classProjection.GetProperty("schema").GetString() != "circuitweave.hybridcpu-scheduler-class-admission/v1" ||
            classProjection.GetProperty("status").GetString() != "source-bounded-class-admission-reference-model" ||
            classProjection.GetProperty("cases").GetInt32() != 264 ||
            classProjection.GetProperty("source").GetArrayLength() != classSourcePaths.Length)
            throw new InvalidDataException("Class-admission source projection receipt schema or case count differs.");
        for (int i = 0; i < classSourcePaths.Length; i++)
        {
            JsonElement[] projectionMatches = classProjection.GetProperty("source").EnumerateArray().Where(x =>
                string.Equals(Path.GetFullPath(x.GetProperty("path").GetString()!), classSourcePaths[i], StringComparison.OrdinalIgnoreCase)).ToArray();
            JsonElement[] captureMatches = capturedFiles.Where(x =>
                string.Equals(Path.GetFullPath(x.GetProperty("path").GetString()!), classSourcePaths[i], StringComparison.OrdinalIgnoreCase)).ToArray();
            if (projectionMatches.Length != 1 || projectionMatches[0].GetProperty("sha256").GetString() != classExpectedHashes[i] ||
                captureMatches.Length != 1 || captureMatches[0].GetProperty("status").GetString() != "captured")
                throw new InvalidDataException("Class-admission source is missing or not pinned to the active capture: " + classRelativeSources[i]);
            byte[] current = ReadLimited(classSourcePaths[i], MaxSourceBytes);
            if (Sha(current) != classExpectedHashes[i] || Sha(current) != captureMatches[0].GetProperty("sha256").GetString() ||
                current.LongLength != captureMatches[0].GetProperty("length").GetInt64())
                throw new InvalidDataException("Class-admission source differs from its pinned capture: " + classRelativeSources[i]);
        }
        using JsonDocument goldenComparison = JsonDocument.Parse(ReadLimited(Path.Combine(runPath, "golden-scheduler-source-comparison-6946ccab.json"), 64 * 1024));
        JsonElement golden = goldenComparison.RootElement;
        if (golden.GetProperty("schema").GetString() != "circuitweave.hybridcpu-golden-source-comparison/v1" ||
            golden.GetProperty("goldenCommit").GetString() != "6946ccab9d888f7dae0a4d8e18480f436138acd9" ||
            golden.GetProperty("selectedDirtyIseHead").GetString() != expectedHead ||
            !golden.GetProperty("gitObjectVerified").GetBoolean() || golden.GetProperty("files").GetArrayLength() != 7)
            throw new InvalidDataException("Golden source comparison receipt is missing or does not identify the pinned upstream commit.");
        Dictionary<string, string> activeGoldenPins = relativeSources.Concat(classRelativeSources)
            .Select((path, i) => (path, hash: i < relativeSources.Length ? expectedSourceHashes[i] : classExpectedHashes[i - relativeSources.Length]))
            .GroupBy(x => x.path, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().hash, StringComparer.Ordinal);
        foreach (JsonElement entry in golden.GetProperty("files").EnumerateArray())
            if (!activeGoldenPins.TryGetValue(entry.GetProperty("path").GetString()!, out string? activeHash) ||
                entry.GetProperty("liveSha256").GetString() != activeHash ||
                entry.GetProperty("byteIdentical").GetBoolean() != (entry.GetProperty("liveSha256").GetString() == entry.GetProperty("goldenSha256").GetString()))
                throw new InvalidDataException("Golden source comparison does not match the selected active source pins.");
        string selectedHead = await ReadGitHeadAsync(root).ConfigureAwait(false);
        if (selectedHead != expectedHead)
            throw new InvalidDataException("Selected ISE HEAD differs from the source projection base commit.");

        string[] artifacts =
        [
            "scheduler-outer-gate-refresh.hwir.json", "scheduler-outer-gate-refresh.mlir", "design.sv",
            "circt-export-mixed.txt", "scheduler-outer-gate-refresh.tb.sv", "scheduler-outer-gate-vectors.hex",
            "circt-version.txt", "iverilog-version.txt", "vvp-version.txt", "compile.log", "simulation.log",
            "scheduler-class-admission-vectors.json", "golden-scheduler-source-comparison-6946ccab.json"
        ];
        Dictionary<string, byte[]> runFiles = artifacts.ToDictionary(name => name, name => ReadLimited(Path.Combine(runPath, name),
            name.EndsWith(".hwir.json", StringComparison.Ordinal) ? 8 * 1024 * 1024 : 4 * 1024 * 1024), StringComparer.Ordinal);
        byte[] evidenceBytes = ReadLimited(Path.Combine(runPath, "run-evidence-receipt.json"), 64 * 1024);
        using JsonDocument evidence = JsonDocument.Parse(evidenceBytes);
        RejectDuplicateProperties(evidence.RootElement);
        JsonElement ev = evidence.RootElement;
        if (ev.GetProperty("schema").GetString() != runSchema || ev.GetProperty("status").GetString() != "PASS" ||
            ev.GetProperty("sourceProjectionReceiptSha256").GetString() != Sha(sourceProjectionBytes))
            throw new InvalidDataException("Run evidence receipt is missing, stale or invalid.");
        JsonElement eArtifacts = ev.GetProperty("artifacts");
        string ExpectedArtifactHash(string name) => eArtifacts.GetProperty(name).GetProperty("sha256").GetString()!;
        foreach (string name in artifacts)
            if (ExpectedArtifactHash(name) != Sha(runFiles[name]))
                throw new InvalidDataException("Run evidence artifact SHA mismatch: " + name);
        if (ExpectedArtifactHash("sourceProjectionReceipt.json") != Sha(sourceProjectionBytes))
            throw new InvalidDataException("Run evidence source-projection receipt hash mismatch.");
        JsonElement classEvidence = ev.GetProperty("classAdmission");
        if (classEvidence.GetProperty("result").GetString() != "PASS" ||
            classEvidence.GetProperty("cases").GetInt32() != 264 ||
            classEvidence.GetProperty("vectorSha256").GetString() != classProjection.GetProperty("vectorSha256").GetString() ||
            classEvidence.GetProperty("vectorsSha256").GetString() != Sha(runFiles["scheduler-class-admission-vectors.json"]))
            throw new InvalidDataException("Class-admission reference model evidence is missing, stale or invalid.");
        using (JsonDocument classVectors = JsonDocument.Parse(runFiles["scheduler-class-admission-vectors.json"]))
            if (classVectors.RootElement.ValueKind != JsonValueKind.Array || classVectors.RootElement.GetArrayLength() != 264)
                throw new InvalidDataException("Class-admission reference model vector count differs from receipt.");

        using JsonDocument candidateProjection = JsonDocument.Parse(runFiles["scheduler-outer-gate-refresh.hwir.json"]);
        string sourceBoundHwirSha = Sha(runFiles["scheduler-outer-gate-refresh.hwir.json"]);
        string mlirSha = Sha(runFiles["scheduler-outer-gate-refresh.mlir"]);
        string vectorSha = Sha(runFiles["scheduler-outer-gate-vectors.hex"]);
        string cleanRtlSha = Sha(runFiles["design.sv"]);
        JsonElement candidate = sr.GetProperty("candidate");
        if (candidate.GetProperty("sourceBoundHwirSha256").GetString() != sourceBoundHwirSha ||
            candidate.GetProperty("mlirSha256").GetString() != mlirSha ||
            candidate.GetProperty("vectorSha256").GetString() != vectorSha ||
            candidate.GetProperty("CanonicalDigest").GetString() != ev.GetProperty("canonicalHwirDigest").GetString())
            throw new InvalidDataException("Source projection, canonical HWIR, MLIR or vector identities are stale/mismatched.");
        if (candidate.GetProperty("inputBits").GetInt32() != 638 || candidate.GetProperty("outputBits").GetInt32() != 84 ||
            candidate.GetProperty("outputCount").GetInt32() != 36 ||
            candidateProjection.RootElement.GetProperty("modules").GetArrayLength() != 1 ||
            candidateProjection.RootElement.GetProperty("topModule").GetString() != "smt_outer_gate_refresh_projection")
            throw new InvalidDataException("Bounded candidate shape differs from the source-projection receipt.");

        CanonicalHwirSerializer serializer = new CanonicalHwirSerializer();
        HwDesign design = serializer.Deserialize(runFiles["scheduler-outer-gate-refresh.hwir.json"]);
        string computedCanonicalDigest = serializer.ComputeSha256(design);
        if (computedCanonicalDigest != ev.GetProperty("canonicalHwirDigest").GetString() ||
            !serializer.Serialize(new HwValidatedDesign(design, computedCanonicalDigest, [])).AsSpan()
                .SequenceEqual(runFiles["scheduler-outer-gate-refresh.hwir.json"]))
            throw new InvalidDataException("Canonical HWIR bytes are not stable under deserialization/serialization.");
        HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(design);
        if (!validation.Accepted || validation.Validated is null || validation.Validated.CanonicalDigest != ev.GetProperty("canonicalHwirDigest").GetString())
            throw new InvalidDataException("Candidate failed fail-closed canonical HWIR validation.");
        HwSourceOrigin? topOrigin = design.Modules.Single(m => m.Id == design.TopModule).Origin;
        if (topOrigin is null || topOrigin.Repository != "HybridCPU-v2" || topOrigin.Commit != expectedHead ||
            topOrigin.Path != relativeSources[0] || topOrigin.Type != "YAKSys_Hybrid_CPU.Core.MicroOpScheduler" ||
            topOrigin.Member != "PackBundleIntraCoreSmt")
            throw new InvalidDataException("Canonical HWIR top origin differs from the selected source symbol/base commit.");

        string rawExport = StrictUtf8.GetString(runFiles["circt-export-mixed.txt"]);
        int endModule = rawExport.IndexOf("endmodule", StringComparison.Ordinal);
        if (endModule < 0)
            throw new InvalidDataException("CIRCT export does not contain a Verilog module.");
        int end = endModule + "endmodule".Length;
        if (end < rawExport.Length && rawExport[end] == '\r') end++;
        if (end < rawExport.Length && rawExport[end] == '\n') end++;
        byte[] extractedRtl = StrictUtf8.GetBytes(rawExport[..end]);
        if (!extractedRtl.AsSpan().SequenceEqual(runFiles["design.sv"]))
            throw new InvalidDataException("Clean RTL is not the exact first module emitted by the pinned CIRCT export.");
        if (!StrictUtf8.GetString(runFiles["circt-version.txt"]).Contains("CIRCT firtool-1.160.0", StringComparison.Ordinal) ||
            !StrictUtf8.GetString(runFiles["iverilog-version.txt"]).Contains("Icarus Verilog version 12.0", StringComparison.Ordinal) ||
            !StrictUtf8.GetString(runFiles["vvp-version.txt"]).Contains("Icarus Verilog runtime version 12.0", StringComparison.Ordinal))
            throw new InvalidDataException("Required RTL and simulator versions do not match the run evidence.");
        if (!StrictUtf8.GetString(runFiles["compile.log"]).Trim().Equals(string.Empty, StringComparison.Ordinal))
            throw new InvalidDataException("Icarus compile log is not an empty successful compile log.");
        string simulationText = StrictUtf8.GetString(runFiles["simulation.log"]);
        if (!simulationText.Contains("PASS 521 four-attempt outer-gate state vectors", StringComparison.Ordinal) ||
            ev.GetProperty("simulation").GetProperty("vectors").GetInt32() != 521 ||
            ev.GetProperty("simulation").GetProperty("result").GetString() != "PASS" ||
            ev.GetProperty("simulation").GetProperty("logSha256").GetString() != Sha(runFiles["simulation.log"]) ||
            ev.GetProperty("rtlSha256").GetString() != cleanRtlSha ||
            ev.GetProperty("mlirSha256").GetString() != mlirSha ||
            ev.GetProperty("vectorsSha256").GetString() != vectorSha)
            throw new InvalidDataException("Independent simulator result is missing, stale or invalid.");
        int vectorCount = 0;
        foreach (string line in StrictUtf8.GetString(runFiles["scheduler-outer-gate-vectors.hex"]).Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] fields = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            string outputHex = fields.Length == 2 ? fields[1] : string.Empty;
            if (outputHex.Length == 22 && outputHex[0] == '0') outputHex = outputHex[1..];
            if (fields.Length != 2 || fields[0].Length != 160 || outputHex.Length != 21 ||
                !fields[0].All(Uri.IsHexDigit) || !fields[1].All(Uri.IsHexDigit))
                throw new InvalidDataException("Source projection vectors do not use fixed-width 638/84-bit hexadecimal rows.");
            vectorCount++;
        }
        if (vectorCount != 521)
            throw new InvalidDataException("Source projection vector row count differs from receipt.");

        string inventoryPath = options["--source-inventory"];
        string reportPath = options["--inventory-report"];
        string capturePath = options["--source-capture"];
        string graphPath = options["--project-graph"];
        string importsPath = options["--msbuild-imports"];
        string dependencyPath = options["--dependency-index"];
        byte[] inventory = InventoryEvidenceValidator.ValidateAndAnnotate(ReadLimited(inventoryPath, 32 * 1024 * 1024), reportPath, capturePath, graphPath, importsPath);
        byte[] capturedSources = InventoryEvidenceValidator.CreateCapturedSources(inventory, reportPath);
        byte[] dependencies = ReadLimited(dependencyPath, 32 * 1024 * 1024);
        InventoryEvidenceValidator.ValidateDependencies(dependencies, reportPath);

        string[] requiredInputs = [options["--source-inventory"], reportPath, capturePath, graphPath, importsPath, dependencyPath, projectPath, .. sourcePaths, .. classSourcePaths];
        Dictionary<string, string> inputPins = requiredInputs.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(p => Path.GetFullPath(p), p => Sha(ReadLimited(p, 128 * 1024 * 1024)), StringComparer.OrdinalIgnoreCase);
        foreach ((string path, string hash) in inputPins)
            if (Sha(ReadLimited(path, 128 * 1024 * 1024)) != hash)
                throw new InvalidDataException("Source/inventory input changed during publication preparation: " + path);

        byte[] canonicalHwir = serializer.Serialize(validation.Validated);
        byte[] provenance = Bytes(new
        {
            schema = "circuitweave.scheduler-outer-gate-refresh-publication-provenance/v1",
            status = "candidateOnly",
            repository = "https://github.com/yuriyyak23/HybridCPU-v2",
            baseCommit = expectedHead,
            dirtyTree = true,
            sourceCaptureSha256 = Sha(captureBytes),
            sources = relativeSources.Select((path, i) => new { path, sha256 = expectedSourceHashes[i] }).ToArray(),
            sourceMemberIds = sr.GetProperty("sourceMemberIds").EnumerateArray().Select(x => x.GetString()).ToArray(),
            canonicalHwirDigest = validation.Validated.CanonicalDigest,
            candidateScope = "four-attempt combinational projection of modeled VT memory capacity and global/read/write/per-bank issue budgets plus bundle-local store-bank collision state",
            evidenceScope = "CIRCT firtool-1.160.0 RTL export byte-matched to clean single-module RTL; Icarus 12.0 passed exactly 521 oracle vectors. This is simulation evidence for the bounded projection, not source-to-RTL equivalence.",
            excluded = new[] { "source replay-certificate legality", "per-attempt bank-pending refresh", "candidate ordering/ranking", "full class/lane admission", "fourth-rank contract", "scheduler clock/reset/state", "physical RAM timing", "Processor integration", "Golden equivalence" },
            sourceProjectionReceiptSha256 = Sha(sourceProjectionBytes),
            runEvidenceReceiptSha256 = Sha(evidenceBytes),
            rtlSha256 = cleanRtlSha,
            vectorSha256 = vectorSha
        });
        List<StudioSupplementArtifact> supplements =
        [
            new("scheduler-outer-gate-refresh-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Sha(inventory)),
            new("scheduler-outer-gate-refresh-captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", capturedSources, Sha(capturedSources)),
            new("scheduler-outer-gate-refresh-source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencies, Sha(dependencies)),
            new("scheduler-outer-gate-refresh-canonical-hwir", StudioArtifactKind.CandidateRunProvenance, "scheduler-outer-gate-refresh-canonical-hwir.json", canonicalHwir, Sha(canonicalHwir)),
            new("scheduler-outer-gate-refresh-mlir", StudioArtifactKind.Mlir, "scheduler-outer-gate-refresh.mlir", runFiles["scheduler-outer-gate-refresh.mlir"], mlirSha),
            new("scheduler-outer-gate-refresh-rtl", StudioArtifactKind.SystemVerilog, "scheduler-outer-gate-refresh.sv", runFiles["design.sv"], cleanRtlSha),
            new("scheduler-outer-gate-refresh-circt-export", StudioArtifactKind.CandidateRunProvenance, "circt-export-mixed.txt", runFiles["circt-export-mixed.txt"], Sha(runFiles["circt-export-mixed.txt"])),
            new("scheduler-outer-gate-refresh-vectors", StudioArtifactKind.CandidateRunProvenance, "scheduler-outer-gate-refresh-vectors.hex", runFiles["scheduler-outer-gate-vectors.hex"], vectorSha),
            new("scheduler-outer-gate-refresh-class-admission-vectors", StudioArtifactKind.CandidateRunProvenance, "scheduler-class-admission-vectors.json", runFiles["scheduler-class-admission-vectors.json"], Sha(runFiles["scheduler-class-admission-vectors.json"])),
            new("scheduler-outer-gate-refresh-testbench", StudioArtifactKind.CandidateRunProvenance, "scheduler-outer-gate-refresh.tb.sv", runFiles["scheduler-outer-gate-refresh.tb.sv"], Sha(runFiles["scheduler-outer-gate-refresh.tb.sv"])),
            new("scheduler-outer-gate-refresh-source-projection-receipt", StudioArtifactKind.CandidateRunProvenance, "source-projection-receipt.json", sourceProjectionBytes, Sha(sourceProjectionBytes)),
            new("scheduler-outer-gate-refresh-golden-source-comparison", StudioArtifactKind.CandidateRunProvenance, "golden-scheduler-source-comparison-6946ccab.json", runFiles["golden-scheduler-source-comparison-6946ccab.json"], Sha(runFiles["golden-scheduler-source-comparison-6946ccab.json"])),
            new("scheduler-outer-gate-refresh-run-evidence", StudioArtifactKind.CandidateRunProvenance, "run-evidence-receipt.json", evidenceBytes, Sha(evidenceBytes)),
            new("scheduler-outer-gate-refresh-simulation-log", StudioArtifactKind.CandidateRunProvenance, "simulation.log", runFiles["simulation.log"], Sha(runFiles["simulation.log"])),
            new("scheduler-outer-gate-refresh-circt-version", StudioArtifactKind.CandidateRunProvenance, "circt-version.txt", runFiles["circt-version.txt"], Sha(runFiles["circt-version.txt"])),
            new("scheduler-outer-gate-refresh-iverilog-version", StudioArtifactKind.CandidateRunProvenance, "iverilog-version.txt", runFiles["iverilog-version.txt"], Sha(runFiles["iverilog-version.txt"])),
            new("scheduler-outer-gate-refresh-vvp-version", StudioArtifactKind.CandidateRunProvenance, "vvp-version.txt", runFiles["vvp-version.txt"], Sha(runFiles["vvp-version.txt"])),
            new("scheduler-outer-gate-refresh-publication-provenance", StudioArtifactKind.CandidateRunProvenance, "source-provenance.json", provenance, Sha(provenance))
        ];
        foreach ((string path, string hash) in inputPins)
            if (Sha(ReadLimited(path, 128 * 1024 * 1024)) != hash)
                throw new InvalidDataException("Source/inventory input changed immediately before publication: " + path);
        StudioCompilerPublicationRequest request = new(
            "hybridcpu-scheduler-outer-gate-refresh",
            "HybridCPU four-attempt scheduler outer-gate refresh (candidate only)",
            validation.Validated.CanonicalDigest,
            validation.Validated,
            new HwTargetDescription("portable", "generic", "circt-cli"),
            [
                new(CompilationStage.SymbolResolution, CompilationStageStatus.Completed, "Four active source files were hash-pinned to the captured Debug project Compile set and top source origin."),
                new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Canonical HWIR round-tripped byte-identically and passed FailClosedHardwareIrValidator."),
                new(CompilationStage.RtlEmission, CompilationStageStatus.Completed, "CIRCT firtool 1.160.0 export reproduced the clean RTL byte-for-byte from the pinned MLIR; RTL is only the bounded candidate."),
                new(CompilationStage.IndependentVerification, CompilationStageStatus.Completed, "Icarus 12.0 independently simulated the bounded candidate against 521 C# source-projection oracle vectors; no Golden/source-to-RTL equivalence."),
                new(CompilationStage.EvidencePromotion, CompilationStageStatus.NotRun, "Candidate remains StructuralOnly; no evidence promotion or Verified claim.")
            ],
            Supplements: supplements,
            SourceDigest: expectedSourceHashes[0]);
        StudioPublicationReceipt published = await new StudioSnapshotPublisher().PublishAsync(request, workspace).ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schemaVersion = ReportSchema,
            command = "studio publish-scheduler-outer-gate-refresh",
            status = "candidateOnly",
            manifestPath = published.StableManifestPath,
            snapshotSha256 = published.SnapshotDigest,
            hwirSha256 = validation.Validated.CanonicalDigest,
            modules = design.Modules.Count,
            sourceSymbols = capturedFiles.Length,
            vectors = vectorCount,
            rtlSha256 = cleanRtlSha,
            trust = "StructuralOnly",
            diagnostic = "Four-attempt combinational scheduler projection only; source replay legality, fresh bank-pending, ranking, class/lane admission, physical state/RAM and Processor equivalence remain unqualified."
        }, Json));
        return 0;
    }

    private static async Task<string> ReadGitHeadAsync(string root)
    {
        ProcessStartInfo start = new ProcessStartInfo("git") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (string arg in new[] { "-C", root, "rev-parse", "HEAD" }) start.ArgumentList.Add(arg);
        using Process process = Process.Start(start) ?? throw new InvalidDataException("Cannot start git to verify selected source HEAD.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(); Task<string> stderr = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        try { await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { process.Kill(entireProcessTree: true); throw new InvalidDataException("Git HEAD verification timed out."); }
        string head = (await stdout.ConfigureAwait(false)).Trim();
        _ = await stderr.ConfigureAwait(false);
        if (process.ExitCode != 0 || head.Length != 40 || !head.All(Uri.IsHexDigit))
            throw new InvalidDataException("Selected source root has no valid Git HEAD.");
        return head.ToLowerInvariant();
    }

    private static async Task<string> EvaluateSchedulerProjectAsync(string project, string scheduler, string method, string[] capturedCompile)
    {
        ProcessStartInfo start = new System.Diagnostics.ProcessStartInfo("dotnet") { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (string? arg in new[] { "msbuild", project, "-nologo", "-getProperty:Configuration,TargetFramework,DefineConstants,EnableInternalTestHooks,CheckForOverflowUnderflow", "-getItem:Compile", "-p:Configuration=Debug", "-p:EnableInternalTestHooks=true" }) start.ArgumentList.Add(arg);
        using Process process = System.Diagnostics.Process.Start(start) ?? throw new InvalidDataException("Cannot start MSBuild evaluation.");
        Task<string> stdout = process.StandardOutput.ReadToEndAsync(); Task<string> stderr = process.StandardError.ReadToEndAsync();
        using CancellationTokenSource timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        try { await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false); }
        catch (OperationCanceledException) { process.Kill(entireProcessTree: true); throw new InvalidDataException("MSBuild evaluation timed out."); }
        string text = await stdout.ConfigureAwait(false); _ = await stderr.ConfigureAwait(false);
        if (process.ExitCode != 0 || text.Length > 16 * 1024 * 1024) throw new InvalidDataException("MSBuild evaluation failed or exceeded budget.");
        using JsonDocument doc = JsonDocument.Parse(text); JsonElement props = doc.RootElement.GetProperty("Properties");
        string Get(string key) => props.GetProperty(key).GetString() ?? "";
        if (Get("Configuration") != "Debug" || Get("TargetFramework") != "net11.0" || Get("EnableInternalTestHooks") != "true" ||
            Get("CheckForOverflowUnderflow") != "false" || !Get("DefineConstants").Split(';').Contains("TESTING", StringComparer.Ordinal))
            throw new InvalidDataException("Scheduler MSBuild configuration or overflow differs.");
        string[] compile = doc.RootElement.GetProperty("Items").GetProperty("Compile").EnumerateArray().Select(x => Path.GetFullPath(x.GetProperty("FullPath").GetString()!)).ToArray();
        if (compile.Length != capturedCompile.Length || compile.Distinct(StringComparer.OrdinalIgnoreCase).Count() != compile.Length ||
            !new HashSet<string>(compile, StringComparer.OrdinalIgnoreCase).SetEquals(capturedCompile))
            throw new InvalidDataException("Evaluated Compile paths differ from source capture.");
        foreach (string? source in new[] { scheduler, method })
            if (compile.Count(x => string.Equals(x, Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase)) != 1)
                throw new InvalidDataException("Scheduler source is not uniquely active in MSBuild Compile.");
        return JsonSerializer.Serialize(new { configuration = Get("Configuration"), targetFramework = Get("TargetFramework"), defines = Get("DefineConstants"),
            enableInternalTestHooks = Get("EnableInternalTestHooks"), checkForOverflowUnderflow = Get("CheckForOverflowUnderflow"), compileCount = compile.Length,
            compilePathsSha256 = Sha(Encoding.UTF8.GetBytes(string.Join("\n", compile.Select(x => x.ToUpperInvariant()).Order(StringComparer.Ordinal)))) });
    }

    private static async Task<int> PublishCsrAccessAsync(string[] args)
    {
        Dictionary<string, string> options = ParseOptions(args,
            ["--csr-file", "--policy-file", "--base-commit", "--candidate-run", "--source-inventory", "--captured-sources", "--source-dependencies", "--testbench", "--output"]);
        string commit = options["--base-commit"];
        if (commit.Length != 40 || commit.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new CliRefusal("HWC1403", "--base-commit must be a 40-character lowercase Git commit id.");
        string run = Path.GetFullPath(options["--candidate-run"]);
        if (!Path.IsPathFullyQualified(options["--candidate-run"]) || !Directory.Exists(run))
            throw new CliRefusal("HWC1403", "Candidate run must be an existing absolute directory.");
        for (DirectoryInfo? info = new DirectoryInfo(run); info is not null; info = info.Parent)
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new CliRefusal("HWC1403", "Linked candidate run or ancestor is unsupported.");

        byte[] csr = ReadLimited(options["--csr-file"], MaxSourceBytes);
        byte[] policy = ReadLimited(options["--policy-file"], MaxSourceBytes);
        var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-hwir-comb-v1", "circt-cli");
        HwValidatedDesign design = BridgeHwirCsrAccess.Compile(csr, policy, commit, toolchain);
        byte[] hwir = ReadLimited(Path.Combine(run, "csr-access.hwir.json"), 16 * 1024 * 1024);
        byte[] mlir = ReadLimited(Path.Combine(run, "csr-access.mlir"), 16 * 1024 * 1024);
        HardwareMlirModule freshlyLowered = new HierarchicalCirctMlirLowerer().LowerToMlir(design,
            new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>()));
        byte[] rtl = ReadLimited(Path.Combine(run, "csr-access.sv"), 16 * 1024 * 1024);
        byte[] vectors = ReadLimited(Path.Combine(run, "csr-access-vectors.txt"), 16 * 1024 * 1024);
        byte[] simulation = ReadLimited(Path.Combine(run, "simulation.log"), 64 * 1024);
        byte[] circtLog = ReadLimited(Path.Combine(run, "circt.log"), 1024 * 1024);
        byte[] iverilogLog = ReadLimited(Path.Combine(run, "iverilog.log"), 1024 * 1024);
        byte[] receipt = ReadLimited(Path.Combine(run, "csr-access-run.json"), 128 * 1024);
        byte[] testbench = ReadLimited(options["--testbench"], 64 * 1024);
        using (JsonDocument report = JsonDocument.Parse(receipt))
        {
            JsonElement root = report.RootElement;
            string Get(string name) => root.GetProperty(name).GetString() ?? "";
            if (Get("schema") != "circuitweave.csr-access-run/v1" || Get("status") != "candidate-rtl-simulated" ||
                Get("hwirSha256") != design.CanonicalDigest || Get("hwirArtifactSha256") != Sha(hwir) ||
                !hwir.SequenceEqual(new CanonicalHwirSerializer().Serialize(design)) ||
                Get("mlirSha256") != Sha(mlir) || Get("rtlSha256") != Sha(rtl) || Get("vectorsSha256") != Sha(vectors) ||
                !mlir.SequenceEqual(Encoding.UTF8.GetBytes(freshlyLowered.Text)) ||
                Get("simulationLogSha256") != Sha(simulation) || Get("circtLogSha256") != Sha(circtLog) ||
                Get("iverilogLogSha256") != Sha(iverilogLog) || Get("testbenchSha256") != Sha(testbench) ||
                root.GetProperty("sourceSha256").GetProperty("csrFile").GetString() != Sha(csr) ||
                root.GetProperty("sourceSha256").GetProperty("policy").GetString() != Sha(policy) ||
                root.GetProperty("sourceVectorCount").GetInt32() != 105808 || root.GetProperty("simulatedVectorCount").GetInt32() != 105808 ||
                Get("simulationResult") != "PASS CsrAccess: 105808 raw-enum expectation vectors" ||
                Get("circtArchiveSha256") != "1dd7ecc0b24706c77da9f09a0578ccfd9385773271e83321737d255f2d86c823" ||
                Get("circtExecutableSha256") != "187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e" ||
                Get("iverilogExecutableSha256") != "a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631" ||
                !Encoding.UTF8.GetString(simulation).StartsWith("PASS CsrAccess: 105808 raw-enum expectation vectors", StringComparison.Ordinal) ||
                !Encoding.UTF8.GetString(circtLog).Contains("CIRCT firtool-1.160.0", StringComparison.Ordinal) ||
                !Encoding.UTF8.GetString(iverilogLog).StartsWith("Icarus Verilog version 12.0 (stable)", StringComparison.Ordinal))
                throw new CliRefusal("HWC1430", "Candidate run receipt or one of its source/tool/output hashes does not match.");
        }

        byte[] inventory = ReadLimited(options["--source-inventory"], 64 * 1024 * 1024);
        byte[] capture = ReadLimited(options["--captured-sources"], 64 * 1024 * 1024);
        byte[] dependencies = ReadLimited(options["--source-dependencies"], 64 * 1024 * 1024);
        using (JsonDocument captureDoc = JsonDocument.Parse(capture))
        using (JsonDocument inventoryDoc = JsonDocument.Parse(inventory))
        using (JsonDocument dependencyDoc = JsonDocument.Parse(dependencies))
        {
            JsonElement cap = captureDoc.RootElement;
            if (cap.GetProperty("schema").GetString() != "circuitweave.captured-sources/v1" ||
                cap.GetProperty("inventorySha256").GetString() != Sha(inventory) ||
                inventoryDoc.RootElement.GetProperty("semanticReportSha256").GetString() != dependencyDoc.RootElement.GetProperty("semanticReportSha256").GetString())
                throw new CliRefusal("HWC1431", "Source capture, inventory, or dependency report identities differ.");
            string[] paths = [Path.GetFullPath(options["--csr-file"]), Path.GetFullPath(options["--policy-file"])];
            byte[][] sources = [csr, policy];
            Dictionary<string, JsonElement> captured = cap.GetProperty("files").EnumerateArray()
                .ToDictionary(x => x.GetProperty("path").GetString()!, StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < paths.Length; i++)
                if (!captured.TryGetValue(paths[i], out JsonElement item) ||
                    !item.GetProperty("bytes").GetBytesFromBase64().SequenceEqual(sources[i]))
                    throw new CliRefusal("HWC1432", "Active CSR source bytes differ from the captured source snapshot.");
        }

        var supplements = new[]
        {
            new StudioSupplementArtifact("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Sha(inventory)),
            new StudioSupplementArtifact("captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", capture, Sha(capture)),
            new StudioSupplementArtifact("source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencies, Sha(dependencies)),
            new StudioSupplementArtifact("csr-access-mlir", StudioArtifactKind.Mlir, "csr-access.mlir", mlir, Sha(mlir)),
            new StudioSupplementArtifact("csr-access-run-hwir", StudioArtifactKind.CandidateRunProvenance, "csr-access-run-hwir.json", hwir, Sha(hwir)),
            new StudioSupplementArtifact("csr-access-rtl", StudioArtifactKind.SystemVerilog, "csr-access.sv", rtl, Sha(rtl)),
            new StudioSupplementArtifact("csr-access-vectors", StudioArtifactKind.CandidateRunProvenance, "csr-access-vectors.txt", vectors, Sha(vectors)),
            new StudioSupplementArtifact("csr-access-testbench", StudioArtifactKind.CandidateRunProvenance, "CsrAccessVectors.sv", testbench, Sha(testbench)),
            new StudioSupplementArtifact("csr-access-simulation", StudioArtifactKind.CandidateRunProvenance, "simulation.log", simulation, Sha(simulation)),
            new StudioSupplementArtifact("csr-access-circt-log", StudioArtifactKind.CandidateRunProvenance, "circt.log", circtLog, Sha(circtLog)),
            new StudioSupplementArtifact("csr-access-iverilog-log", StudioArtifactKind.CandidateRunProvenance, "iverilog.log", iverilogLog, Sha(iverilogLog)),
            new StudioSupplementArtifact("csr-access-run-receipt", StudioArtifactKind.CandidateRunProvenance, "csr-access-run.json", receipt, Sha(receipt))
        };
        CompilationStageRecord[] stages = Enum.GetValues<CompilationStage>().Select(s => new CompilationStageRecord(s,
            s switch
            {
                CompilationStage.HardwareIrValidation or CompilationStage.RtlEmission => CompilationStageStatus.Completed,
                _ => CompilationStageStatus.NotRun
            },
            s switch
            {
                CompilationStage.HardwareIrValidation => "Source-pinned bounded CSR access HWIR validated.",
                CompilationStage.RtlEmission => "CIRCT output and finite Icarus candidate vectors matched the separate expectation runner; no Golden equivalence.",
                _ => "Not run for this helper candidate."
            })).ToArray();
        var request = new StudioCompilerPublicationRequest("hybridcpu-csr-access",
            "HybridCPU CSR access-policy combinational candidate", "csr-access-" + design.CanonicalDigest[..12], design,
            new HwTargetDescription("combinational", "generic", "circt", "HWIR comb candidate"), stages,
            Supplements: supplements, SourceDigest: Sha(csr.Concat(policy).ToArray()));
        StudioPublicationReceipt published = await new StudioSnapshotPublisher().PublishAsync(request, Workspace(options["--output"])).ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new { schemaVersion = ReportSchema, command = "studio publish-csr-access", status = "candidateOnly",
            manifestPath = published.StableManifestPath, snapshotId = published.SnapshotDigest, hwirSha256 = design.CanonicalDigest,
            diagnostic = "CsrFile address registration/storage/reservation and Processor integration are not elaborated; no Golden equivalence." }, Json));
        return 0;
    }

    private static async Task<int> PublishWordDispatchAsync(string[] args)
    {
        List<string> names = new List<string> { "--working-source", "--enum-source", "--git-root", "--manifest", "--output", "--source-inventory", "--inventory-report", "--source-capture", "--project-graph", "--dependency-index", "--msbuild-imports" };
        if (args.Contains("--candidate-run", StringComparer.Ordinal)) names.Add("--candidate-run");
        if (args.Contains("--include-direct", StringComparer.Ordinal)) names.Add("--include-direct");
        if (args.Contains("--include-shifts", StringComparer.Ordinal)) names.Add("--include-shifts");
        if (args.Contains("--include-extensions", StringComparer.Ordinal)) names.Add("--include-extensions");
        if (args.Contains("--include-narrow", StringComparer.Ordinal)) names.Add("--include-narrow");
        if (args.Contains("--include-address", StringComparer.Ordinal)) names.Add("--include-address");
        if (args.Contains("--include-logic", StringComparer.Ordinal)) names.Add("--include-logic");
        if (args.Contains("--include-immediate", StringComparer.Ordinal)) names.Add("--include-immediate");
        if (args.Contains("--include-word-divrem", StringComparer.Ordinal)) names.Add("--include-word-divrem");
        if (args.Contains("--include-carryless", StringComparer.Ordinal)) names.Add("--include-carryless");
        if (args.Contains("--include-high-multiply", StringComparer.Ordinal)) names.Add("--include-high-multiply");
        if (args.Contains("--include-wide-divrem", StringComparer.Ordinal)) names.Add("--include-wide-divrem");
        if (args.Contains("--include-signed-rem", StringComparer.Ordinal)) names.Add("--include-signed-rem");
        Dictionary<string, string> options = ParseOptions(args, names.ToArray());
        bool includeDirect = options.TryGetValue("--include-direct", out string? directOption);
        bool includeShifts = options.TryGetValue("--include-shifts", out string? shiftOption);
        bool includeExtensions = options.TryGetValue("--include-extensions", out string? extensionOption);
        bool includeNarrow = options.TryGetValue("--include-narrow", out string? narrowOption);
        bool includeAddress = options.TryGetValue("--include-address", out string? addressOption);
        bool includeLogic = options.TryGetValue("--include-logic", out string? logicOption);
        bool includeImmediate = options.TryGetValue("--include-immediate", out string? immediateOption);
        bool includeWordDivRem = options.TryGetValue("--include-word-divrem", out string? wordDivRemOption);
        bool includeCarryless = options.TryGetValue("--include-carryless", out string? carrylessOption);
        bool includeHighMultiply = options.TryGetValue("--include-high-multiply", out string? highMultiplyOption);
        bool includeWideDivRem = options.TryGetValue("--include-wide-divrem", out string? wideDivRemOption);
        bool includeSignedRemainder = options.TryGetValue("--include-signed-rem", out string? signedRemOption);
        if (includeCarryless && (carrylessOption != "true" || !includeWordDivRem)) throw new InvalidDataException("Carryless dispatch requires --include-carryless true and word div/rem mode.");
        if (includeHighMultiply && (highMultiplyOption != "true" || !includeCarryless)) throw new InvalidDataException("High multiply dispatch requires --include-high-multiply true and carryless mode.");
        if (includeWideDivRem && (wideDivRemOption != "true" || !includeHighMultiply)) throw new InvalidDataException("Wide div/rem dispatch requires --include-wide-divrem true and high multiply mode.");
        if (includeSignedRemainder && (signedRemOption != "true" || !includeWideDivRem)) throw new InvalidDataException("Signed REM requires --include-signed-rem true and wide div/rem mode.");
        if (includeDirect && directOption != "true")
            throw new InvalidDataException("Extended dispatch requires --include-direct true.");
        if (includeShifts && (shiftOption != "true" || !includeDirect))
            throw new InvalidDataException("Shift dispatch requires --include-shifts true and --include-direct true.");
        if (includeExtensions && (extensionOption != "true" || !includeShifts))
            throw new InvalidDataException("Word extension dispatch requires --include-extensions true and shift mode.");
        if (includeNarrow && (narrowOption != "true" || !includeExtensions)) throw new InvalidDataException("Narrow extensions require word extension mode.");
        if (includeAddress && (addressOption != "true" || !includeNarrow)) throw new InvalidDataException("Address operations require narrow extension mode.");
        if (includeLogic && (logicOption != "true" || !includeAddress)) throw new InvalidDataException("Logic operations require address mode.");
        if (includeImmediate && (immediateOption != "true" || !includeLogic)) throw new InvalidDataException("Immediate shift requires logic mode.");
        if (includeWordDivRem && (wordDivRemOption != "true" || !includeImmediate)) throw new InvalidDataException("Word div/rem dispatch requires immediate mode.");
        string workspace = Workspace(options["--output"]);
        CapturedWordContext captured = CapturedWordContext.Create(options["--git-root"], options["--working-source"], options["--source-capture"]);
        string expectedEnum = Path.GetFullPath(Path.Combine(options["--git-root"], "HybridCPU_ISE", "NonRTL", "Arch", "Generated", "GeneratedIsaOpcodeValues.g.cs"));
        if (!string.Equals(expectedEnum, Path.GetFullPath(options["--enum-source"]), StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Opcode enum path is not the selected model source.");
        byte[] captureBytes = ReadLimited(options["--source-capture"], 32 * 1024 * 1024);
        ReadOnlyMemory<byte> captureJson = captureBytes;
        if (captureBytes.AsSpan().StartsWith(new byte[] { 0xef, 0xbb, 0xbf })) captureJson = captureJson[3..];
        using JsonDocument capture = JsonDocument.Parse(captureJson);
        JsonElement[] entries = capture.RootElement.GetProperty("files").EnumerateArray().Where(f =>
            string.Equals(Path.GetFullPath(f.GetProperty("path").GetString()!), expectedEnum, StringComparison.OrdinalIgnoreCase)).ToArray();
        if (entries.Length != 1 || entries[0].GetProperty("status").GetString() != "captured")
            throw new InvalidDataException("Opcode enum source is not uniquely captured.");
        byte[] enumBytes = ReadLimited(expectedEnum, MaxSourceBytes);
        string enumSha = entries[0].GetProperty("sha256").GetString()!;
        if (Sha(enumBytes) != enumSha || enumBytes.LongLength != entries[0].GetProperty("length").GetInt64())
            throw new InvalidDataException("Opcode enum bytes differ from capture.");
        byte[] aluBytes = ReadLimited(captured.SourcePath, MaxSourceBytes);
        HardwareBindingsManifest manifest = HardwareManifestCodec.Parse(StrictUtf8.GetString(ReadLimited(options["--manifest"], MaxManifestBytes)));
        HardwareBindingEntry binding = manifest.Bindings.Single(x => x.BindingId == BindingId);
        if (binding.Source.Commit != GoldenAddWordCandidateCompiler.GoldenCommit || binding.Source.SourceDigest is not null || binding.Source.SymbolDigest is not null)
            throw new InvalidDataException("Captured dispatcher requires the unpinned proposed source selector.");
        BridgeWordDispatchCandidate candidate = BridgeHwirWordDispatch.Compile(aluBytes, enumBytes, captured.SourceSha256, enumSha, captured.BaseCommit, binding, manifest.Toolchain, includeDirect, includeShifts, includeExtensions, includeNarrow, includeAddress, includeLogic, includeImmediate, includeWordDivRem, includeCarryless, includeHighMultiply, includeWideDivRem, includeSignedRemainder);
        HardwareMlirModule mlir = new HierarchicalCirctMlirLowerer().LowerToMlir(candidate.Design, new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string,string>()));
        byte[] mlirBytes = Encoding.UTF8.GetBytes(mlir.Text);
        if (Sha(mlirBytes) != mlir.ContentDigest) throw new InvalidDataException("Hierarchy MLIR digest differs.");
        byte[] inventory = InventoryEvidenceValidator.ValidateAndAnnotate(ReadLimited(options["--source-inventory"], 32 * 1024 * 1024), options["--inventory-report"], options["--source-capture"], options["--project-graph"], options["--msbuild-imports"]);
        byte[] sourceBytes = InventoryEvidenceValidator.CreateCapturedSources(inventory, options["--inventory-report"]);
        byte[] dependencies = ReadLimited(options["--dependency-index"], 32 * 1024 * 1024);
        InventoryEvidenceValidator.ValidateDependencies(dependencies, options["--inventory-report"]);
        BridgeHwirAddWordResult first = candidate.WordCandidates[0];
        byte[] bridgeBytes = Bytes(new { schema = "circuitweave.bridge-hwir-provenance/v1", status = "candidateUnqualified",
            sourceKind = "capturedWorkingTree", baseCommit = captured.BaseCommit, sourceCaptureSha256 = captured.CaptureSha256,
            sourceSnapshot = first.SourceSnapshot, metadataSha256 = first.MetadataSha256, originalSourceSha256 = captured.SourceSha256,
            hwirSha256 = candidate.Design.CanonicalDigest, dispatchObservation = candidate.Observation,
            scope = includeSignedRemainder ? "Partial source-derived eighty-six-opcode dispatch adding source-bounded signed REM and fatal_valid/UnknownException=7 for the exact CLR overflow operand pair; not an architectural trap, candidate-only." : includeWideDivRem ? "Partial source-derived eighty-five-opcode dispatch including source-bounded DIV/DIVU/REMU combinational restoring division; REM omitted because the captured signed remainder expression throws on long.MinValue % -1 and no trap mapping is proven; candidate-only." : includeHighMultiply ? "Partial source-derived eighty-two-opcode dispatch including source-bounded MULH/MULHU/MULHSU combinational high-product candidates; supported=false for all other opcodes; candidate-only." : includeCarryless ? "Partial source-derived seventy-nine-opcode dispatch including source-bounded CLMUL/CLMULH/CLMULR combinational polynomial windows; supported=false for all other opcodes; candidate-only." : includeWordDivRem ? "Partial source-derived seventy-six-opcode scalar dispatch including only DIVW/DIVUW/REMW/REMUW as the added div/rem subset; supported=false for all other opcodes; no independent proof." : includeImmediate ? "Partial source-derived seventy-two-opcode scalar dispatch including immediate, base shifts, comparisons and rotations: supported=false for all other opcodes; no independent proof." : includeLogic ? "Partial source-derived twenty-nine-opcode scalar dispatch: supported=false for all other opcodes; no independent proof." : includeAddress ? "Partial source-derived twenty-four-opcode scalar dispatch: supported=false for all other opcodes; no independent proof." : includeNarrow ? "Partial source-derived seventeen-opcode scalar dispatch: supported=false for all other opcodes; no independent proof." : includeExtensions ? "Partial source-derived fourteen-opcode scalar dispatch: supported=false for all other opcodes; no independent proof." : includeShifts ? "Partial source-derived twelve-opcode scalar dispatch: supported=false for all other opcodes; no independent proof." : includeDirect ? "Partial source-derived nine-opcode scalar dispatch: supported=false for all other opcodes; no independent proof." :
                "Partial source-derived word dispatch: supported=false for all other opcodes; no independent proof." });
        List<StudioSupplementArtifact> supplements = new List<StudioSupplementArtifact> {
            new("bridge-provenance", StudioArtifactKind.BridgeProvenance, "bridge-hwir-provenance.json", bridgeBytes, Sha(bridgeBytes)),
            new("hierarchy-mlir", StudioArtifactKind.Mlir, "hierarchy.mlir", mlirBytes, Sha(mlirBytes)),
            new("source-inventory", StudioArtifactKind.SourceInventory, "source-inventory.json", inventory, Sha(inventory)),
            new("captured-sources", StudioArtifactKind.CapturedSources, "captured-sources.json", sourceBytes, Sha(sourceBytes)),
            new("source-dependencies", StudioArtifactKind.SourceDependencies, "source-dependencies.json", dependencies, Sha(dependencies)) };
        if (options.TryGetValue("--candidate-run", out string? runDirectory))
        {
            if (!Path.IsPathFullyQualified(runDirectory) || !Directory.Exists(runDirectory) ||
                (File.GetAttributes(runDirectory) & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("Candidate run directory is missing, relative or linked.");
            string run = Path.GetFullPath(runDirectory);
            byte[] receiptBytes = ReadLimited(Path.Combine(run, "receipt.json"), 64 * 1024);
            using JsonDocument receiptDoc = JsonDocument.Parse(receiptBytes);
            RejectDuplicateProperties(receiptDoc.RootElement);
            JsonElement report = receiptDoc.RootElement;
            byte[] rtl = ReadLimited(Path.Combine(run, "dispatch.sv"), 1024 * 1024);
            byte[] wave = ReadLimited(Path.Combine(run, "dispatch.vcd"), 32 * 1024 * 1024);
            byte[] vectors = ReadLimited(Path.Combine(run, "vectors.txt"), includeSignedRemainder ? 48 * 1024 * 1024 : includeHighMultiply ? 36 * 1024 * 1024 : 32 * 1024 * 1024);
            if (report.GetProperty("schema").GetString() != (includeSignedRemainder ? "circuitweave.signed-rem-dispatch-source-oracle/v1" : includeWideDivRem ? "circuitweave.wide-divrem-dispatch-source-oracle/v1" : includeHighMultiply ? "circuitweave.high-multiply-dispatch-source-oracle/v1" : includeCarryless ? "circuitweave.carryless-dispatch-source-oracle/v1" : includeWordDivRem ? "circuitweave.word-divrem-dispatch-source-oracle/v1" : includeImmediate ? "circuitweave.immediate-dispatch-source-oracle/v1" : includeLogic ? "circuitweave.logic-dispatch-source-oracle/v1" : includeAddress ? "circuitweave.address-dispatch-source-oracle/v1" : includeNarrow ? "circuitweave.narrow-dispatch-source-oracle/v1" : includeExtensions ? "circuitweave.extension-dispatch-source-oracle/v1" : includeShifts ? "circuitweave.shift-dispatch-source-oracle/v1" : includeDirect ? "circuitweave.scalar-dispatch-source-oracle/v1" : "circuitweave.word-dispatch-source-oracle/v1") ||
                report.GetProperty("status").GetString() != "finite-candidate" || report.GetProperty("cases").GetInt32() != (includeSignedRemainder ? 377024 : includeWideDivRem ? 372640 : includeHighMultiply ? 359488 : includeCarryless ? 346336 : includeWordDivRem ? 333184 : includeImmediate ? 315648 : includeLogic ? 245920 : includeAddress ? 203520 : includeNarrow ? 144160 : includeExtensions ? 231168 : includeShifts ? 198144 : includeDirect ? 148608 : 49536) ||
                report.GetProperty("mlirSha256").GetString() != mlir.ContentDigest ||
                report.GetProperty("aluSha256").GetString() != captured.SourceSha256 || report.GetProperty("enumSha256").GetString() != enumSha ||
                report.GetProperty("rtlSha256").GetString() != Sha(rtl) || report.GetProperty("waveformSha256").GetString() != Sha(wave) ||
                report.GetProperty("vectorsSha256").GetString() != Sha(vectors))
                throw new InvalidDataException("Candidate run payload, source or MLIR identity differs.");
            if (includeSignedRemainder && (report.GetProperty("fatalCases").GetInt32() != 2 || report.GetProperty("fatalCode").GetInt32() != 7 || report.GetProperty("fatalOperandPair").GetString() != "8000000000000000:ffffffffffffffff")) throw new InvalidDataException("Signed REM receipt does not bind its source-proven exception pair and UnknownException code.");
            if (includeSignedRemainder) ValidateSignedRemVectors(vectors);
            byte[] note = Bytes(new { schema = "circuitweave.imported-windows-candidate/v1", status = "unattested-candidate",
                scope = "Caller-supplied run receipt and hashes match; producer did not execute or independently attest tools, vectors, RTL, waveform or equivalence.", receipt = report.Clone() });
            supplements.Add(new("windows-candidate-rtl", StudioArtifactKind.SystemVerilog, "candidate.sv", rtl, Sha(rtl)));
            supplements.Add(new("windows-candidate-waveform", StudioArtifactKind.VcdWaveform, "candidate.vcd", wave, Sha(wave)));
            supplements.Add(new("windows-candidate-receipt", StudioArtifactKind.CandidateRunProvenance, "candidate-receipt.json", note, Sha(note)));
        }
        captured.Recheck(options["--git-root"]);
        if (Sha(ReadLimited(expectedEnum, MaxSourceBytes)) != enumSha) throw new InvalidDataException("Opcode enum changed during publication.");
        CompilationStageRecord[] stages = [new(CompilationStage.SymbolResolution, CompilationStageStatus.Completed, "Selected word arms resolved from captured source."),
            new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Partial hierarchy validated; supported output excludes all other instructions."),
            new(CompilationStage.RtlEmission, CompilationStageStatus.NotRun, options.ContainsKey("--candidate-run") ? "Unattested external candidate RTL imported; producer emission not run." : "No RTL emitted by publisher."),
            new(CompilationStage.IndependentVerification, CompilationStageStatus.NotRun, "No independent full Compute verification."),
            new(CompilationStage.EvidencePromotion, CompilationStageStatus.NotRun, "No evidence promotion.")];
        StudioCompilerPublicationRequest request = new StudioCompilerPublicationRequest(includeDirect ? "hybridcpu-working-scalar-dispatch" : "hybridcpu-working-word-dispatch", includeDirect ? "HybridCPU partial scalar dispatch" : "HybridCPU partial word dispatch", candidate.Design.CanonicalDigest,
            candidate.Design, new HwTargetDescription("portable", "generic", "circt"), stages, Supplements: supplements, SourceDigest: captured.SourceSha256);
        StudioPublicationReceipt receipt = await new StudioSnapshotPublisher().PublishAsync(request, workspace).ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new { schemaVersion = ReportSchema, command = "studio publish-working-word-dispatch", status = "candidateOnly",
            manifestPath = receipt.StableManifestPath, snapshotDigest = receipt.SnapshotDigest, hwirSha256 = candidate.Design.CanonicalDigest,
            diagnostic = includeSignedRemainder ? "Eighty-six selected opcodes represented, adding signed REM with a source-proven fatal sideband for long.MinValue/-1 OverflowException; diagnostic code 7 is UnknownException in the caller projection, not an architectural trap or retire mapping; candidate-only." : includeWideDivRem ? "Eighty-five selected opcodes represented, adding source-bounded DIV/DIVU/REMU; REM remains deferred because the captured signed remainder expression throws on long.MinValue/-1 and no trap mapping is proven." : includeHighMultiply ? "Eighty-two selected opcodes represented, including source-bounded MULH/MULHU/MULHSU high-product correction; supported=0 for all others; no independent proof." : includeCarryless ? "Seventy-nine selected opcodes represented, including source-bounded carryless multiply low/high/reverse polynomial windows; supported=0 for all other opcodes; no independent proof." : includeWordDivRem ? "Seventy-six selected opcodes represented, including source-bounded DIVW/DIVUW/REMW/REMUW restoring division; supported=0 for all other opcodes; no independent proof." : includeImmediate ? "Seventy-two selected scalar opcodes represented with immediate arithmetic, logic, word operations, shifts, LUI, AUIPC, rotations, bit counts and bit transforms; supported=0 for all others; no independent proof." : includeLogic ? "Twenty-nine selected scalar opcodes represented; supported=0 for all others; no independent proof." : includeAddress ? "Twenty-four selected scalar opcodes represented; supported=0 for all others; no independent proof." : includeNarrow ? "Seventeen selected scalar opcodes represented; supported=0 for all others; no independent proof." : includeExtensions ? "Fourteen selected scalar opcodes represented; supported=0 for all others; no independent proof." : includeShifts ? (options.ContainsKey("--candidate-run") ? "Twelve selected scalar opcodes represented; unattested external RTL and waveform imported; no independent proof." : "Twelve selected scalar opcodes represented; supported=0 for all others; no published RTL or independent proof.") : includeDirect ? (options.ContainsKey("--candidate-run") ? "Nine selected scalar opcodes represented; unattested external RTL and waveform imported; no independent proof." : "Nine selected scalar opcodes represented; supported=0 for all others; no published RTL or independent proof.") : options.ContainsKey("--candidate-run") ? "Only ADDW, SUBW and MULW are represented; unattested external RTL and waveform imported; no independent proof." :
                "Only ADDW, SUBW and MULW are represented; supported=0 for all other opcodes; no RTL or independent proof." }, Json));
        return 0;
    }

    private static async Task<int> PublishAddWordAsync(string[] args, bool isSubWord, bool capturedWorkingTree, bool isMultiplyWord)
    {
        string[] names = args.Length switch
        {
            24 when capturedWorkingTree && args.Contains("--msbuild-imports", StringComparer.Ordinal) => new[] { "--working-source", "--git-root", "--manifest", "--output", "--source-inventory", "--inventory-report", "--source-capture", "--project-graph", "--dependency-index", "--candidate-run", "--msbuild-imports" },
            22 when capturedWorkingTree && args.Contains("--msbuild-imports", StringComparer.Ordinal) => new[] { "--working-source", "--git-root", "--manifest", "--output", "--source-inventory", "--inventory-report", "--source-capture", "--project-graph", "--dependency-index", "--msbuild-imports" },
            22 when capturedWorkingTree => new[] { "--working-source", "--git-root", "--manifest", "--output", "--source-inventory", "--inventory-report", "--source-capture", "--project-graph", "--dependency-index", "--candidate-run" },
            20 when capturedWorkingTree => new[] { "--working-source", "--git-root", "--manifest", "--output", "--source-inventory", "--inventory-report", "--source-capture", "--project-graph", "--dependency-index" },
            18 when capturedWorkingTree => new[] { "--working-source", "--git-root", "--manifest", "--output", "--source-inventory", "--inventory-report", "--source-capture", "--project-graph" },
            18 when !capturedWorkingTree && args.Contains("--msbuild-imports", StringComparer.Ordinal) => new[] { "--golden-source", "--manifest", "--output", "--source-inventory", "--inventory-report", "--source-capture", "--project-graph", "--msbuild-imports" },
            16 => new[] { "--golden-source", "--manifest", "--output", "--source-inventory", "--inventory-report", "--source-capture", "--project-graph" },
            10 => new[] { "--golden-source", "--manifest", "--output", "--source-inventory" },
            _ => new[] { "--golden-source", "--manifest", "--output" }
        };
        Dictionary<string, string> options = ParseOptions(args, names);
        string workspace = Workspace(options["--output"]);
        if (capturedWorkingTree && args.Length is not (18 or 20 or 22 or 24))
            throw new CliRefusal("HWC1416", "Captured working-tree publication requires repository, source and complete inventory evidence.");
        CapturedWordContext? captured = null;
        if (capturedWorkingTree)
        {
            captured = CapturedWordContext.Create(options["--git-root"], options["--working-source"], options["--source-capture"]);
            options["--golden-source"] = captured.SourcePath;
        }
        if (options.ContainsKey("--source-inventory") && !options.ContainsKey("--inventory-report"))
            throw new CliRefusal("HWC1415", "Source inventory publication requires report, source capture and project graph evidence.");
        (GoldenAddWordCandidate? candidate, HardwareBindingsManifest _, byte[] _, BridgeHwirAddWordResult? bridge) = CompileAddWord(options, isSubWord, captured, isMultiplyWord);
        string operationName = isMultiplyWord ? "MultiplyWord" : isSubWord ? "SubWord" : "AddWord";
        string operationSlug = operationName.ToLowerInvariant();
        byte[] bridgeProvenance = Bytes(new {
            schema = "circuitweave.bridge-hwir-provenance/v1", status = "candidateUnqualified",
            sourceKind = captured is null ? "pinnedGolden" : "capturedWorkingTree",
            baseCommit = captured?.BaseCommit, sourceCaptureSha256 = captured?.CaptureSha256,
            sourceSnapshot = bridge.SourceSnapshot, metadataSha256 = bridge.MetadataSha256,
            originalSourceSha256 = candidate.OriginalSourceSha256, hwirSha256 = candidate.ValidatedHwir.CanonicalDigest,
            scope = captured is null ? "HardwareBridge capture and validated HWIR candidate only; no independent RTL verification." :
                "Exact captured working-tree source bytes; commit is base HEAD, not a clean-worktree claim; no independent RTL verification."
        });
        List<StudioSupplementArtifact> supplements = new List<StudioSupplementArtifact> {
            new("bridge-provenance", StudioArtifactKind.BridgeProvenance,
                "bridge-hwir-provenance.json", bridgeProvenance, Sha(bridgeProvenance))
        };
        HardwareMlirModule mlir = new ScalarCirctMlirLowerer().LowerToMlir(candidate.ValidatedHwir,
            new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>()));
        byte[] mlirBytes = Encoding.UTF8.GetBytes(mlir.Text);
        if (!string.Equals(Sha(mlirBytes), mlir.ContentDigest, StringComparison.OrdinalIgnoreCase) ||
            !mlir.Text.Split('\n').Any(line => line.TrimEnd('\r') == "// scalar-admission-sha256: " + candidate.ValidatedHwir.CanonicalDigest))
            throw new CliRefusal("HWC1417", "MLIR bytes or declared HWIR identity differ from the validated candidate.");
        supplements.Add(new StudioSupplementArtifact("scalar-mlir", StudioArtifactKind.Mlir,
            "scalar.mlir", mlirBytes, Sha(mlirBytes)));
        if (options.TryGetValue("--candidate-run", out string? runDirectory))
        {
            if (captured is null || !Path.IsPathFullyQualified(runDirectory))
                throw new CliRefusal("HWC1418", "Only an explicit captured working-tree Windows candidate run may be imported.");
            string run = Path.GetFullPath(runDirectory);
            if (!Directory.Exists(run) || (File.GetAttributes(run) & FileAttributes.ReparsePoint) != 0)
                throw new CliRefusal("HWC1418", "Candidate run directory is missing or linked.");
            byte[] runReport = ReadLimited(Path.Combine(run, "receipt.json"), 64 * 1024);
            using JsonDocument runJson = JsonDocument.Parse(runReport);
            RejectDuplicateProperties(runJson.RootElement);
            JsonElement root = runJson.RootElement;
            byte[] rtl = ReadLimited(Path.Combine(run, isMultiplyWord ? "scalar_mulw.sv" : isSubWord ? "scalar_subw.sv" : "scalar_addw.sv"), 1024 * 1024);
            byte[] wave = ReadLimited(Path.Combine(run, "golden-comparison.vcd"), 16 * 1024 * 1024);
            if (root.GetProperty("schema").GetString() != "circuitweave.windows-golden-rtl-smoke/v1" ||
                root.GetProperty("status").GetString() != "finite-vector-candidate-only" ||
                (root.TryGetProperty("operation", out JsonElement operation) ? operation.GetString() != operationName : isSubWord || isMultiplyWord) ||
                root.GetProperty("mlirSha256").GetString() != Sha(mlirBytes) ||
                root.GetProperty("rtlSha256").GetString() != Sha(rtl) ||
                root.GetProperty("waveformSha256").GetString() != Sha(wave))
                throw new CliRefusal("HWC1418", "Candidate run hashes or MLIR identity do not match.");
            byte[] note = Bytes(new { schema = "circuitweave.imported-windows-candidate/v1", status = "unattested-candidate",
                scope = "User-supplied Windows run receipt and payload hashes matched. Producer did not run or independently attest tools, RTL, vectors, waveform or equivalence.",
                receipt = root.Clone() });
            supplements.Add(new StudioSupplementArtifact("windows-candidate-rtl", StudioArtifactKind.SystemVerilog, "candidate.sv", rtl, Sha(rtl)));
            supplements.Add(new StudioSupplementArtifact("windows-candidate-waveform", StudioArtifactKind.VcdWaveform, "candidate.vcd", wave, Sha(wave)));
            supplements.Add(new StudioSupplementArtifact("windows-candidate-receipt", StudioArtifactKind.CandidateRunProvenance, "candidate-receipt.json", note, Sha(note)));
        }
        if (options.TryGetValue("--source-inventory", out string? inventoryPath))
        {
            byte[] bytes = ReadLimited(inventoryPath, 32 * 1024 * 1024);
            using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 32 });
            RejectDuplicateProperties(document.RootElement);
            ValidateSourceInventory(document.RootElement);
            if (document.RootElement.TryGetProperty("captureVerification", out _))
                throw new CliRefusal("HWC1414", "Input inventory may not self-assert publication-time verification.");
            if (options.ContainsKey("--inventory-report"))
                bytes = InventoryEvidenceValidator.ValidateAndAnnotate(bytes, options["--inventory-report"],
                    options["--source-capture"], options["--project-graph"], options.GetValueOrDefault("--msbuild-imports"));
            if (captured is not null)
            {
                using JsonDocument verifiedInventory = JsonDocument.Parse(bytes);
                if (verifiedInventory.RootElement.GetProperty("captureVerification").GetProperty("sourceCaptureSha256").GetString() != captured.CaptureSha256)
                    throw new CliRefusal("HWC1416", "Source capture changed during publication.");
            }
            supplements.Add(new StudioSupplementArtifact("source-inventory", StudioArtifactKind.SourceInventory,
                "source-inventory.json", bytes, Sha(bytes)));
            byte[] capturedSources = InventoryEvidenceValidator.CreateCapturedSources(bytes, options["--inventory-report"]);
            supplements.Add(new StudioSupplementArtifact("captured-sources", StudioArtifactKind.CapturedSources,
                "captured-sources.json", capturedSources, Sha(capturedSources)));
            if (options.TryGetValue("--dependency-index", out string? dependencyPath))
            {
                byte[] dependencyBytes = ReadLimited(dependencyPath, 32 * 1024 * 1024);
                InventoryEvidenceValidator.ValidateDependencies(dependencyBytes, options["--inventory-report"]);
                supplements.Add(new StudioSupplementArtifact("source-dependencies", StudioArtifactKind.SourceDependencies,
                    "source-dependencies.json", dependencyBytes, Sha(dependencyBytes)));
            }
        }
        if (captured is not null) captured.Recheck(options["--git-root"]);
        CompilationStageRecord[] stages = new[]
        {
            new CompilationStageRecord(CompilationStage.BindingAuthorization,
                CompilationStageStatus.NotRun, "Proposed binding only; no authorization."),
            new CompilationStageRecord(CompilationStage.SymbolResolution,
                CompilationStageStatus.Completed, captured is null ? "Pinned source and bounded Roslyn projection resolved." : "Captured working-tree source and bounded Roslyn projection resolved; commit is base HEAD."),
            new CompilationStageRecord(CompilationStage.SourceAdmission,
                CompilationStageStatus.Completed, "HardwareBridge source snapshot " + bridge.SourceSnapshot.SnapshotDigest +
                    "; CoreLib SHA-256 " + bridge.MetadataSha256 + (captured is null ? "; exact Golden projection admitted as candidate." : "; captured working bytes; commit is base HEAD, not a clean-worktree claim.")),
            new CompilationStageRecord(CompilationStage.HardwareIrValidation,
                CompilationStageStatus.Completed, "Scalar HWIR validated and replayed; no equivalence claim."),
            new CompilationStageRecord(CompilationStage.RtlEmission,
                CompilationStageStatus.NotRun, options.ContainsKey("--candidate-run") ? "Unattested external candidate RTL imported; producer emission not run." : "No RTL emitted."),
            new CompilationStageRecord(CompilationStage.IndependentVerification,
                CompilationStageStatus.NotRun, "No independent verification."),
            new CompilationStageRecord(CompilationStage.EvidencePromotion,
                CompilationStageStatus.NotRun, "No evidence promotion.")
        };
        StudioCompilerPublicationRequest request = new StudioCompilerPublicationRequest(
            "hybridcpu-" + (capturedWorkingTree ? "working-" : "") + operationSlug, "HybridCPU " + (capturedWorkingTree ? "captured working " : "Golden ") + operationName, candidate.ValidatedHwir.CanonicalDigest,
            candidate.ValidatedHwir, new HwTargetDescription("portable", "generic", "circt"), stages,
            Supplements: supplements, SourceDigest: candidate.OriginalSourceSha256);
        StudioPublicationReceipt receipt = await new StudioSnapshotPublisher().PublishAsync(request, workspace)
            .ConfigureAwait(false);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schemaVersion = ReportSchema,
            command = "studio publish-" + (capturedWorkingTree ? "working-" : "") + operationSlug,
            status = "candidateOnly",
            exitCode = 0,
            diagnostic = new { code = "HWC1413", message = (capturedWorkingTree ? "Captured working-tree " : "Pinned ") + operationName + (options.ContainsKey("--candidate-run") ? " HWIR published with unattested external RTL and waveform; producer verification not run." : " HWIR published; RTL and verification not run.") },
            manifestPath = receipt.StableManifestPath,
            snapshotDigest = receipt.SnapshotDigest,
            hwirSha256 = candidate.ValidatedHwir.CanonicalDigest,
            sourceSha256 = candidate.OriginalSourceSha256,
            bridgeSnapshotSha256 = bridge.SourceSnapshot.SnapshotDigest,
            bridgeMetadataSha256 = bridge.MetadataSha256,
            stages = SuccessStages(capturedWorkingTree)
        }, Json));
        return 0;
    }

    private static void ValidateSourceInventory(JsonElement root)
    {
        void Invalid() => throw new CliRefusal("HWC1414", "Malformed, oversized or qualified source inventory.");
        string Read(JsonElement value, string name, int max)
        {
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty(name, out JsonElement item) || item.ValueKind != JsonValueKind.String)
                throw new CliRefusal("HWC1414", "Missing source inventory string: " + name);
            string? text = item.GetString();
            if (string.IsNullOrWhiteSpace(text) || text.Length > max || text.Any(char.IsControl)) Invalid();
            return text!;
        }
        if (Read(root, "schema", 128) != "circuitweave.source-coverage-index/v1" ||
            Read(root, "disposition", 64) != "incomplete-unqualified" ||
            !Digest(Read(root, "semanticReportSha256", 64))) Invalid();
        _ = Read(root, "project", 4096);
        _ = Read(root, "configuration", 128);
        if (!root.TryGetProperty("symbols", out JsonElement symbols) || symbols.ValueKind != JsonValueKind.Array || symbols.GetArrayLength() > 100_000) Invalid();
        HashSet<(string, string)> identities = new HashSet<(string, string)>();
        foreach (JsonElement symbol in symbols.EnumerateArray())
        {
            string id = Read(symbol, "symbol", 4096);
            string assembly = Read(symbol, "assembly", 1024);
            _ = Read(symbol, "kind", 64);
            if (!identities.Add((assembly, id))) Invalid();
            if (!symbol.TryGetProperty("members", out JsonElement members) || members.ValueKind != JsonValueKind.Array || members.GetArrayLength() > 100_000 ||
                !symbol.TryGetProperty("declarations", out JsonElement declarations) || declarations.ValueKind != JsonValueKind.Array || declarations.GetArrayLength() > 5_000) Invalid();
            foreach (JsonElement part in declarations.EnumerateArray())
            {
                if (!part.TryGetProperty("location", out JsonElement loc) || loc.ValueKind != JsonValueKind.Object) Invalid();
                _ = Read(loc, "file", 4096);
                if (!loc.TryGetProperty("startLine", out JsonElement line) || !line.TryGetInt32(out int l) || l < 1 ||
                    !loc.TryGetProperty("startColumn", out JsonElement column) || !column.TryGetInt32(out int c) || c < 1 ||
                    !part.TryGetProperty("memberIds", out JsonElement memberIds) || memberIds.ValueKind != JsonValueKind.Array || memberIds.GetArrayLength() > 100_000) Invalid();
            }
        }
    }

    private static int InspectOrValidate(string mode, string path)
    {
        byte[] bytes = ReadLimited(path, MaxArtifactBytes);
        CandidateArtifact? artifact;
        try
        {
            using JsonDocument jsonDoc = JsonDocument.Parse(bytes, new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 32
            });
            RejectDuplicateProperties(jsonDoc.RootElement);
            artifact = JsonSerializer.Deserialize<CandidateArtifact>(bytes, Json);
        }
        catch (JsonException ex)
        {
            throw new CliRefusal("HWC1406", "Malformed/unknown/duplicate candidate JSON: " + ex.Message);
        }
        if (artifact is null || artifact.SchemaVersion != CandidateSchema ||
            artifact.Status != "candidateOnly" || artifact.Hwir is null ||
            !Digest(artifact.SourceSha256) || !Digest(artifact.ManifestInputSha256) ||
            !Digest(artifact.ManifestCanonicalSha256) ||
            !Digest(artifact.ProjectionSourceSha256) ||
            !Digest(artifact.OwnedClosureSha256) || !Digest(artifact.SelectedSymbolSha256) ||
            !Digest(artifact.HwirSha256) ||
            artifact.SourceSha256 != GoldenSourceSha256 ||
            artifact.SourceGitBlobSha1 != GoldenAddWordCandidateCompiler.GoldenBlobSha1)
            throw new CliRefusal("HWC1406", "Unsupported candidate schema, status or digest fields.");

        CandidateHwir h = artifact.Hwir;
        if (h.SchemaVersion != "hwir/v0.1" || h.ModuleId != "scalar_addw" ||
            h.ModuleName != "scalar_addw" || h.TopModule != h.ModuleId ||
            h.Origin is null || h.Origin.Repository != GoldenAddWordCandidateCompiler.GoldenRepository ||
            h.Origin.Commit != GoldenAddWordCandidateCompiler.GoldenCommit ||
            h.Origin.Path != GoldenAddWordCandidateCompiler.GoldenPath ||
            h.Origin.Assembly != GoldenAddWordCandidateCompiler.ProjectionAssembly ||
            h.Origin.Type != GoldenAddWordCandidateCompiler.GoldenType ||
            h.Origin.Member != "AddWord" ||
            h.Origin.IdentityDigest != artifact.SelectedSymbolSha256 ||
            h.Origin.Role != HwSourceRole.Primary ||
            h.Toolchain is null || h.Contract is null || h.Ports is null ||
            h.Nodes is null || h.Nodes.Length is < 1 or > 64 ||
            h.Ports.Length is < 1 or > 16)
            throw new CliRefusal("HWC1406", "Source origin or bounded scalar candidate shape is unsupported.");

        List<HwNode> nodes = new List<HwNode>();
        foreach (CandidateNode? n in h.Nodes)
        {
            if (n is null || string.IsNullOrWhiteSpace(n.Id))
                throw new CliRefusal("HWC1406", "Null/unnamed candidate node.");
            switch (n.Kind)
            {
                case "op" when n.Opcode is not null && n.Operands is { Length: >= 1 and <= 4 } &&
                               n.ResultType is not null && n.Overflow is not null && n.Faults is not null &&
                               n.OutputPort is null && n.Value is null &&
                               n.Type is null && n.BitPattern is null && n.Origin == h.Origin:
                    nodes.Add(new HwOperationNode(n.Id, n.Opcode, n.Operands,
                        n.ResultType, n.Overflow.Value, n.Faults.Value, n.Origin));
                    break;
                case "drive" when n.OutputPort is not null && n.Value is not null &&
                                  n.Opcode is null && n.Operands is null && n.ResultType is null &&
                                  n.Overflow is null && n.Faults is null && n.Type is null &&
                                  n.BitPattern is null && n.Origin == h.Origin:
                    nodes.Add(new HwOutputDriveNode(n.Id, n.OutputPort, n.Value, n.Origin));
                    break;
                case "const" when n.Type is not null && n.BitPattern is not null &&
                                  n.Opcode is null && n.Operands is null && n.ResultType is null &&
                                  n.Overflow is null && n.Faults is null && n.OutputPort is null &&
                                  n.Value is null && n.Origin == h.Origin:
                    nodes.Add(new HwConstantNode(n.Id, n.Type, n.BitPattern, n.Origin));
                    break;
                default:
                    throw new CliRefusal("HWC1406", "Unknown/incomplete candidate node kind.");
            }
        }

        HwValidationResult validated;
        try
        {
            HwDesign design = new HwDesign(h.SchemaVersion, h.TopModule,
                [new HwModule(h.ModuleId, h.ModuleName, h.Ports, nodes, [],
                    h.Contract, h.Origin)], h.Toolchain, []);
            validated = new ScalarCombinationalHardwareIrValidator().Validate(design);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or NullReferenceException)
        {
            throw new CliRefusal("HWC1408", "Unqualified HWIR shape: " + ex.Message);
        }
        if (!validated.Accepted || validated.Validated is null)
        {
            HwDiagnostic? first = validated.Diagnostics.FirstOrDefault();
            throw new CliRefusal(first?.Code ?? "HWC1408",
                "Scalar semantic admission refused: " + string.Join("; ",
                    validated.Diagnostics.Select(d => d.Code + " " + d.Message)));
        }
        if (validated.Validated.CanonicalDigest != artifact.HwirSha256)
            throw new CliRefusal("HWC1407", "Recomputed canonical scalar HWIR SHA-256 differs from artifact.");
        // A valid scalar graph is not necessarily this pinned Golden AddWord.
        // Reject a self-consistent, recomputed hash for a different graph.
        VerifyPinnedAddWordShape(validated.Validated.Design.Modules.Single());

        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schemaVersion = ReportSchema,
            command = "hwir " + mode,
            status = "candidateOnly",
            exitCode = 0,
            diagnostic = new { code = "HWC1410", message = "Bounded scalar candidate semantics validated; source not recompiled." },
            hwirSchemaVersion = h.SchemaVersion,
            hwirSha256 = validated.Validated.CanonicalDigest,
            artifactSha256 = Sha(bytes),
            module = h.ModuleId,
            ports = h.Ports.Length,
            nodes = h.Nodes.Length,
            sourceOrigin = h.Origin,
            stages = new[]
            {
                new { stage = "scalarHwirValidation", status = "Passed" },
                new { stage = "sourceRecompilation", status = "NotRun" },
                new { stage = "rtlEmission", status = "NotRun" },
                new { stage = "formalVerification", status = "NotRun" },
                new { stage = "independentVerification", status = "NotRun" },
                new { stage = "acceptedBinding", status = "NotRun" }
            }
        }, Json));
        return 0;
    }


    /// <summary>
    /// Enforces the exact semantic signature of CLI addword/v1 AFTER general
    /// scalar validation, including operation wiring, not just legal opcodes.
    /// This is a format/profile check, NOT independent source equivalence.
    /// </summary>
    private static void VerifyPinnedAddWordShape(HwModule module, bool isSubWord = false, bool isMultiplyWord = false)
    {
        HwBitVectorType u64 = new HwBitVectorType(64, HwSignedness.Unsigned);
        HwBitVectorType u32 = new HwBitVectorType(32, HwSignedness.Unsigned);
        HwBitVectorType s32 = new HwBitVectorType(32, HwSignedness.Signed);
        HwBitVectorType s64 = new HwBitVectorType(64, HwSignedness.Signed);
        HwPortContract[] ports =
        [
            new("op1", HwPortDirection.Input, u64),
            new("op2", HwPortDirection.Input, u64),
            new("result", HwPortDirection.Output, u64)
        ];
        if (module.Contract?.SemanticId != (isMultiplyWord ? "scalar.mulw.signextend32.wrap.v1" : isSubWord ? "scalar.subw.signextend32.wrap.v1" : AddWordSemanticId) ||
            module.Ports.Count != ports.Length ||
            !module.Ports.OrderBy(p => p.Name, StringComparer.Ordinal)
                .SequenceEqual(ports.OrderBy(p => p.Name, StringComparer.Ordinal)) ||
            module.Nodes.Count != (isMultiplyWord ? 10 : 7))
            throw new CliRefusal("HWC1412",
                "Artifact does not match the exact Golden AddWord module/port/semantic profile.");

        HwOperationNode[] operations = module.Nodes.OfType<HwOperationNode>()
            .OrderBy(n => n.Id, StringComparer.Ordinal).ToArray();
        string[][] expectedInputs = isMultiplyWord
            ? [["op1"], ["n0000"], ["op2"], ["n0002"], ["n0001", "n0003"], ["n0004"], ["n0005"], ["n0006"], ["n0007"]]
            : [["op1"], ["op2"], ["n0000", "n0001"], ["n0002"], ["n0003"], ["n0004"]];
        string[] expectedOpcodes = isMultiplyWord ? ["trunc", "zext", "trunc", "zext", "mul", "trunc", "bitcast", "sext", "bitcast"] : ["trunc", "trunc", isSubWord ? "sub" : "add", "bitcast", "sext", "bitcast"];
        HwBitVectorType[] expectedTypes = isMultiplyWord ? [u32, u64, u32, u64, u64, u32, s32, s64, u64] : [u32, u32, u32, s32, s64, u64];
        if (operations.Length != expectedOpcodes.Length)
            throw new CliRefusal("HWC1412", "Pinned AddWord needs exactly six lowered scalar operations.");
        for (int i = 0; i < operations.Length; ++i)
        {
            HwOperationNode op = operations[i];
            if (op.Id != $"n{i:D4}" ||
                op.Opcode != expectedOpcodes[i] ||
                op.ResultType != expectedTypes[i] ||
                op.Overflow != HwOverflowMode.Wrap ||
                op.Faults != HwFaultSemantics.None ||
                !op.Operands.SequenceEqual(expectedInputs[i], StringComparer.Ordinal) ||
                op.Origin != module.Origin)
                throw new CliRefusal("HWC1412",
                    $"Pinned AddWord operation {i} differs from the unchanged Golden AST lowering.");
        }
        if (module.Nodes.OfType<HwOutputDriveNode>().SingleOrDefault() is not
            { Id: "out_driver", OutputPort: "result" } drive ||
            drive.Value != (isMultiplyWord ? "n0008" : "n0005") || drive.Origin != module.Origin)
            throw new CliRefusal("HWC1412", "Pinned AddWord output must drive n0005 into result.");
    }

    private static CandidateArtifact Encode(GoldenAddWordCandidate c,
        string manifestCanonicalSha, string manifestInputSha)
    {
        HwDesign d = c.ValidatedHwir.Design;
        HwModule m = d.Modules.Single();
        CandidateNode[] nodes = m.Nodes.Select(n => n switch
        {
            HwOperationNode op => new CandidateNode("op", op.Id, op.Opcode,
                op.Operands.ToArray(), op.ResultType, op.Overflow, op.Faults,
                null, null, op.Origin, null, null),
            HwOutputDriveNode dr => new CandidateNode("drive", dr.Id, null,
                null, null, null, null, dr.OutputPort, dr.Value, dr.Origin, null, null),
            HwConstantNode cn => new CandidateNode("const", cn.Id, null,
                null, null, null, null, null, null, cn.Origin, cn.Type, cn.BitPattern),
            _ => throw new CliRefusal("HWC1408", "Unsupported candidate node in bounded interchange.")
        }).ToArray();
        if (m.Origin is null || m.Contract is null)
            throw new CliRefusal("HWC1408", "Candidate origin/contract absent.");
        return new CandidateArtifact(CandidateSchema, "candidateOnly",
            manifestInputSha, manifestCanonicalSha,
            c.OriginalSourceSha256, c.OriginalGitBlobSha1,
            c.ProjectionSourceSha256, c.OwnedClosureSha256,
            c.SelectedSymbolSha256, c.ValidatedHwir.CanonicalDigest,
            new CandidateHwir(d.SchemaVersion, d.TopModule, m.Id, m.Name,
                m.Origin, d.Toolchain, m.Contract, m.Ports.ToArray(), nodes));
    }

    private static Dictionary<string, string> ParseOptions(string[] args, string[] names)
    {
        if (args.Length != 2 + names.Length * 2)
            throw new CliRefusal("HWC1402",
                "Usage: candidate addword --golden-source <file> --manifest <file> --output <existing-absolute-workspace>");
        Dictionary<string, string> options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            if (!names.Contains(args[i], StringComparer.Ordinal) ||
                !options.TryAdd(args[i], args[i + 1]) ||
                string.IsNullOrWhiteSpace(args[i + 1]))
                throw new CliRefusal("HWC1402", "Missing, repeated, unknown or blank option.");
        }
        return options;
    }

    private static string Workspace(string path)
    {
        if (!Path.IsPathFullyQualified(path) || !Directory.Exists(path))
            throw new CliRefusal("HWC1403", "Output workspace must be an existing absolute directory.");
        string full = Path.GetFullPath(path);
        for (DirectoryInfo? info = new(full); info is not null; info = info.Parent)
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new CliRefusal("HWC1403", "Linked workspace or ancestor is unsupported.");
        return full;
    }

    private static byte[] ReadLimited(string path, int max)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
            throw new CliRefusal("HWC1403", "Inputs must be absolute file paths.");
        FileInfo info = new FileInfo(path);
        if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new CliRefusal("HWC1403", "Input missing or linked.");
        if (info.Length > max)
            throw new CliRefusal("HWC1404", "Input exceeds bounded byte limit.");
        using FileStream stream = new FileStream(info.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
        using MemoryStream memory = new MemoryStream();
        byte[] buffer = new byte[8192];
        int n;
        while ((n = stream.Read(buffer)) != 0)
        {
            if (memory.Length + n > max)
                throw new CliRefusal("HWC1404", "Input grew past its byte limit.");
            memory.Write(buffer, 0, n);
        }
        return memory.ToArray();
    }

    private static async Task PublishAsync(string root, string name, byte[] bytes)
    {
        string final = Path.Combine(root, name);
        if (File.Exists(final))
        {
            FileInfo info = new FileInfo(final);
            if ((info.Attributes & FileAttributes.ReparsePoint) != 0 ||
                info.Length != bytes.Length ||
                !File.ReadAllBytes(final).AsSpan().SequenceEqual(bytes))
                throw new CliRefusal("HWC1403", "Existing immutable candidate/report differs or is linked.");
            return;
        }
        string temp = Path.Combine(root, ".cw-p14-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            await using (FileStream f = new FileStream(temp, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 8192, FileOptions.Asynchronous))
            {
                await f.WriteAsync(bytes).ConfigureAwait(false);
                await f.FlushAsync().ConfigureAwait(false);
            }
            File.Move(temp, final, overwrite: false);
        }
        finally
        {
            if (File.Exists(temp)) File.Delete(temp);
        }
    }

    private static void RejectDuplicateProperties(JsonElement value)
    {
        if (value.ValueKind == JsonValueKind.Array)
        {
            foreach (JsonElement item in value.EnumerateArray()) RejectDuplicateProperties(item);
        }
        else if (value.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty field in value.EnumerateObject())
            {
                if (!seen.Add(field.Name))
                    throw new CliRefusal("HWC1406", "Duplicate JSON field: " + field.Name);
                RejectDuplicateProperties(field.Value);
            }
        }
    }

    private static object[] SuccessStages(bool capturedWorkingTree = false) =>
    [
        new { stage = capturedWorkingTree ? "capturedSourceIdentity" : "goldenBlobIdentity", status = "Passed" },
        new { stage = "manifestAdmission", status = "Passed" },
        new { stage = "roslynProjection", status = "Passed" },
        new { stage = "ownedClosure", status = "Passed" },
        new { stage = "scalarHwirValidation", status = "Passed" },
        new { stage = "rtlEmission", status = "NotRun" },
        new { stage = "formalVerification", status = "NotRun" },
        new { stage = "independentVerification", status = "NotRun" },
        new { stage = "acceptedBinding", status = "NotRun" }
    ];

    private static int Refused(string command, string code, string message)
    {
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schemaVersion = ReportSchema,
            command,
            status = "refused",
            exitCode = 2,
            diagnostic = new { code, message },
            stages = new[]
            {
                new { stage = "candidateExecution", status = "Refused" },
                new { stage = "rtlEmission", status = "NotRun" },
                new { stage = "formalVerification", status = "NotRun" },
                new { stage = "independentVerification", status = "NotRun" },
                new { stage = "acceptedBinding", status = "NotRun" }
            }
        }, Json));
        return 2;
    }

    private static void ValidateSignedRemVectors(byte[] bytes)
    {
        string text = StrictUtf8.GetString(bytes);
        int rows = 0, fatalRows = 0;
        foreach (string line in text.Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            string[] fields = line.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length != 8 || fields[0].Length != 8 || fields.Skip(1).Take(5).Any(f => f.Length != 16) || fields.Skip(6).Any(f => f.Length != 2) ||
                !uint.TryParse(fields[0], System.Globalization.NumberStyles.HexNumber, null, out uint opcode) ||
                !ulong.TryParse(fields[1], System.Globalization.NumberStyles.HexNumber, null, out ulong a) ||
                !ulong.TryParse(fields[2], System.Globalization.NumberStyles.HexNumber, null, out ulong b) ||
                !ulong.TryParse(fields[5], System.Globalization.NumberStyles.HexNumber, null, out ulong result) ||
                !byte.TryParse(fields[6], System.Globalization.NumberStyles.HexNumber, null, out byte valid) ||
                !byte.TryParse(fields[7], System.Globalization.NumberStyles.HexNumber, null, out byte code))
                throw new InvalidDataException("Signed REM candidate vectors must use the eight-field fixed-width hexadecimal schema.");
            bool expectedFatal = (ushort)opcode == 224 && a == 0x8000000000000000UL && b == ulong.MaxValue;
            if ((valid != 0) != expectedFatal || code != (expectedFatal ? 7 : 0) || (expectedFatal && result != 0))
                throw new InvalidDataException("Signed REM vector sideband differs from the single source-proven overflow operand pair.");
            if (expectedFatal) fatalRows++;
            rows++;
        }
        if (rows != 377024 || fatalRows != 2)
            throw new InvalidDataException("Signed REM candidate vectors do not cover the fixed oracle count and opcode-alias exception rows.");
    }

    private static byte[] Bytes<T>(T value) => StrictUtf8.GetBytes(JsonSerializer.Serialize(value, Json) + "\n");
    private static string Sha(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static bool Digest(string? text) =>
        text is { Length: 64 } && text.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private sealed class CliRefusal(string code, string message) : Exception(message)
    {
        public string Code { get; } = code;
    }

    private sealed record CandidateArtifact(
        string SchemaVersion, string Status, string ManifestInputSha256,
        string ManifestCanonicalSha256, string SourceSha256, string SourceGitBlobSha1,
        string ProjectionSourceSha256, string OwnedClosureSha256,
        string SelectedSymbolSha256, string HwirSha256, CandidateHwir Hwir);

    private sealed record CandidateHwir(
        string SchemaVersion, string TopModule, string ModuleId, string ModuleName,
        HwSourceOrigin Origin, HwToolchainIdentity Toolchain, HwHardwareContract Contract,
        HwPortContract[] Ports, CandidateNode[] Nodes);

    private sealed record CandidateNode(
        string Kind, string Id, string? Opcode, string[]? Operands,
        HwBitVectorType? ResultType, HwOverflowMode? Overflow, HwFaultSemantics? Faults,
        string? OutputPort, string? Value, HwSourceOrigin? Origin,
        HwBitVectorType? Type, string? BitPattern);
}

