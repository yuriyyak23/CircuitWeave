using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Backend;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Orchestration.PassExecution;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification;
using CircuitWeave.Verification.IndependentLadder;
using CircuitWeave.Verification.Scheduling;

SharedUseChecks.Run();

// Synthetic, strictly checked doubles test orchestration only; they do NOT
// establish actual Golden source identity, external tool execution or RTL proof.
static void Check(bool value, string message)
{
    if (!value) throw new Exception("P08 assertion failed: " + message);
}

static void Refused(HardwareCompilationResult result, string code, CompilationStage stage)
{
    Check(!result.Accepted, "acceptance must be false for " + code);
    Check(result.CandidateRtl is null && result.ValidatedDesign is null,
        "partial artifacts must not be promoted");
    Check(result.Diagnostics.Any(d => d.Code == code), "missing " + code);
    Check(result.Stages.Count == 7, "all stages must be explicit");
    Check(result.Stages[(int)stage].Status == CompilationStageStatus.Refused,
        "wrong refusal stage for " + code);
    Check(result.Stages.Skip((int)stage + 1)
        .All(s => s.Status == CompilationStageStatus.NotRun),
        "later stages must remain NotRun");
}
static string Hash(string text) =>
    Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
static VerificationEvidence Reseal(VerificationEvidence e) =>
    e with { EvidenceId = ImmutableVerificationEvidence.ComputeId(e) };

if (args.Length > 0 && args[0] == "--discovery-cancellation")
{
    CompilerStageCollectionMetricsChecks.DiscoveryCancellation();
    Console.WriteLine("R1 discovery cancellation PASS");
    return;
}
if (args is ["--modulo-search"])
{
    CheckModuloSearch();
    return;
}
CompilerStageCollectionMetricsChecks.Run();
if (args is ["--stage-collection-metrics"])
    return;
CheckModuloSearch();

static void CheckModuloSearch()
{
    // Two synthetic operations share one lane and close a dependence across iterations.
    var problem = new ScheduleProblemInput("fixture.clk", 1_000, null,
        [new("read", 1, 100, true, "shared", 1), new("update", 1, 100, true, "shared", 1)],
        [new("read", "update", 1, 0, ScheduleDependenceKind.Value),
         new("update", "read", 1, 1, ScheduleDependenceKind.Value)],
        [new("shared", 1, 1)]);
    var bounded = ModuloScheduling.ExploreIntervals(problem, 2, 4, searchBudget: 1);
    Check(bounded.RangeCovered && bounded.Attempts == 1 && bounded.Selected is null &&
          bounded.HasUnresolvedIntervals && bounded.PhysicalRealization == "NotRun" &&
          bounded.Trials.Select(t => t.InitiationInterval).SequenceEqual([2, 3, 4]) &&
          bounded.Trials.All(t => t.Result.Outcome == ModuloScheduleOutcome.SearchExhausted && t.Result.Certificate is null),
        "budget exhaustion preserves ordered unresolved trials and emits no certificate");

    var complete = ModuloScheduling.ExploreIntervals(problem, 2, 4, searchBudget: 20);
    Check(complete.Selected is { InitiationInterval: 2 } && !complete.HasUnresolvedIntervals &&
          complete.PhysicalRealization == "NotRun", "larger budget finds an analytical schedule at the minimum II");
    var certificate = complete.Selected?.Result.Certificate ?? throw new Exception("Missing modulo certificate.");
    Check(ScheduleCertificateVerifier.Verify(problem with { InitiationInterval = 2 }, certificate).Feasible &&
          !ScheduleCertificateVerifier.Verify(problem with { InitiationInterval = 3 }, certificate).Feasible,
        "certificate is bound to the exact scheduled problem and II");
    Console.WriteLine("A2 modulo search budget and certificate PASS");
}

