using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

/// <summary>
/// The only opt-in production composition used by the CLI. All services are
/// existing Core implementations, never test fakes. Uninstalled independent
/// authorities are intentionally absent and therefore refuse through P02/P06.
/// CW-INT-04 and CW-INT-08 must qualify their respective providers before this
/// host can emit an admitted candidate, let alone accepted RTL.
/// </summary>
public sealed class ProductionCompilerComposition : IDisposable
{
    private readonly BoundedManagedWorkScheduler _scheduler;

    private ProductionCompilerComposition(PinnedGoldenRoslynInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        _scheduler = new BoundedManagedWorkScheduler(1);
        SessionFactory = new HardwareBuildSessionFactory();
        Coordinator = new HardwareCompilationCoordinator(
            new HardwareBindingResolver(),                  // P02: no independent source verifier installed
            new RoslynHardwareFrontend(inputs),            // P05: byte-pinned, bounded original AddWord
            new ScalarCombinationalHardwareIrValidator(),  // P03: real semantic validator
            new CirctCliBackend(),                          // P00: refuses acceptance-facing emission
            new HardwareVerificationLadder(),              // P06: missing native/attestation => Blocked
            new HardwareBindingEvidenceGate(),             // P02: missing evidence verifier => Refused
            _scheduler);
    }

    // A separate opt-in composition of the SAME coordinator and P02 resolver. The
    // narrow production backend still refuses unapproved/native emission; neither
    // the supplied verifier nor a candidate backend can bypass P06 evidence gates.
    private ProductionCompilerComposition(PinnedRoslynCandidateInputs inputs,
        RoslynIndependentBindingSourceVerifier verifier, IHardwareBackend? candidateBackend)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        ArgumentNullException.ThrowIfNull(verifier);
        _scheduler = new BoundedManagedWorkScheduler(1);
        SessionFactory = new HardwareBuildSessionFactory();
        Coordinator = new HardwareCompilationCoordinator(
            new HardwareBindingResolver(verifier),
            new BoundedRoslynHardwareFrontend(inputs),
            new FailClosedHardwareIrValidator(),
            candidateBackend ?? new CirctCliBackend(),
            // Reuse the exact P02 verifier for the pinned AddWord oracle provenance gate.
            // Missing session material/oracle/tool authorities still leave P06 Blocked.
            new HardwareVerificationLadder(oracleProvenanceGate:
                new PinnedAddWordOracleProvenanceGate(verifier)),
            new HardwareBindingEvidenceGate(),
            _scheduler);
    }

    public IHardwareCompilationCoordinator Coordinator { get; }
    public IHardwareBuildSessionFactory SessionFactory { get; }

    public static ProductionCompilerComposition Create(PinnedGoldenRoslynInputs inputs) => new(inputs);

    /// <summary>Candidate-only source qualification, never an Accepted RTL shortcut.
    /// Optional candidateBackend is for bounded integration/contract fixtures only;
    /// it does not install a native ToolBridge or P02/P06 evidence authority.</summary>
    public static ProductionCompilerComposition CreateQualified(
        PinnedRoslynCandidateInputs inputs, RoslynIndependentBindingSourceVerifier verifier,
        IHardwareBackend? candidateBackend = null) => new(inputs, verifier, candidateBackend);

    public void Dispose() => _scheduler.Dispose();
}