var fixture = new Fixture();
// The standalone frontend stages must pass the caller's cancellation token
// through the managed scheduler and into HWIR validation.
{
    using var cancellation = new CancellationTokenSource();
    var validator = new CancellationObservingValidator(cancellation);
    var stages = new HardwareFrontendStages(fixture.Frontend, validator,
        new CancellingManagedScheduler(cancellation));
    try
    {
        await stages.ValidateAsync(fixture.Design, cancellation.Token);
        throw new Exception("P08 assertion failed: HWIR validation ignored cancellation");
    }
    catch (OperationCanceledException) when (validator.ReceivedToken)
    {
    }
}
// Scheduling projection must use the managed queue and forward its token to
// the frontend. A cancellation while queued must skip frontend execution.
{
    var schedulingFrontend = new CapturingSchedulingFrontend();
    var scheduler = new DeferredManagedScheduler();
    var stages = new HardwareSchedulingStages(schedulingFrontend, scheduler);
    using var cancellation = new CancellationTokenSource();
    Task<CircuitWeave.Frontend.Roslyn.BehavioralScheduleProjectionResult> pending = stages.ProjectAsync(
        fixture.Request.Source, fixture.Request.Binding, cancellation.Token);
    Check(schedulingFrontend.Calls == 0, "schedule projection must remain queued until scheduled work runs.");
    scheduler.Execute();
    var projected = await pending;
    Check(!projected.Accepted && schedulingFrontend.Calls == 1 &&
          schedulingFrontend.ReceivedToken == cancellation.Token &&
          scheduler.ReceivedToken == cancellation.Token,
        "schedule projection must forward the caller token through the managed scheduler into the frontend.");

    using var queuedCancellation = new CancellationTokenSource();
    var cancelledFrontend = new CapturingSchedulingFrontend();
    var cancellingScheduler = new CancellationAwareDeferredManagedScheduler();
    Task<CircuitWeave.Frontend.Roslyn.BehavioralScheduleProjectionResult> cancelled = new HardwareSchedulingStages(
        cancelledFrontend, cancellingScheduler).ProjectAsync(fixture.Request.Source,
            fixture.Request.Binding, queuedCancellation.Token);
    queuedCancellation.Cancel();
    try
    {
        cancellingScheduler.Execute();
        await cancelled;
        throw new Exception("P08 assertion failed: queued schedule projection ignored cancellation.");
    }
    catch (OperationCanceledException) when (cancellingScheduler.ReceivedToken == queuedCancellation.Token)
    {
    }
    Check(cancelledFrontend.Calls == 0,
        "queued schedule projection cancellation must prevent frontend execution.");
}
{
    byte[] initialImage = [1, 2, 3, 4];
    var memoryFrontend = new CapturingMemoryFrontend();
    var scheduler = new DeferredManagedScheduler();
    var stages = new HardwareMemoryStages(memoryFrontend, scheduler);
    Task<HwValidationResult> pending = stages.ExtractBoundedRamAsync(fixture.Request.Binding.Source,
        "ram", "ram-step", "clk", "read_data", initialImage, fixture.Design.Toolchain);
    initialImage[0] = 99;
    scheduler.Execute();
    _ = await pending;
    Check(memoryFrontend.InitialImage!.SequenceEqual(new byte[] { 1, 2, 3, 4 }),
        "RAM stage must freeze caller-owned initial bytes before scheduling.");
    Check(memoryFrontend.ReceivedToken == scheduler.ReceivedToken,
        "RAM stage must forward scheduler cancellation token to the memory frontend.");

    using var cancellation = new CancellationTokenSource();
    var cancellingFrontend = new CapturingMemoryFrontend();
    var cancellingScheduler = new DeferredManagedScheduler();
    Task<HwValidationResult> cancelled = new HardwareMemoryStages(cancellingFrontend, cancellingScheduler)
        .ExtractBoundedRamAsync(fixture.Request.Binding.Source, "ram", "ram-step", "clk", "read_data",
            new byte[] { 1, 2, 3, 4 }, fixture.Design.Toolchain, cancellation.Token);
    cancellation.Cancel();
    try
    {
        cancellingScheduler.Execute();
        await cancelled;
        throw new Exception("P08 assertion failed: RAM extraction ignored cancellation.");
    }
    catch (OperationCanceledException) when (cancellingFrontend.ReceivedToken == cancellation.Token)
    {
    }
}
try
{
    // Candidate research is explicitly unqualified, even for proposed intent.
    var proposal = fixture.Request with
    {
        Binding = fixture.Request.Binding with { Status = HwBindingStatus.Proposed },
        BindingLock = null, Manifest = null, Session = null
    };
    var candidate = await fixture.Coordinator.ResearchCandidateAsync(proposal);
    Check(candidate.Status == HardwareCandidateStatus.Candidate &&
        candidate.CandidateRtl is not null &&
        candidate.Diagnostics.Any(d => d.Code == OrchestrationDiagnosticCodes.UnqualifiedCandidate),
        "proposed candidate must be retained but unqualified");
    Check(candidate.Stages[(int)CompilationStage.BindingAuthorization].Status ==
        CompilationStageStatus.NotRun, "research never authorizes a binding");
    Check(candidate.Stages[(int)CompilationStage.IndependentVerification].Status ==
        CompilationStageStatus.NotRun, "research never invokes independent ladder");
    Check(fixture.Ladder.Calls == 0 && fixture.Gate.Calls == 0,
        "candidate must not call proof authority");
    // Existing consumers may implement only CompileAsync. The interface's
    // compatibility default must refuse research, never silently compile.
    IHardwareCompilationCoordinator legacy = new LegacyCoordinator();
    var compatibility = await legacy.ResearchCandidateAsync(proposal);
    Check(compatibility.Status == HardwareCandidateStatus.Refused &&
        compatibility.CandidateRtl is null &&
        compatibility.Stages.All(s => s.Status == CompilationStageStatus.NotRun) &&
        compatibility.Diagnostics.Any(d => d.Code == OrchestrationDiagnosticCodes.UnsupportedPolicy),
        "legacy coordinator default must be fail-closed");

    Refused(await fixture.Coordinator.CompileAsync(proposal),
        OrchestrationDiagnosticCodes.BindingDenied, CompilationStage.BindingAuthorization);
    Refused(await fixture.Coordinator.CompileAsync(
        fixture.Request with { Binding = fixture.Request.Binding with { Status = HwBindingStatus.Blocked } }),
        OrchestrationDiagnosticCodes.BindingDenied, CompilationStage.BindingAuthorization);
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request with { BindingLock = null }),
        OrchestrationDiagnosticCodes.LockMissingOrStale, CompilationStage.BindingAuthorization);
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request with { Manifest = null }),
        OrchestrationDiagnosticCodes.LockMissingOrStale, CompilationStage.BindingAuthorization);
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request with
        { Target = fixture.Request.Target with { Name = "wrong-target" } }),
        OrchestrationDiagnosticCodes.SessionMismatch, CompilationStage.BindingAuthorization);
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request with
        { Session = fixture.Request.Session! with { HardwareTargetDigest = new string('f', 64) } }),
        OrchestrationDiagnosticCodes.SessionMismatch, CompilationStage.BindingAuthorization);
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request with
        { BackendOptions = fixture.Request.BackendOptions with { TargetFamily = "different-fpga" } }),
        OrchestrationDiagnosticCodes.SessionMismatch, CompilationStage.BindingAuthorization);
    // A fresh lock cannot make an incomplete/legacy-incompatible policy qualified.
    HardwareCompilationRequest WithPolicy(params string[] stages)
    {
        var binding = fixture.Request.Binding with
        {
            Policy = fixture.Request.Binding.Policy with { RequiredLadder = stages }
        };
        var manifest = fixture.Request.Manifest! with { Bindings = [binding] };
        var target = fixture.Request.Target;
        var resolution = fixture.Resolution with { Binding = binding };
        var bindingLock = HardwareBindingLockCodec.Create(manifest, [resolution], target);
        var session = fixture.Request.Session! with
        {
            BindingsLockDigest = HardwareBindingLockCodec.Sha256(bindingLock),
            HardwareTargetDigest = bindingLock.TargetDigest
        };
        return fixture.Request with
        {
            Binding = binding, Manifest = manifest, BindingLock = bindingLock, Session = session
        };
    }
    Refused(await fixture.Coordinator.CompileAsync(WithPolicy(
        "SourceIdentity", "HardwareAdmission", "CanonicalHwir",
        "GoldenVectors", "RtlSimulation", "RtlEquivalence")),
        OrchestrationDiagnosticCodes.UnsupportedPolicy, CompilationStage.BindingAuthorization);
    Refused(await fixture.Coordinator.CompileAsync(WithPolicy(
        "exact-identity", "golden-vectors", "rtl-simulation", "negative-refusal")),
        OrchestrationDiagnosticCodes.UnsupportedPolicy, CompilationStage.BindingAuthorization);

    var wrongSdk = fixture.Request.Source.Toolchain with { SdkVersion = "11.0.999" };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request with
    {
        Source = fixture.Request.Source with { Toolchain = wrongSdk },
        Session = fixture.Request.Session! with { Toolchain = wrongSdk }
    }), OrchestrationDiagnosticCodes.SessionMismatch, CompilationStage.BindingAuthorization);

    // A lock with altered source identity is stale even when its binding ID is intact.
    var changedSymbol = fixture.Resolution with
        { ResolvedSource = fixture.Resolution.ResolvedSource! with { SymbolDigest = new string('f', 64) } };
    fixture.Resolver.Result = changedSymbol;
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.ResolutionRefused, CompilationStage.SymbolResolution);
    fixture.Resolver.Result = fixture.Resolution;

    // A claimed Passed result with missing/forged evidence does not promote RTL.
    fixture.Ladder.Result = fixture.GoodLadder with { Evidence = [] };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.VerificationRefused, CompilationStage.IndependentVerification);
    Check(fixture.Gate.Calls == 0, "no evidence gate call after incomplete ladder");
    fixture.Ladder.Result = fixture.GoodLadder with
    {
        Evidence = fixture.GoodLadder.Evidence.Select(e =>
            e.Stage == VerificationStage.RtlEquivalence ?
                e with { RtlDigest = new string('f', 64) } : e).ToArray()
    };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.VerificationRefused, CompilationStage.IndependentVerification);
    fixture.Ladder.Result = fixture.GoodLadder with
    {
        Evidence = fixture.GoodLadder.Evidence.Select(e =>
            e.Stage == VerificationStage.RtlEquivalence ?
                e with { CommandLine = null } : e).ToArray()
    };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.VerificationRefused, CompilationStage.IndependentVerification);
    fixture.Ladder.Result = fixture.GoodLadder with
    {
        Evidence = fixture.GoodLadder.Evidence.Select(e =>
            e.Stage == VerificationStage.RtlEquivalence ?
                e with { Disposition = VerificationDisposition.NotRun } : e).ToArray()
    };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.VerificationRefused, CompilationStage.IndependentVerification);
    fixture.Ladder.Result = fixture.GoodLadder with
    {
        Evidence = fixture.GoodLadder.Evidence.Select(e =>
            e.Stage == VerificationStage.RtlEquivalence
                ? Reseal(e with { TargetDigest = new string('0', 64) })
                : e).ToArray()
    };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.VerificationRefused, CompilationStage.IndependentVerification);
    fixture.Ladder.Result = fixture.GoodLadder with
    {
        Evidence = fixture.GoodLadder.Evidence.Select(e =>
            e.Stage == VerificationStage.BoundedFormal
                ? Reseal(e with { ToolBinarySha256 = "" }) : e).ToArray()
    };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.VerificationRefused, CompilationStage.IndependentVerification);
    fixture.Ladder.Result = fixture.GoodLadder with
    {
        Evidence = fixture.GoodLadder.Evidence.Select(e =>
            e.Stage == VerificationStage.RtlEquivalence
                ? Reseal(e with { LockDigest = new string('0', 64) }) : e).ToArray()
    };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.VerificationRefused, CompilationStage.IndependentVerification);
    fixture.Ladder.Result = fixture.GoodLadder with
    {
        Evidence = fixture.GoodLadder.Evidence.Select(e =>
            e.Stage == VerificationStage.BoundedFormal
                ? Reseal(e with { AuthorityEvidenceSha256 = null }) : e).ToArray()
    };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.VerificationRefused, CompilationStage.IndependentVerification);
    fixture.Ladder.Result = fixture.GoodLadder with
    {
        Evidence = fixture.GoodLadder.Evidence.Select(e =>
            e.Stage == VerificationStage.GoldenVectors
                ? Reseal(e with { OracleAuthorityId = null }) : e).ToArray()
    };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.VerificationRefused, CompilationStage.IndependentVerification);
    fixture.Ladder.Result = fixture.GoodLadder with { RequiredStages = [] };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.VerificationRefused, CompilationStage.IndependentVerification);
    fixture.Ladder.Result = fixture.GoodLadder;
    Check(fixture.GoodLadder.Evidence.Count == Enum.GetValues<VerificationStage>().Length &&
        fixture.GoodLadder.Evidence.Any(e => e.Disposition == VerificationDisposition.NotRun),
        "P06 complete ladder reports optional NotRun explicitly");

    // Backend exception, tool failure, hash mutation and empty RTL are all No-Go.
    fixture.Frontend.Throw = true;
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.StageException, CompilationStage.SourceAdmission);
    fixture.Frontend.Throw = false;
    fixture.Backend.Result = fixture.GoodRtl with { Accepted = false };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.RtlRefused, CompilationStage.RtlEmission);
    fixture.Backend.Result = fixture.GoodRtl with { Files = [] };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.RtlRefused, CompilationStage.RtlEmission);
    fixture.Backend.Result = fixture.GoodRtl with
    {
        Files = Enumerable.Range(0, 129).Select(i => fixture.GoodRtl.Files[0] with
            { Path = $"rtl/candidate-{i:D3}.sv" }).ToArray()
    };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.RtlRefused, CompilationStage.RtlEmission);
    fixture.Backend.Result = fixture.GoodRtl with
        { Files = [fixture.GoodRtl.Files[0] with { Content = "tampered" }] };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.RtlRefused, CompilationStage.RtlEmission);
    fixture.Backend.Result = fixture.GoodRtl with
    {
        Files = [fixture.GoodRtl.Files[0] with { Path = "C:\\candidate.sv" }]
    };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.RtlRefused, CompilationStage.RtlEmission);
    fixture.Backend.Result = fixture.GoodRtl with
    {
        Files = [fixture.GoodRtl.Files[0] with { Path = "rtl\\candidate.sv" }]
    };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.RtlRefused, CompilationStage.RtlEmission);
    fixture.Backend.Result = fixture.GoodRtl with
    {
        Files = [fixture.GoodRtl.Files[0],
            fixture.GoodRtl.Files[0] with { Path = "RTL/CANDIDATE.sv" }]
    };
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.RtlRefused, CompilationStage.RtlEmission);
    fixture.Backend.Result = fixture.GoodRtl;

    // A disk artifact mutation invalidates the candidate, independently of a
    // backend's in-memory metadata.
    var rtlPath = Path.Combine(fixture.Request.VerificationWorkspace, "rtl", "candidate.sv");
    File.WriteAllText(rtlPath, "mutated");
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.RtlRefused, CompilationStage.RtlEmission);
    File.WriteAllText(rtlPath, fixture.GoodRtl.Files[0].Content);

    // The ladder could mutate the file after the coordinator's preflight.
    fixture.Ladder.MutateRtlPath = rtlPath;
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.VerificationRefused, CompilationStage.IndependentVerification);
    fixture.Ladder.MutateRtlPath = null;
    File.WriteAllText(rtlPath, fixture.GoodRtl.Files[0].Content);

    fixture.Ladder.ThrowTimeout = true;
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.ToolTimeout, CompilationStage.IndependentVerification);
    fixture.Ladder.ThrowTimeout = false;
    using (var canceled = new CancellationTokenSource())
    {
        canceled.Cancel();
        try
        {
            await fixture.Coordinator.CompileAsync(fixture.Request, canceled.Token);
            throw new Exception("P08 canceled run must not complete");
        }
        catch (OperationCanceledException) { }
    }

    // Strict fake authority explicitly refuses unless test has enabled its
    // exact-reference policy. A Passed ladder alone is insufficient.
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.EvidenceRefused, CompilationStage.EvidencePromotion);
    fixture.Gate.Allow = true;
    var accepted = await fixture.Coordinator.CompileAsync(fixture.Request);
    Check(accepted.Accepted && accepted.CandidateRtl is not null &&
        accepted.Verification is not null && accepted.ValidatedDesign is not null,
        "synthetic complete-chain positive transition");
    Check(accepted.Stages.All(s => s.Status == CompilationStageStatus.Completed),
        "every accepted stage must be completed");
    Check(fixture.Gate.Calls == 2, "gate invoked exactly for both complete-chain runs");
    fixture.Gate.MutateRtlPath = rtlPath;
    Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
        OrchestrationDiagnosticCodes.EvidenceRefused, CompilationStage.EvidencePromotion);
    fixture.Gate.MutateRtlPath = null;
    File.WriteAllText(rtlPath, fixture.GoodRtl.Files[0].Content);
    // The manifest collection is caller-owned even when the record itself is
    // init-only. Recheck after the gate catches in-flight authoring mutations.
    var mutableManifest = (IList<HardwareBindingEntry>)fixture.Request.Manifest!.Bindings;
    var originalBinding = mutableManifest[0];
    fixture.Gate.OnEvaluate = () =>
        mutableManifest[0] = originalBinding with { Revision = originalBinding.Revision + 1 };
    try
    {
        Refused(await fixture.Coordinator.CompileAsync(fixture.Request),
            OrchestrationDiagnosticCodes.EvidenceRefused, CompilationStage.EvidencePromotion);
    }
    finally
    {
        fixture.Gate.OnEvaluate = null;
        mutableManifest[0] = originalBinding;
    }
    using (var cancelWhileGating = new CancellationTokenSource())
    {
        fixture.Gate.OnEvaluate = () => cancelWhileGating.Cancel();
        try
        {
            await fixture.Coordinator.CompileAsync(fixture.Request, cancelWhileGating.Token);
            throw new Exception("P08 must honor cancellation immediately after evidence gate.");
        }
        catch (OperationCanceledException) { }
        finally { fixture.Gate.OnEvaluate = null; }
    }
    var replay = await fixture.Coordinator.CompileAsync(fixture.Request);
    Check(replay.Accepted, "deterministic replay may only accept the same exact chain");
    Check(string.Join("|", accepted.Stages) == string.Join("|", replay.Stages) &&
        string.Join("|", accepted.Diagnostics) == string.Join("|", replay.Diagnostics),
        "stable stages and diagnostic replay");
    Check(HardwareCompilationCoordinator.ComputeRtlSetDigest(fixture.GoodRtl.Files) ==
        HardwareCompilationCoordinator.ComputeRtlSetDigest(fixture.GoodRtl.Files.Reverse().ToArray()),
        "canonical RTL file ordering");
    Check(HardwareCompilationCoordinator.ComputeRtlSetDigest(fixture.GoodRtl.Files) ==
        Hash("rtl/candidate.sv\0" + fixture.GoodRtl.Files[0].Sha256 + "\n"),
        "P08 RTL-set digest is byte-identical to P06 HashFiles");

    // CW-INT-07: the P09 executor is opt-in, with real canonical HWIR
    // identities. All authority here remains synthetic P08 transport doubles.
    const string exactOptions = "{\"rule\":\"identity\"}";
    var identityPass = new ExecutableHardwareModulePass(
        new HardwarePassDefinition("cw-int07-identity", HardwarePassDependencyMode.FullyParallel),
        "v1", Hash(exactOptions), HardwareModulePassEffects.ReadModule,
        (ctx, _) => Task.FromResult(ctx.Module))
    {
        ExactOptions = exactOptions, ProfileId = "cw-int07/identity/v1"
    };
    var optioned = fixture.Request with
    {
        PreEmissionOptimization = new HardwarePreEmissionOptimization(
            [identityPass], new HardwarePassRunOptions(MaxConcurrency: 1))
    };
    var optimizedSerial = await fixture.Coordinator.CompileAsync(optioned);
    var optimizedParallel = await fixture.Coordinator.CompileAsync(optioned with
    {
        PreEmissionOptimization = optioned.PreEmissionOptimization! with
        {
            RunOptions = new HardwarePassRunOptions(MaxConcurrency: 4)
        }
    });
    Check(optimizedSerial.Accepted && optimizedParallel.Accepted &&
        optimizedSerial.PassJournal is not null &&
        optimizedSerial.PassJournal.Sha256 == optimizedParallel.PassJournal?.Sha256 &&
        optimizedSerial.PassJournal.Entries.Single().ExactOptions == exactOptions &&
        optimizedSerial.PassJournal.OriginalDesignCanonicalDigest ==
            optimizedSerial.PassJournal.PostDesignCanonicalDigest,
        "no-op pre-emission pass journals identical for serial and parallel orchestration");

    // Mutation: a syntactically valid ADD -> SUB change may be semantically
    // admissible; it is never independently proved by deterministic replay.
    var signChange = new ExecutableHardwareModulePass(
        new HardwarePassDefinition("cw-int07-change-sign", HardwarePassDependencyMode.Serial),
        "v1", Hash(exactOptions),
        HardwareModulePassEffects.ReadModule | HardwareModulePassEffects.WriteModule,
        (ctx, _) => Task.FromResult(ctx.Module with
        {
            Nodes = ctx.Module.Nodes.Select(node => node is HwOperationNode op ?
                op with { Opcode = "sub" } : node).ToArray()
        }))
    {
        ExactOptions = exactOptions, ProfileId = "cw-int07/mutation/v1"
    };
    Check(fixture.Frontend.CandidateDesignNodesContainAdd(), 
        "fixture must start with original ADD opcode");
    var backendCallsBeforeMutation = fixture.Backend.Calls;
    Refused(await fixture.Coordinator.CompileAsync(optioned with
    {
        PreEmissionOptimization = new HardwarePreEmissionOptimization(
            [signChange], new HardwarePassRunOptions())
    }), OrchestrationDiagnosticCodes.OptimizationUnproven,
        CompilationStage.HardwareIrValidation);
    Check(fixture.Backend.Calls == backendCallsBeforeMutation &&
        fixture.Frontend.CandidateDesignNodesContainAdd(),
        "semantic mutation must not reach accepted RTL backend or alter the frontend");

    fixture.Backend.AllowAnyHwirForResearch = true;
    try
    {
        var researchSign = await fixture.Coordinator.ResearchCandidateAsync(proposal with
        {
            PreEmissionOptimization = new HardwarePreEmissionOptimization(
                [signChange], new HardwarePassRunOptions())
        });
        Check(researchSign.Status == HardwareCandidateStatus.Candidate &&
            researchSign.PassJournal is not null &&
            researchSign.PassJournal.OriginalDesignCanonicalDigest !=
                researchSign.PassJournal.PostDesignCanonicalDigest &&
            researchSign.ValidatedDesign!.Design.Modules.Single().Nodes
                .OfType<HwOperationNode>().Single().Opcode == "sub" &&
            fixture.Frontend.CandidateDesignNodesContainAdd(),
            "changed arithmetic is a research candidate only, with an unproven journal");
    }
    finally { fixture.Backend.AllowAnyHwirForResearch = false; }

    Refused(await fixture.Coordinator.CompileAsync(optioned with
    {
        PreEmissionOptimization = new HardwarePreEmissionOptimization(
            [identityPass with { OptionsSha256 = new string('f', 64) }],
            new HardwarePassRunOptions())
    }), OrchestrationDiagnosticCodes.OptimizationRefused,
        CompilationStage.HardwareIrValidation);

    // The accepted path never executes external candidate optimizers: they
    // have no independent positive equivalence authority at this boundary.
    Refused(await fixture.Coordinator.CompileAsync(optioned with
    {
        PreEmissionOptimization = optioned.PreEmissionOptimization! with
        {
            ExternalCandidate = new HardwareExternalOptimizationStep(
                null!, [], null!, "", TimeSpan.Zero)
        }
    }), OrchestrationDiagnosticCodes.OptimizationRefused,
        CompilationStage.HardwareIrValidation);

    var sharedMutation = identityPass with
    {
        Definition = new HardwarePassDefinition("cw-int07-shared",
            HardwarePassDependencyMode.Serial, MutatesSharedState: true),
        Effects = HardwareModulePassEffects.ReadModule |
            HardwareModulePassEffects.MutateSharedState
    };
    Refused(await fixture.Coordinator.CompileAsync(optioned with
    {
        PreEmissionOptimization = new HardwarePreEmissionOptimization(
            [sharedMutation], new HardwarePassRunOptions(ReplayPurePasses: false))
    }), OrchestrationDiagnosticCodes.OptimizationRefused,
        CompilationStage.HardwareIrValidation);

    var timedPass = new ExecutableHardwareModulePass(
        new HardwarePassDefinition("cw-int07-timeout", HardwarePassDependencyMode.Serial),
        "v1", Hash(exactOptions), HardwareModulePassEffects.ReadModule,
        async (ctx, ct) => { await Task.Delay(250, ct); return ctx.Module; })
    {
        ExactOptions = exactOptions, ProfileId = "cw-int07/timeout/v1"
    };
    Refused(await fixture.Coordinator.CompileAsync(optioned with
    {
        PreEmissionOptimization = new HardwarePreEmissionOptimization(
            [timedPass], new HardwarePassRunOptions(
                WorkerTimeout: TimeSpan.FromMilliseconds(1)))
    }), OrchestrationDiagnosticCodes.OptimizationRefused,
        CompilationStage.HardwareIrValidation);

    using (var cancellation = new CancellationTokenSource())
    {
        var cancelPass = new ExecutableHardwareModulePass(
            new HardwarePassDefinition("cw-int07-cancel", HardwarePassDependencyMode.Serial),
            "v1", Hash(exactOptions), HardwareModulePassEffects.ReadModule,
            (ctx, _) =>
            {
                cancellation.Cancel();
                return Task.FromResult(ctx.Module);
            })
        {
            ExactOptions = exactOptions, ProfileId = "cw-int07/cancel/v1"
        };
        try
        {
            await fixture.Coordinator.CompileAsync(optioned with
            {
                PreEmissionOptimization = new HardwarePreEmissionOptimization(
                    [cancelPass], new HardwarePassRunOptions())
            }, cancellation.Token);
            throw new Exception("Canceled optimization must not reach backend.");
        }
        catch (OperationCanceledException) { }
    }
    Check(fixture.Frontend.CandidateDesignNodesContainAdd(),
        "failed/canceled optimization preserves the original synthetic frontend HWIR");

    Console.WriteLine("CW-INT-07 coordinator fixture checks: identity, arithmetic mutation refusal, research, exact options, timeout/cancel.");
    Console.WriteLine("P08 orchestration smoke PASS: candidate unqualified; accepted only by strict synthetic gate.");
    Console.WriteLine("Scope: no real CIRCT, Golden comparison, or formal equivalence performed.");
}
finally
{
    fixture.Dispose();
}

sealed class Fixture : IDisposable
{
    public HardwareCompilationRequest Request { get; }
    public BindingResolutionResult Resolution { get; }
    public HardwareBackendResult GoodRtl { get; }
    public VerificationLadderResult GoodLadder { get; }
    public FakeResolver Resolver { get; }
    public FakeFrontend Frontend { get; }
    public HwDesign Design { get; }
    public FakeBackend Backend { get; }
    public FakeLadder Ladder { get; }
    public FakeGate Gate { get; }
    public HardwareCompilationCoordinator Coordinator { get; }
    private readonly string _root;

    public Fixture()
    {
        var profile = "hwp-scalar-v1";
        var source = new HardwareBindingSource
        {
            Repository = "https://github.com/example/fixture",
            Commit = new string('a', 40), Path = "src/Ops.cs", Assembly = "Fixture",
            Type = "Fixture.Ops", Member = "AddWord", MemberKind = "method",
            ParameterTypes = ["System.UInt64", "System.UInt64"],
            ReturnType = "System.UInt64", SourceDigest = new string('a', 64),
            SymbolDigest = new string('b', 64)
        };
        var binding = new HardwareBindingEntry
        {
            BindingId = "fixture.scalar.addword.v1", Revision = 1,
            Status = HwBindingStatus.Verified, Source = source,
            Hardware = new HardwareBindingHardware
            {
                ModuleName = "scalar_addw", Kind = "combinational",
                SemanticId = "scalar.addw.signextend32.wrap.v1",
                ResultWidth = 64, Signedness = "mixed", Overflow = "wrap",
                LatencyCycles = 0, InitiationInterval = 1
            },
            Implementation = new HardwareBindingImplementation { Kind = "extracted" },
            Policy = new HardwareBindingPolicy
            {
                LanguageProfile = profile, Target = "portable",
                RequiredLadder =
                [
                    "SourceIdentity", "HardwareAdmission", "CanonicalHwir",
                    "GoldenVectors", "RtlSimulation", "BoundedFormal", "RtlEquivalence"
                ]
            },
            // A manifest evidence entry is ONLY an authoring requirement, not proof.
            Evidence = [new HardwareBindingEvidence
                { EvidenceId = "fixture-authoring", Digest = new string('a', 64), Level = "functional" }]
        };
        var manifest = new HardwareBindingsManifest
        {
            // Explicit mutable backing collection for adversarial in-flight
            // authoring mutation tests, never for successful production use.
            Bindings = new List<HardwareBindingEntry> { binding },
            Toolchain = new HardwareBindingsToolchain
            {
                SdkPin = "11.0.100-rc.2.26504.105", LanguageVersion = "15.0",
                HardwareLanguageProfile = profile, Backend = "circt"
            }
        };
        var identity = new HwSourceSymbolIdentity(source.Repository, source.Commit,
            source.Path, source.Assembly!, source.Type, source.Member, source.MemberKind,
            source.ParameterTypes, source.ReturnType, source.GenericArity,
            source.SourceDigest, source.SymbolDigest);
        var contract = new HwHardwareContract(binding.Hardware.SemanticId,
            HwModuleKind.Combinational,
            [
                new HwPortContract("lhs", HwPortDirection.Input, new HwBitVectorType(64)),
                new HwPortContract("rhs", HwPortDirection.Input, new HwBitVectorType(64)),
                new HwPortContract("result", HwPortDirection.Output,
                    new HwBitVectorType(64, HwSignedness.Mixed))
            ], new HwTimingContract(0, 1), Overflow: HwOverflowMode.Wrap);
        var closure = new HwSourceClosure(new string('c', 64),
            [new string('d', 64)], [new string('e', 64)]);
        Resolution = new BindingResolutionResult(HwAdmissionVerdict.Admitted, binding, identity,
            contract, [], closure);
        var target = new HwTargetDescription("portable", "generic", "circt",
            ToolchainDigest: HardwareBindingLockCodec.ComputeToolchainDigest(manifest));
        var bindingsLock = HardwareBindingLockCodec.Create(manifest, [Resolution], target);
        var toolchain = new HwToolchainIdentity(manifest.Toolchain.SdkPin,
            manifest.Toolchain.LanguageVersion, profile, "circt-cli");
        var design = new HwDesign("hwir/v0.1", "top",
            [new HwModule("top", "scalar_addw", contract.Ports,
                [new HwOperationNode("calc", "add", ["lhs", "rhs"],
                    new HwBitVectorType(64))], [], contract)],
            toolchain, []);
        Design = design;
        var validated = new HwValidatedDesign(design,
            new CanonicalHwirSerializer().ComputeSha256(design), []);
        const string sv = "module scalar_addw(input logic a, output logic y); assign y = a; endmodule\n";
        GoodRtl = new HardwareBackendResult(true,
            [new RtlSourceFile("rtl/candidate.sv", sv,
                Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(sv))).ToLowerInvariant())], [], new string('b', 64));
        var rtlDigest = HardwareCompilationCoordinator.ComputeRtlSetDigest(GoodRtl.Files);
        GoodLadder = new VerificationLadderResult(binding.BindingId,
            VerificationDisposition.Passed,
            Enum.GetValues<VerificationStage>().Select(stage =>
            {
                var isPassed = binding.Policy.RequiredLadder.Contains(stage.ToString(),
                    StringComparer.Ordinal);
                var external = stage is VerificationStage.RtlSimulation or
                    VerificationStage.BoundedFormal or VerificationStage.RtlEquivalence;
                var evidence = new VerificationEvidence("", stage,
                    isPassed ? VerificationDisposition.Passed : VerificationDisposition.NotRun,
                    source.SourceDigest!, validated.CanonicalDigest, rtlDigest,
                    bindingsLock.ToolchainDigest,
                    external ? "pinned-independent-verified-fixture --exact" : null,
                    external ? 0 : null,
                    isPassed ? new string('e', 64) : null,
                    isPassed ? null : "Optional stage not performed.")
                {
                    LockDigest = HardwareBindingLockCodec.Sha256(bindingsLock),
                    TargetDigest = bindingsLock.TargetDigest,
                    OracleSourceDigest = new string('1', 64),
                    InputSha256 = new string('2', 64),
                    OutputSha256 = external ? new string('3', 64) : "",
                    ToolBinarySha256 = external ? new string('4', 64) : "",
                    ToolVersion = external ? "fixture-tool/1" : null,
                    AuthorityId = stage is VerificationStage.BoundedFormal or
                        VerificationStage.RtlEquivalence ? "p08-independent-fixture-only" : null,
                    AuthorityEvidenceSha256 = stage is VerificationStage.BoundedFormal or
                        VerificationStage.RtlEquivalence ? new string('5', 64) : null,
                    OracleAuthorityId = stage == VerificationStage.GoldenVectors
                        ? "p08-independent-golden-fixture-only" : null,
                    OracleAuthorityEvidenceSha256 = stage == VerificationStage.GoldenVectors
                        ? new string('6', 64) : null
                };
                return evidence with
                    { EvidenceId = ImmutableVerificationEvidence.ComputeId(evidence) };
            }).ToArray(), [])
        {
            RequiredStages = binding.Policy.RequiredLadder
                .Select(name => Enum.Parse<VerificationStage>(name, ignoreCase: true))
                .Order().ToArray()
        };
        _root = Path.Combine(Path.GetTempPath(), "cw-p08-sessions-" + Guid.NewGuid().ToString("N"));
        var sessionId = "session-" + Guid.NewGuid().ToString("N");
        var workspace = Path.Combine(_root, sessionId);
        Directory.CreateDirectory(Path.Combine(workspace, "rtl"));
        File.WriteAllText(Path.Combine(workspace, "rtl", "candidate.sv"), sv);
        var inputDigest = new string('9', 64);
        var sourceRequest = new HardwareSourceRequest(["src/Ops.cs"], [], [],
            [source.Member], toolchain, inputDigest);
        var session = new HardwareBuildSession(sessionId, workspace, toolchain,
            inputDigest, HardwareBindingLockCodec.Sha256(bindingsLock),
            bindingsLock.TargetDigest);
        Request = new HardwareCompilationRequest(binding, bindingsLock, sourceRequest,
            closure, target, new HardwareBackendOptions("circt-cli", Path.Combine(workspace, "not-an-executed-tool"),
                "generic", new Dictionary<string, string>()), workspace, manifest, session);
        Resolver = new FakeResolver(Resolution);
        Frontend = new FakeFrontend(new HardwareFrontendResult(
            new HardwareAdmissionReport(HwAdmissionVerdict.Admitted, [], identity, profile),
            design, []));
        Backend = new FakeBackend(GoodRtl, validated.CanonicalDigest);
        Ladder = new FakeLadder(GoodLadder, binding.BindingId, validated.CanonicalDigest);
        Gate = new FakeGate(binding.BindingId, bindingsLock, source.SourceDigest!,
            validated.CanonicalDigest, rtlDigest, bindingsLock.ToolchainDigest,
            GoodLadder.Evidence.Where(e => binding.Policy.RequiredLadder.Contains(
                e.Stage.ToString(), StringComparer.Ordinal)).ToArray());
        Coordinator = new HardwareCompilationCoordinator(Resolver, Frontend,
            new FakeValidator(new HwValidationResult(true, validated, [])),
            Backend, Ladder, Gate, new InlineManagedScheduler());
    }

    public void Dispose() => Directory.Delete(_root, recursive: true);
}