public static class ProductionPipelineCommand
{
    // Commands are intentionally opt-in; the historical CandidateCliWorkflow is unchanged.
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length < 2 || args[0] != "pipeline" || args[1] is not ("candidate" or "accepted" or "inspect" or "qualified-candidate" or "inspect-cpu-window" or "compare-cpu-window" or "inspect-cpu-rtl" or "inspect-cpu-step-rtl" or "inspect-cpu-step-mlir" or "export-cpu-step-circt" or "inspect-cpu-step-circt" or "reopen-cpu-step-parity" or "inspect-cpu-physical" or "inspect-cpu-runtime" or "prepare-cpu-expectations" or "prepare-cpu-rtl" or "retain-cpu-window" or "preview-cpu-window" or "preview-cpu-cma" or "preview-cpu-mixed" or "preview-cpu-step"))
            return 2;

        try
        {
            if (args[1] == "inspect")
                return InspectPinnedReceipt(args);
            if (args[1] is "inspect-cpu-window" or "compare-cpu-window")
                return CpuWindowInspectCommand.Run(args);
            if (args[1] == "inspect-cpu-runtime")
                return await CpuWindowInspectCommand.RunRuntimeAsync(args).ConfigureAwait(false);
            if (args[1] == "prepare-cpu-expectations")
                return CpuWindowInspectCommand.PrepareExpectations(args);
            if (args[1] == "prepare-cpu-rtl")
                return CpuWindowInspectCommand.PrepareRtl(args);
            if (args[1] == "inspect-cpu-physical")
                return CpuWindowInspectCommand.RunPhysical(args);
            if (args[1] == "inspect-cpu-rtl")
                return await CpuWindowInspectCommand.RunRtlAsync(args).ConfigureAwait(false);
            if (args[1] == "inspect-cpu-step-rtl")
                return CpuLiveStepInspectCommand.Run(args);
            if (args[1] is "inspect-cpu-step-mlir" or "export-cpu-step-circt" or "inspect-cpu-step-circt" or "reopen-cpu-step-parity")
                return await CpuStepCirctCommand.RunAsync(args).ConfigureAwait(false);
            if (args[1] == "retain-cpu-window")
                return await CpuWindowRetainCommand.RunAsync(args).ConfigureAwait(false);
            if (args[1] == "preview-cpu-mixed")
                return CpuWindowInspectCommand.PreviewMixed(args);
            if (args[1] == "preview-cpu-cma")
                return CpuWindowInspectCommand.PreviewCma(args);
            if (args[1] is "preview-cpu-window" or "preview-cpu-step")
                return await CpuWindowRetainCommand.RunAsync(args, preview: true).ConfigureAwait(false);
            if (args[1] == "qualified-candidate")
                return await QualifiedBridgeCandidatePipeline.RunAsync(args).ConfigureAwait(false);
            Dictionary<string, string> opts = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
            {
                if (i + 1 >= args.Length || !args[i].StartsWith("--", StringComparison.Ordinal) ||
                    !opts.TryAdd(args[i], args[i + 1]))
                    throw new InvalidDataException("CW-INT-05: malformed or duplicate option.");
            }
            string[] required = ["--request", "--golden-source", "--corelib", "--sessions-root"];
            if (opts.Keys.Except(required.Append("--timeout-seconds"), StringComparer.Ordinal).Any() ||
                required.Any(x => !opts.ContainsKey(x)))
                throw new InvalidDataException("CW-INT-05: expected --request, --golden-source, --corelib, --sessions-root.");
            int timeout = opts.TryGetValue("--timeout-seconds", out string? value) ?
                int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) : 120;
            if (timeout is < 1 or > 3600)
                throw new InvalidDataException("CW-INT-05: timeout out of bounds.");

            byte[] requestJson = ReadPinned(opts["--request"], 4 * 1024 * 1024);
            JsonSerializerOptions jsonOptions = new JsonSerializerOptions
            {
                UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
                PropertyNameCaseInsensitive = false
            };
            HardwareCompilationRequest request =
                JsonSerializer.Deserialize<HardwareCompilationRequest>(requestJson, jsonOptions) ??
                throw new InvalidDataException("CW-INT-05: empty request.");
            if (request.Session is not null || !string.IsNullOrEmpty(request.VerificationWorkspace) ||
                request.Source?.Toolchain is null || request.Binding is null ||
                request.Target is null || request.BackendOptions is null ||
                request.PreEmissionOptimization is not null)
                throw new InvalidDataException("CW-INT-05: request must not supply a mutable session or output path.");

            // Pin original bytes (never write them), and distinguish worktree bytes
            // from a Git HEAD label. No source-input hash is accepted by assertion.
            byte[] goldenBefore = ReadPinned(opts["--golden-source"], 8 * 1024 * 1024);
            byte[] coreBefore = ReadPinned(opts["--corelib"], 32 * 1024 * 1024);
            PinnedGoldenRoslynInputs inputSnapshot = new PinnedGoldenRoslynInputs(goldenBefore, coreBefore);
            if (request.Source.SourceInputsDigest !=
                inputSnapshot.ComputeInputsDigest(request.Source.Toolchain))
                throw new InvalidDataException("CW-INT-05: original source/compiler bytes differ from sourceInputsDigest.");

            string lockSha = request.BindingLock is null ?
                Hash("cw-int05/no-qualified-lock/v1") : HardwareBindingLockCodec.Sha256(request.BindingLock);
            string targetSha = request.BindingLock is null ?
                Hash("cw-int05/unqualified-target/v1\n" + JsonSerializer.Serialize(request.Target)) :
                request.BindingLock.TargetDigest;
            HardwareBuildSessionFactory.RequireCanonicalDirectory(opts["--sessions-root"]);
            using ProductionCompilerComposition composition = ProductionCompilerComposition.Create(inputSnapshot);
            HardwareBuildSession session = composition.SessionFactory.Create(opts["--sessions-root"],
                request.Source.Toolchain, request.Source.SourceInputsDigest, lockSha, targetSha);
            request = request with { Session = session, VerificationWorkspace = session.WorkspaceRoot };
            using CancellationTokenSource cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(timeout));
            bool accepted = false;
            IReadOnlyList<CompilationStageRecord> stages;
            IReadOnlyList<CircuitWeave.Backend.RtlSourceFile>? rtlFiles;
            if (args[1] == "accepted")
            {
                HardwareCompilationResult result =
                    await composition.Coordinator.CompileAsync(request, cancellation.Token).ConfigureAwait(false);
                accepted = result.Accepted;
                stages = result.Stages;
                rtlFiles = result.CandidateRtl?.Files;
            }
            else
            {
                HardwareCandidateResearchResult result =
                    await composition.Coordinator.ResearchCandidateAsync(request, cancellation.Token)
                        .ConfigureAwait(false);
                stages = result.Stages;
                rtlFiles = result.CandidateRtl?.Files;
            }
            // Never issue an immutable observation for a modified source or metadata reference.
            if (!goldenBefore.AsSpan().SequenceEqual(ReadPinned(opts["--golden-source"], 8 * 1024 * 1024)) ||
                !coreBefore.AsSpan().SequenceEqual(ReadPinned(opts["--corelib"], 32 * 1024 * 1024)))
                throw new InvalidDataException("CW-INT-05: Golden source or metadata changed during compilation.");
            HardwareBuildSessionFactory.Recheck(session);
            HardwareBuildReceipt receipt = HardwareBuildReceiptCodec.Publish(session, args[1], stages,
                accepted, rtlFiles);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = HardwareBuildReceiptCodec.Schema,
                profile = args[1],
                status = receipt.TerminalState,
                accepted,
                receipt = receipt.Path,
                sha256 = receipt.ReceiptSha256,
                stages = stages.Select(x => new { stage = x.Stage.ToString(), status = x.Status.ToString(),
                    reason = x.Message }).ToArray(),
                note = "Receipt is not independent verification, proof or physical signoff."
            }));
            return receipt.TerminalState == "Blocked" ? 2 : 0;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("CWO0811: Pipeline cancelled or timed out; all unobserved stages NotRun.");
            return 3;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            ArgumentException or InvalidOperationException or JsonException or FormatException or OverflowException)
        {
            Console.Error.WriteLine("CWO0803: Production pipeline refused (" + ex.GetType().Name +
                "): " + ex.Message);
            return 2;
        }
    }

    // Read-only recovery diagnostic: caller supplies hashes independently from
    // the mutable owned directory. Never starts or resumes any compiler, verifier,
    // EDA tool or trust gate. Exit 2 deliberately means reexecution is required.
    private static int InspectPinnedReceipt(string[] args)
    {
        string[] required =
        [
            "--session", "--session-sha256", "--stage-sha256", "--source-sha256",
            "--lock-sha256", "--target-sha256", "--toolchain-file"
        ];
        if (args.Length != 2 + required.Length * 2)
            throw new InvalidDataException("CW-INT-05: inspect requires seven explicitly pinned options.");
        Dictionary<string, string> options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            if (!required.Contains(args[i], StringComparer.Ordinal) ||
                !options.TryAdd(args[i], args[i + 1]) || options[args[i]].Length == 0)
                throw new InvalidDataException("CW-INT-05: unknown, duplicate or empty inspect option.");
        }
        if (required.Any(key => !options.ContainsKey(key)))
            throw new InvalidDataException("CW-INT-05: missing required inspect pin.");

        byte[] toolchainBytes = ReadPinned(options["--toolchain-file"], 16 * 1024);
        JsonSerializerOptions strict = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        };
        CircuitWeave.Contracts.HwToolchainIdentity toolchain =
            JsonSerializer.Deserialize<CircuitWeave.Contracts.HwToolchainIdentity>(toolchainBytes, strict) ??
            throw new InvalidDataException("CW-INT-05: missing current toolchain identity.");
        HardwareBuildSession session = HardwareBuildSessionFactory.OpenPinned(
            options["--session"], options["--session-sha256"]);
        HardwareBuildReplayAssessment assessment = HardwareBuildReplayInspector.Inspect(
            session, options["--stage-sha256"], options["--source-sha256"],
            options["--lock-sha256"], options["--target-sha256"], toolchain);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schemaVersion = assessment.SchemaVersion,
            status = assessment.Status.ToString(),
            recordedProfile = assessment.RecordedProfile,
            recordedTerminalState = assessment.RecordedTerminalState,
            invalidatedInputs = assessment.InvalidatedInputs,
            stagesRequiringExecution = assessment.StagesRequiringExecution.Select(s => s.ToString()),
            reusableForExecution = false,
            acceptedOrVerified = false,
            note = "Read-only observation. Re-run Coordinator and independent evidence gates."
        }));
        return 2;
    }

    private static byte[] ReadPinned(string path, int maxBytes)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !string.Equals(Path.GetFullPath(path), path,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
            !File.Exists(path))
            throw new InvalidDataException("CW-INT-05: existing absolute canonical input required.");
        for (FileSystemInfo? part = new FileInfo(path); part is not null;
             part = part is FileInfo file ? file.Directory : ((DirectoryInfo)part).Parent)
            if ((part.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("CW-INT-05: linked source/metadata ancestor refused.");
        FileInfo info = new FileInfo(path);
        if (info.Length is <= 0 || info.Length > maxBytes)
            throw new InvalidDataException("CW-INT-05: pinned input size out of bounds.");
        return File.ReadAllBytes(path);
    }

    private static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
}