sealed class FakeResolver(BindingResolutionResult initial) : IHardwareBindingResolver
{
    public BindingResolutionResult Result { get; set; } = initial;
    public int Calls { get; private set; }
    public BindingResolutionResult Resolve(HardwareBindingEntry binding, HwSourceClosure closure,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        return Result with
        {
            Binding = binding,
            Verdict = binding.Source == Result.Binding.Source &&
                ReferenceEquals(closure, Result.OwnedSourceClosure)
                ? Result.Verdict : HwAdmissionVerdict.Refused
        };
    }
}
sealed class FakeFrontend(HardwareFrontendResult result) : IHardwareFrontend
{
    public bool Throw { get; set; }
    public bool CandidateDesignNodesContainAdd() =>
        result.CandidateDesign?.Modules.Single().Nodes.OfType<HwOperationNode>()
            .Single().Opcode == "add";
    public HardwareFrontendResult Extract(HardwareSourceRequest source,
        HardwareBindingEntry binding, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (Throw) throw new InvalidOperationException("injected frontend stage failure");
        var exact = result.CandidateDesign is not null &&
            source.SourcePaths.Count == 1 &&
            source.SourcePaths[0] == binding.Source.Path &&
            source.RootSelectors.Contains(binding.Source.Member, StringComparer.Ordinal) &&
            source.Toolchain == result.CandidateDesign.Toolchain &&
            binding.Policy.LanguageProfile == result.Admission.LanguageProfile;
        return exact ? result : result with
        {
            Admission = result.Admission with { Verdict = HwAdmissionVerdict.Refused },
            CandidateDesign = null
        };
    }
}
sealed class CancellationObservingValidator(CancellationTokenSource cancellation)
    : IHardwareIrValidator
{
    public bool ReceivedToken { get; private set; }
    public HwValidationResult Validate(HwDesign design,
        CancellationToken cancellationToken = default)
    {
        ReceivedToken = cancellationToken == cancellation.Token;
        cancellationToken.ThrowIfCancellationRequested();
        throw new InvalidOperationException("validation should observe cancellation");
    }
}
sealed class CancellingManagedScheduler(CancellationTokenSource cancellation)
    : IManagedWorkScheduler
{
    public Task<T> RunCpuBoundAsync<T>(Func<CancellationToken, T> operation,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken != cancellation.Token)
            throw new InvalidOperationException("scheduler did not receive caller token");
        cancellation.Cancel();
        return Task.FromResult(operation(cancellationToken));
    }
}
sealed class FakeValidator(HwValidationResult result) : IHardwareIrValidator
{
    public HwValidationResult Validate(HwDesign design,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        // Synthetic transport validator: not a semantic/oracle authority.
        // The opt-in pass path also exercises revalidation of detached snapshots.
        if (ReferenceEquals(design, result.Validated?.Design)) return result;
        string digest = new CanonicalHwirSerializer().ComputeSha256(design);
        return new HwValidationResult(true, new HwValidatedDesign(design, digest, []), []);
    }
}
sealed class FakeBackend(HardwareBackendResult initial, string expectedHwirDigest) : IHardwareBackend
{
    public string BackendId => "circt-cli";
    public HardwareBackendResult Result { get; set; } = initial;
    public bool AllowAnyHwirForResearch { get; set; }
    public int Calls { get; private set; }
    public Task<HardwareBackendResult> EmitAsync(HwValidatedDesign design,
        HardwareBackendOptions options, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        return Task.FromResult((AllowAnyHwirForResearch ||
            design.CanonicalDigest == expectedHwirDigest) &&
            options.BackendId == BackendId &&
            Path.IsPathFullyQualified(options.ToolchainPath)
            ? Result : Result with { Accepted = false, Files = [] });
    }
}
sealed class FakeLadder(VerificationLadderResult initial, string expectedBindingId,
    string expectedHwirDigest) : IHardwareVerificationLadder
{
    public int Calls { get; private set; }
    public bool ThrowTimeout { get; set; }
    public string? MutateRtlPath { get; set; }
    public VerificationLadderResult Result { get; set; } = initial;
    public Task<VerificationLadderResult> RunAsync(HardwareBindingEntry binding,
        HwValidatedDesign design, string rtlDirectory,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        if (ThrowTimeout) throw new OperationCanceledException("fake timeout");
        if (binding.BindingId != expectedBindingId ||
            design.CanonicalDigest != expectedHwirDigest)
            throw new InvalidOperationException("ladder received a mismatched design or binding");
        if (!Directory.Exists(rtlDirectory) ||
            !File.Exists(Path.Combine(rtlDirectory, "rtl", "candidate.sv")))
            throw new InvalidOperationException("missing exact workspace RTL");
        if (MutateRtlPath is not null)
            File.WriteAllText(MutateRtlPath, "ladder-mutated-rtl");
        return Task.FromResult(Result);
    }
}
sealed class FakeGate(
    string expectedId, HardwareBindingsLock expectedLock,
    string source, string hwir, string rtl, string tool,
    IReadOnlyList<VerificationEvidence> expectedEvidence) : IHardwareBindingEvidenceGate
{
    public bool Allow { get; set; }
    public int Calls { get; private set; }
    public string? MutateRtlPath { get; set; }
    public Action? OnEvaluate { get; set; }
    public HwAdmissionVerdict Evaluate(HardwareBindingEntry binding,
        HardwareBindingsLock bindingLock, IReadOnlyList<HwEvidenceReference> evidence)
    {
        Calls++;
        OnEvaluate?.Invoke();
        if (MutateRtlPath is not null)
            File.WriteAllText(MutateRtlPath, "gate-mutated-rtl");
        var ids = expectedEvidence.Select(e => e.EvidenceId)
            .ToHashSet(StringComparer.Ordinal);
        return Allow && binding.BindingId == expectedId &&
            HardwareBindingLockCodec.Sha256(bindingLock) ==
                HardwareBindingLockCodec.Sha256(expectedLock) &&
            evidence.Count == ids.Count &&
            evidence.All(e => ids.Remove(e.EvidenceId) &&
                e.SourceDigest == source && e.HwirDigest == hwir &&
                e.RtlDigest == rtl && e.ToolchainDigest == tool &&
                e.Digest == new string('e', 64)) &&
            ids.Count == 0
            ? HwAdmissionVerdict.Admitted : HwAdmissionVerdict.Refused;
    }
}
sealed class InlineManagedScheduler : IManagedWorkScheduler
{
    public Task<T> RunCpuBoundAsync<T>(Func<CancellationToken, T> operation,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(operation(cancellationToken));
    }
}

sealed class DeferredManagedScheduler : IManagedWorkScheduler
{
    private Func<CancellationToken, object?>? _operation;
    private TaskCompletionSource<object?>? _completion;
    public CancellationToken ReceivedToken { get; private set; }
    public Task<T> RunCpuBoundAsync<T>(Func<CancellationToken, T> operation,
        CancellationToken cancellationToken = default)
    {
        ReceivedToken = cancellationToken;
        _operation = token => operation(token);
        _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        return Await<T>(_completion.Task);

        async Task<T> Await<T>(Task<object?> task) => (T)(await task)!;
    }
    public void Execute()
    {
        try { _completion!.SetResult(_operation!(ReceivedToken)); }
        catch (Exception error) { _completion!.SetException(error); }
    }
}

sealed class CancellationAwareDeferredManagedScheduler : IManagedWorkScheduler
{
    private Func<CancellationToken, object?>? _operation;
    private TaskCompletionSource<object?>? _completion;
    public CancellationToken ReceivedToken { get; private set; }

    public Task<T> RunCpuBoundAsync<T>(Func<CancellationToken, T> operation,
        CancellationToken cancellationToken = default)
    {
        ReceivedToken = cancellationToken;
        _operation = token => operation(token);
        _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        return Await<T>(_completion.Task);

        async Task<T> Await<T>(Task<object?> task) => (T)(await task)!;
    }

    public void Execute()
    {
        try
        {
            ReceivedToken.ThrowIfCancellationRequested();
            _completion!.SetResult(_operation!(ReceivedToken));
        }
        catch (Exception error) { _completion!.SetException(error); }
    }
}

sealed class CapturingSchedulingFrontend : IHardwareSchedulingFrontend
{
    public int Calls { get; private set; }
    public CancellationToken ReceivedToken { get; private set; }

    public CircuitWeave.Frontend.Roslyn.BehavioralScheduleProjectionResult ProjectStraightLineSchedule(
        HardwareSourceRequest request, HardwareBindingEntry binding,
        CancellationToken cancellationToken = default)
    {
        ReceivedToken = cancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        Calls++;
        return CircuitWeave.Frontend.Roslyn.BehavioralScheduleProjectionResult.Reject("fixture refusal");
    }
}

sealed class CapturingMemoryFrontend : IHardwareMemoryFrontend
{
    public byte[]? InitialImage { get; private set; }
    public CancellationToken ReceivedToken { get; private set; }
    public HwValidationResult ExtractBoundedRam(HardwareBindingSource source, string moduleName,
        string semanticId, string clockPort, string readDataPort, ReadOnlyMemory<byte> initialBytes,
        HwToolchainIdentity toolchain, CancellationToken cancellationToken = default)
    {
        ReceivedToken = cancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        InitialImage = initialBytes.ToArray();
        return new(false, null, []);
    }
}

sealed class LegacyCoordinator : IHardwareCompilationCoordinator
{
    public Task<HardwareCompilationResult> CompileAsync(HardwareCompilationRequest request,
        CancellationToken cancellationToken = default) =>
        throw new InvalidOperationException("Compatibility default must never call accepted compilation.");
}
