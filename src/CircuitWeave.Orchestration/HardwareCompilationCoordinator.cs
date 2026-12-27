using System.Collections.ObjectModel;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration.PassExecution;
using CircuitWeave.Orchestration.PassExecution.External;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Orchestration;

/// <summary>
/// Coordinator is a transport and refusal boundary, not an oracle. A backend's
/// Accepted flag only means that the candidate was emitted. Only an independent
/// ladder and the evidence gate may authorize promotion of pinned, on-disk RTL.
/// </summary>
public sealed class HardwareCompilationCoordinator(
    IHardwareBindingResolver resolver,
    IHardwareFrontend frontend,
    IHardwareIrValidator validator,
    IHardwareBackend backend,
    IHardwareVerificationLadder ladder,
    IHardwareBindingEvidenceGate evidenceGate,
    IManagedWorkScheduler managedWork) : IHardwareCompilationCoordinator
{
    private readonly HardwareFrontendStages _frontendStages = new(frontend, validator, managedWork);

    public async Task<HardwareCompilationResult> CompileAsync(
        HardwareCompilationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        State state = await ExecuteAsync(request, acceptedPath: true, cancellationToken)
            .ConfigureAwait(false);
        return new HardwareCompilationResult(state.Promoted,
            state.Stages.ToArray(), state.Diagnostics.ToArray(),
            state.Promoted ? state.Rtl : null,
            state.Verification, state.Promoted ? state.Design : null)
        {
            PassJournal = state.PassJournal
        };
    }

    public async Task<HardwareCandidateResearchResult> ResearchCandidateAsync(
        HardwareCompilationRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        State state = await ExecuteAsync(request, acceptedPath: false, cancellationToken)
            .ConfigureAwait(false);
        bool candidate = state.Rtl is not null &&
            state.Stages[(int)CompilationStage.RtlEmission].Status == CompilationStageStatus.Completed;
        if (candidate)
            state.Diagnostics.Add(new HwDiagnostic(OrchestrationDiagnosticCodes.UnqualifiedCandidate,
                HwDiagnosticSeverity.Warning,
                "Candidate-only research: no binding authorization, independent proof or RTL promotion."));
        HardwareCandidateResearchResult result = new HardwareCandidateResearchResult(
            candidate ? HardwareCandidateStatus.Candidate : HardwareCandidateStatus.Refused,
            state.Stages.ToArray(), state.Diagnostics.ToArray(),
            candidate ? state.Rtl : null, candidate ? state.Design : null)
        {
            PassJournal = candidate ? state.PassJournal : null,
            PassJournalInputSnapshot = candidate ? state.PassJournalInputSnapshot : null,
            ExternalCandidates = candidate ? state.ExternalCandidates : null
        };
        return result;
    }

    private async Task<State> ExecuteAsync(HardwareCompilationRequest request,
        bool acceptedPath, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        State s = new State();
        CompilationStage current = CompilationStage.BindingAuthorization;
        try
        {
            if (request.Binding is null || request.Source is null ||
                request.OwnedSourceClosure is null || request.Target is null ||
                request.BackendOptions is null ||
                string.IsNullOrWhiteSpace(request.Binding.BindingId) ||
                request.Source.Toolchain is null ||
                request.BackendOptions.BackendId != backend.BackendId ||
                request.Source.Toolchain.BackendId != backend.BackendId ||
                request.Binding.Policy is null || request.Binding.Source is null)
                return s.Refuse(current, OrchestrationDiagnosticCodes.BindingDenied,
                    "Unpinned or mismatched binding, backend and source request.");

            if (acceptedPath)
            {
                if (request.Binding.Status != HwBindingStatus.Verified)
                    return s.Refuse(current, OrchestrationDiagnosticCodes.BindingDenied,
                        "Proposed or blocked bindings cannot produce accepted RTL.");
                if (request.BindingLock is null || request.Manifest is null ||
                    request.Manifest.Bindings is null || request.Manifest.Bindings.Count != 1 ||
                    request.Manifest.Bindings[0].BindingId != request.Binding.BindingId ||
                    JsonSerializer.Serialize(request.Manifest.Bindings[0]) !=
                    JsonSerializer.Serialize(request.Binding))
                    return s.Refuse(current, OrchestrationDiagnosticCodes.LockMissingOrStale,
                        "Exactly one matching manifest binding and a complete lock are required.");

                // No v0.2 multi-binding resolution collection is available at this seam.
                // Never silently treat a single selected binding as the entire lock.
                if (request.BindingLock.Bindings is null ||
                    request.BindingLock.Bindings.Count != 1 ||
                    request.BindingLock.Bindings[0].BindingId != request.Binding.BindingId ||
                    request.BindingLock.Bindings[0].Status != "verified" ||
                    !HardwareBuildSession.IsSha256(request.Binding.Source.SourceDigest) ||
                    !HardwareBuildSession.IsSha256(request.Binding.Source.SymbolDigest) ||
                    !HardwareBuildSession.IsSha256(request.Source.SourceInputsDigest))
                    return s.Refuse(current, OrchestrationDiagnosticCodes.LockMissingOrStale,
                        "Exact verified lock, source digest and source-input pin are required.");

                if (request.Session is null)
                    return s.Refuse(current, OrchestrationDiagnosticCodes.SessionMismatch,
                        "An owned, pinned build session is required.");
                request.Session.Validate();
                if (request.VerificationWorkspace != request.Session.WorkspaceRoot ||
                    request.Session.SourceInputsDigest != request.Source.SourceInputsDigest ||
                    request.Session.BindingsLockDigest !=
                        HardwareBindingLockCodec.Sha256(request.BindingLock) ||
                    request.Session.HardwareTargetDigest != request.BindingLock.TargetDigest ||
                    request.Session.Toolchain != request.Source.Toolchain ||
                    request.Target.ToolchainDigest != request.BindingLock.ToolchainDigest ||
                    request.Target.Backend != request.Manifest.Toolchain.Backend ||
                    request.Target.Name != request.Binding.Policy.Target ||
                    request.BackendOptions.TargetFamily != request.Target.Family ||
                    request.Source.Toolchain.SdkVersion != request.Manifest.Toolchain.SdkPin ||
                    request.Source.Toolchain.LanguageVersion != request.Manifest.Toolchain.LanguageVersion ||
                    request.Source.Toolchain.HardwareLanguageProfile != request.Manifest.Toolchain.HardwareLanguageProfile ||
                    request.Manifest.Toolchain.HardwareLanguageProfile != request.Binding.Policy.LanguageProfile ||
                    request.Binding.Hardware.Kind != "combinational")
                    return s.Refuse(current, OrchestrationDiagnosticCodes.SessionMismatch,
                        "Source, toolchain, lock, bounded scalar profile, workspace or target changed.");
                if (!TryRequirements(request.Binding, out _))
                    return s.Refuse(current, OrchestrationDiagnosticCodes.UnsupportedPolicy,
                        "Unknown, incomplete or duplicate mandatory verification policy.");
                s.Complete(current,
                    "Verified status, singleton lock, target and workspace pins screened; source freshness follows.");
            }

            current = CompilationStage.SymbolResolution;
            BindingResolutionResult? resolved = await managedWork.RunCpuBoundAsync(
                ct => resolver.Resolve(request.Binding, request.OwnedSourceClosure, ct),
                cancellationToken).ConfigureAwait(false);
            if (resolved is null)
                return s.Refuse(current, OrchestrationDiagnosticCodes.ResolutionRefused,
                    "Resolver returned no result.");
            s.AddDiagnostics(resolved.Diagnostics);
            if (resolved.Verdict != HwAdmissionVerdict.Admitted ||
                resolved.ResolvedSource is null || resolved.Contract is null ||
                resolved.OwnedSourceClosure is null ||
                !SameClosure(resolved.OwnedSourceClosure, request.OwnedSourceClosure) ||
                JsonSerializer.Serialize(resolved.Binding) != JsonSerializer.Serialize(request.Binding) ||
                !MatchesSource(request.Binding.Source, resolved.ResolvedSource) ||
                s.HasError)
                return s.Refuse(current, OrchestrationDiagnosticCodes.ResolutionRefused,
                    "Exact source identity and independently owned body closure were not resolved.");

            if (acceptedPath)
            {
                // Reconstruct the canonical v0.2 lock from actual resolution, manifest
                // and target: matching a lock's binding ID is never sufficient.
                try
                {
                    HardwareBindingLockCodec.RequireCurrent(request.BindingLock!,
                        request.Manifest!, [resolved], request.Target);
                }
                catch (HardwareBindingLockException)
                {
                    return s.Refuse(current, OrchestrationDiagnosticCodes.LockMissingOrStale,
                        "Reconstructed source, semantic contract or target differs from the lock.");
                }
            }
            s.Complete(current, "Exact source symbol and owned closure checked against resolver result.");

            current = CompilationStage.SourceAdmission;
            HardwareFrontendResult? extracted = await _frontendStages.ExtractAsync(
                request.Source, request.Binding, cancellationToken).ConfigureAwait(false);
            if (extracted is null || extracted.Admission is null)
                return s.Refuse(current, OrchestrationDiagnosticCodes.SourceRefused,
                    "Frontend admission report is missing.");
            s.AddDiagnostics(extracted.Admission.Diagnostics);
            if (extracted.Admission.Verdict != HwAdmissionVerdict.Admitted ||
                extracted.CandidateDesign is null ||
                extracted.Admission.Symbol is null ||
                !MatchesSource(request.Binding.Source, extracted.Admission.Symbol) ||
                extracted.Admission.LanguageProfile != request.Binding.Policy.LanguageProfile ||
                s.HasError ||
                extracted.CandidateDesign.Toolchain != request.Source.Toolchain)
                return s.Refuse(current, OrchestrationDiagnosticCodes.SourceRefused,
                    "Frontend source identity, hardware profile or typed design does not match resolution.");
            s.Complete(current, "Source was admitted under the exact resolved symbol and language profile.");

            current = CompilationStage.HardwareIrValidation;
            HwValidationResult? ir = await _frontendStages.ValidateAsync(
                extracted.CandidateDesign, cancellationToken).ConfigureAwait(false);
            if (ir is null)
                return s.Refuse(current, OrchestrationDiagnosticCodes.HwirRefused,
                    "HWIR validator returned no result.");
            s.AddDiagnostics(ir.Diagnostics);
            if (!ir.Accepted || ir.Validated is null || s.HasError ||
                !HardwareBuildSession.IsSha256(ir.Validated.CanonicalDigest))
                return s.Refuse(current, OrchestrationDiagnosticCodes.HwirRefused,
                    "HWIR lacks admitted semantics and a canonical digest.");
            s.Design = ir.Validated;
            s.Complete(current, "Typed HWIR validator admitted this bounded design; not equivalence evidence.");

            HwValidatedDesign emissionDesign = ir.Validated;
            HardwarePreEmissionOptimization? optimization = request.PreEmissionOptimization;
            if (optimization is not null)
            {
                if (optimization.Passes is null || optimization.Passes.Count is < 1 or > 64 ||
                    optimization.RunOptions is null || !optimization.RunOptions.ReplayPurePasses ||
                    (acceptedPath && optimization.ExternalCandidate is not null))
                    return s.Refuse(current, OrchestrationDiagnosticCodes.OptimizationRefused,
                        "An explicit bounded managed pass plan is required; EXT16 is research-only.");

                // The request is untrusted: bind exact options bytes to the
                // declared SHA before any callback can run.
                ExecutableHardwareModulePass[] requestedPasses = optimization.Passes.ToArray();
                foreach (ExecutableHardwareModulePass? pass in requestedPasses)
                {
                    if (pass is null || pass.ExactOptions is null ||
                        pass.Effects.HasFlag(HardwareModulePassEffects.MutateSharedState) ||
                        Encoding.UTF8.GetByteCount(pass.ExactOptions) > 16_384 ||
                        !HardwareBuildSession.IsSha256(pass.OptionsSha256) ||
                        Sha256(pass.ExactOptions) != pass.OptionsSha256 ||
                        string.IsNullOrWhiteSpace(pass.ProfileId) ||
                        pass.ProfileId.Length > 128 || pass.ProfileId.Any(char.IsControl))
                        return s.Refuse(current, OrchestrationDiagnosticCodes.OptimizationRefused,
                            "The managed pass must declare exact options bytes, profile and matching SHA-256.");
                }

                CanonicalHwirSerializer canonicalizer = new CanonicalHwirSerializer();
                // A detached canonical snapshot is the only input to callbacks;
                // never pass the validator's potentially writable original HWIR.
                string originalDigest = canonicalizer.ComputeSha256(ir.Validated.Design);
                if (originalDigest != ir.Validated.CanonicalDigest)
                    return s.Refuse(current, OrchestrationDiagnosticCodes.OptimizationRefused,
                        "Validated HWIR digest was stale before optimization.");
                HwDesign detached = canonicalizer.Deserialize(canonicalizer.Serialize(ir.Validated))
                    with { Evidence = [] };
                string normalizedInputDigest = canonicalizer.ComputeSha256(detached);
                byte[] normalizedInputBytes = canonicalizer.Serialize(ir.Validated with
                {
                    Design = detached,
                    CanonicalDigest = normalizedInputDigest
                });
                HardwarePassJournalInputSnapshot inputSnapshot =
                    new HardwarePassJournalInputSnapshot(normalizedInputBytes);
                HardwarePassRunOptions runOptions = optimization.RunOptions with
                {
                    CaptureCanonicalJournal = true,
                    SemanticValidator = validator,
                    // A missing caller timeout must not mean unlimited CPU
                    // execution inside the production compilation pipeline.
                    WorkerTimeout = optimization.RunOptions.WorkerTimeout ??
                        TimeSpan.FromMinutes(2)
                };
                HardwarePassRunResult run = await new DeterministicHardwarePassExecutor()
                    .RunAsync(detached, requestedPasses, runOptions,
                        optimization.Cache, cancellationToken).ConfigureAwait(false);
                if (run.Journal is null ||
                    run.Journal.OriginalDesignCanonicalDigest != normalizedInputDigest ||
                    canonicalizer.ComputeSha256(detached) != normalizedInputDigest ||
                    canonicalizer.ComputeSha256(ir.Validated.Design) != originalDigest)
                    return s.Refuse(current, OrchestrationDiagnosticCodes.OptimizationRefused,
                        "Pass journal disagrees with the original frozen HWIR.");

                HwValidationResult? post = await _frontendStages.ValidateAsync(
                    run.CandidateDesign, cancellationToken).ConfigureAwait(false);
                if (post is null || !post.Accepted || post.Validated is null ||
                    post.Diagnostics is null || post.Diagnostics.Any(d =>
                        d.Severity == HwDiagnosticSeverity.Error) ||
                    post.Validated.CanonicalDigest != run.Journal.PostDesignCanonicalDigest ||
                    canonicalizer.ComputeSha256(post.Validated.Design) !=
                        run.Journal.PostDesignCanonicalDigest ||
                    canonicalizer.ComputeSha256(run.CandidateDesign) !=
                        run.Journal.PostDesignCanonicalDigest)
                    return s.Refuse(current, OrchestrationDiagnosticCodes.OptimizationRefused,
                        "Post-pass HWIR failed independent semantic revalidation and canonical hashing.");
                cancellationToken.ThrowIfCancellationRequested();
                // Retain a codec-owned copy before downstream backend callbacks.
                // The executor's record collections can otherwise be mutable.
                byte[] journalBytes = HardwarePassJournalCodec.Serialize(run.Journal, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                HardwarePassExecutionJournal frozenJournal = HardwarePassJournalCodec.Deserialize(journalBytes, cancellationToken);
                cancellationToken.ThrowIfCancellationRequested();
                HardwarePassJournalCodec.RequireOriginal(frozenJournal, inputSnapshot.CopyCanonicalBytes());
                cancellationToken.ThrowIfCancellationRequested();
                HardwarePassJournalCodec.RequireCandidate(frozenJournal, post.Validated.Design);
                cancellationToken.ThrowIfCancellationRequested();
                byte[] postBytes = canonicalizer.Serialize(post.Validated with
                {
                    Design = post.Validated.Design with { Evidence = [] },
                    CanonicalDigest = frozenJournal.PostDesignCanonicalDigest
                });
                cancellationToken.ThrowIfCancellationRequested();
                inputSnapshot = new HardwarePassJournalInputSnapshot(inputSnapshot.CopyCanonicalBytes(),
                    postBytes, HardwarePassJournalCodec.Serialize(frozenJournal, cancellationToken));
                s.PassJournal = frozenJournal;
                s.PassJournalInputSnapshot = inputSnapshot;
                emissionDesign = post.Validated;
                s.Design = emissionDesign;

                // There is no independent pass-equivalence receipt type at this
                // seam. Even a semantically valid arithmetic rewrite remains a
                // research candidate, not accepted RTL, until one is added.
                if (acceptedPath && run.Journal.OriginalDesignCanonicalDigest !=
                    run.Journal.PostDesignCanonicalDigest)
                    return s.Refuse(current, OrchestrationDiagnosticCodes.OptimizationUnproven,
                        "HWIR bytes changed without an independently authorized pass-equivalence receipt.");

                HardwareExternalOptimizationStep? external = optimization.ExternalCandidate;
                if (external is not null)
                {
                    if (external.Executor is null || external.Sources is null ||
                        external.Pin is null)
                        return s.Refuse(current, OrchestrationDiagnosticCodes.OptimizationRefused,
                            "EXT16 source gate, profile pin and candidate executor are required.");
                    ExternalOptimizationRun observed = await external.Executor.RunAsync(
                        emissionDesign.Design, external.Sources, external.Pin,
                        external.EmptyWorkspace, external.Timeout, cancellationToken)
                        .ConfigureAwait(false);
                    if (canonicalizer.ComputeSha256(observed.PassRun.CandidateDesign) !=
                        canonicalizer.ComputeSha256(emissionDesign.Design with { Evidence = [] }))
                        return s.Refuse(current, OrchestrationDiagnosticCodes.OptimizationRefused,
                            "EXT16 candidate side channel changed typed HWIR.");
                    s.ExternalCandidates = observed.Candidates.ToArray();
                }
                s.Complete(current,
                    HardwarePassJournalCodec.CompletedStageMessage(frozenJournal));
            }

            current = CompilationStage.RtlEmission;
            HardwareBackendResult? emitted = await backend.EmitAsync(emissionDesign, request.BackendOptions,
                cancellationToken).ConfigureAwait(false);
            if (emitted is null)
                return s.Refuse(current, OrchestrationDiagnosticCodes.RtlRefused,
                    "Backend returned no candidate.");
            s.AddDiagnostics(emitted.Diagnostics);
            // Freeze FIRST, then validate the exact snapshot. Otherwise a backend
            // could change a mutable List between successful validation and copy.
            ReadOnlyCollection<RtlSourceFile> frozenFiles = Array.AsReadOnly(emitted.Files?.ToArray() ?? []);
            if (!emitted.Accepted || s.HasError || !ValidRtlFiles(frozenFiles))
                return s.Refuse(current, OrchestrationDiagnosticCodes.RtlRefused,
                    "Backend refused, or RTL is missing, empty, unsafe or hash-mismatched.");
            if (acceptedPath && !MatchesWorkspace(request.Session!, frozenFiles))
                return s.Refuse(current, OrchestrationDiagnosticCodes.RtlRefused,
                    "RTL files are not immutable byte-identical artifacts in the isolated workspace.");
            s.Rtl = emitted with { Files = frozenFiles };
            s.Complete(current, "Candidate RTL emitted and hashes checked; not independent proof.");

            if (!acceptedPath)
                return s;

            current = CompilationStage.IndependentVerification;
            VerificationLadderResult? verification = await ladder.RunAsync(request.Binding, emissionDesign,
                request.Session!.WorkspaceRoot, cancellationToken).ConfigureAwait(false);
            if (verification is null)
                return s.Refuse(current, OrchestrationDiagnosticCodes.VerificationRefused,
                    "Independent ladder returned no result.");
            // Freeze the provider's mutable evidence list before validating and gating.
            VerificationLadderResult frozenVerification = verification with
            {
                Evidence = Array.AsReadOnly(verification.Evidence?.ToArray() ?? []),
                Diagnostics = Array.AsReadOnly(verification.Diagnostics?.ToArray() ?? [])
            };
            s.Verification = frozenVerification;
            s.AddDiagnostics(frozenVerification.Diagnostics);
            if (!ValidateLadder(request, emissionDesign, frozenFiles, frozenVerification) ||
                !MatchesWorkspace(request.Session!, frozenFiles))
                return s.Refuse(current, OrchestrationDiagnosticCodes.VerificationRefused,
                    "Mandatory evidence or post-verification RTL snapshot is absent or stale.");
            s.Complete(current, "Mandatory independent ladder evidence linked to exact source/HWIR/RTL/toolchain.");

            current = CompilationStage.EvidencePromotion;
            if (!TryRequirements(request.Binding, out HashSet<VerificationStage>? required))
                return s.Refuse(current, OrchestrationDiagnosticCodes.UnsupportedPolicy,
                    "Required evidence policy changed before promotion.");
            cancellationToken.ThrowIfCancellationRequested();
            // Optional NotRun P06 records must never be promoted as evidence.
            HwEvidenceReference[] references = frozenVerification.Evidence.Where(e => required.Contains(e.Stage))
                .Select(e => new HwEvidenceReference(
                    e.EvidenceId, e.ArtifactDigest!, ProofLevel(e.Stage),
                    e.SourceDigest, e.HwirDigest, e.RtlDigest, e.ToolchainDigest)).ToArray();
            HwAdmissionVerdict verdict = evidenceGate.Evaluate(request.Binding, request.BindingLock!, references);
            cancellationToken.ThrowIfCancellationRequested();
            if (verdict != HwAdmissionVerdict.Admitted ||
                !MatchesWorkspace(request.Session!, frozenFiles) ||
                !StillPinned(request, resolved))
                return s.Refuse(current, OrchestrationDiagnosticCodes.EvidenceRefused,
                    "Independent gate refused, or RTL/lock/target changed during evidence promotion.");
            cancellationToken.ThrowIfCancellationRequested();
            s.Complete(current, "Independent evidence authority admitted the complete pinned chain.");
            s.Promoted = true;
            return s;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (HardwarePassExecutionException ex)
        {
            return s.Refuse(current, OrchestrationDiagnosticCodes.OptimizationRefused,
                "Existing P09/EXT16 executor refused: " + ex.Code + "; no candidate promotion.");
        }
        catch (HwCanonicalException)
        {
            return s.Refuse(current, OrchestrationDiagnosticCodes.OptimizationRefused,
                "Canonical HWIR boundary refused optimization; no candidate promotion.");
        }
        catch (OperationCanceledException)
        {
            return s.Refuse(current, OrchestrationDiagnosticCodes.ToolTimeout,
                "Stage timed out or canceled without caller cancellation; no promotion.");
        }
        catch (Exception ex)
        {
            return s.Refuse(current, OrchestrationDiagnosticCodes.StageException,
                $"Stage failed closed ({ex.GetType().Name}); no promotion.");
        }
    }

    private static bool SameClosure(HwSourceClosure x, HwSourceClosure y)
    {
        return HardwareBuildSession.IsSha256(x.PrimaryAssemblyDigest) &&
            x.PrimaryAssemblyDigest == y.PrimaryAssemblyDigest &&
            SameDigests(x.BodyReferenceDigests, y.BodyReferenceDigests) &&
            SameDigests(x.MetadataOnlyReferenceDigests, y.MetadataOnlyReferenceDigests);
    }

    private static bool SameDigests(IReadOnlyList<string>? x, IReadOnlyList<string>? y) =>
        x is not null && y is not null &&
        x.All(HardwareBuildSession.IsSha256) &&
        y.All(HardwareBuildSession.IsSha256) &&
        x.Distinct(StringComparer.Ordinal).Count() == x.Count &&
        y.Distinct(StringComparer.Ordinal).Count() == y.Count &&
        x.Order(StringComparer.Ordinal).SequenceEqual(y.Order(StringComparer.Ordinal));

    private static bool MatchesSource(HardwareBindingSource s, HwSourceSymbolIdentity actual) =>
        s.Repository == actual.Repository && s.Commit == actual.Commit &&
        s.Path == actual.Path && s.Assembly == actual.Assembly &&
        s.Type == actual.DeclaringType && s.Member == actual.Member &&
        s.MemberKind == actual.MemberKind && s.ReturnType == actual.ReturnType &&
        s.GenericArity == actual.GenericArity &&
        s.ParameterTypes is not null && actual.ParameterTypes is not null &&
        s.ParameterTypes.SequenceEqual(actual.ParameterTypes, StringComparer.Ordinal) &&
        HardwareBuildSession.IsSha256(actual.SourceDigest) &&
        HardwareBuildSession.IsSha256(actual.SymbolDigest) &&
        s.SourceDigest == actual.SourceDigest && s.SymbolDigest == actual.SymbolDigest;

    private static bool ValidRtlFiles(IReadOnlyList<RtlSourceFile>? files)
    {
        if (files is null || files.Count is 0 or > 128)
            return false;
        HashSet<string> paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (RtlSourceFile? file in files)
        {
            if (file is null || string.IsNullOrWhiteSpace(file.Path) ||
                Path.IsPathRooted(file.Path) ||
                file.Path.Contains('\\') || file.Path.Contains(':') ||
                file.Path.Any(char.IsControl) ||
                file.Path.Split('/').Any(part => part is "" or "." or "..") ||
                !file.Path.EndsWith(".sv", StringComparison.Ordinal) ||
                !paths.Add(file.Path) ||
                string.IsNullOrWhiteSpace(file.Content) ||
                Encoding.UTF8.GetByteCount(file.Content) > 10_000_000 ||
                !HardwareBuildSession.IsSha256(file.Sha256) ||
                Sha256(file.Content) != file.Sha256)
                return false;
        }
        return true;
    }

    private static bool MatchesWorkspace(HardwareBuildSession session,
        IReadOnlyList<RtlSourceFile> files)
    {
        string root = Path.GetFullPath(session.WorkspaceRoot);
        foreach (RtlSourceFile file in files)
        {
            string absolute = Path.GetFullPath(Path.Combine(root, file.Path));
            if (!absolute.StartsWith(Path.TrimEndingDirectorySeparator(root) +
                Path.DirectorySeparatorChar, StringComparison.Ordinal) ||
                !File.Exists(absolute) ||
                new FileInfo(absolute).Length > 10_000_000)
                return false;
            for (DirectoryInfo? parent = new FileInfo(absolute).Directory;
                parent is not null && parent.FullName != root; parent = parent.Parent)
                if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                    return false;
            if ((File.GetAttributes(absolute) & FileAttributes.ReparsePoint) != 0 ||
                !File.ReadAllBytes(absolute).AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(file.Content)))
                return false;
        }
        return true;
    }

    // P06 requires this complete scalar ladder. The legacy P02 labels need
    // a separate qualified adapter; unknown labels remain fail-closed here.
    private static readonly VerificationStage[] MandatoryScalarStages =
    [
        VerificationStage.SourceIdentity,
        VerificationStage.HardwareAdmission,
        VerificationStage.CanonicalHwir,
        VerificationStage.GoldenVectors,
        VerificationStage.RtlSimulation,
        VerificationStage.BoundedFormal,
        VerificationStage.RtlEquivalence
    ];

    private static bool StillPinned(HardwareCompilationRequest request,
        BindingResolutionResult resolved)
    {
        try
        {
            if (request.Binding.Status != HwBindingStatus.Verified ||
                request.Manifest is null || request.BindingLock is null ||
                request.Session is null || request.Source is null ||
                request.Source.Toolchain != request.Session.Toolchain ||
                request.Source.SourceInputsDigest != request.Session.SourceInputsDigest ||
                request.Session.BindingsLockDigest !=
                    HardwareBindingLockCodec.Sha256(request.BindingLock) ||
                request.Session.HardwareTargetDigest != request.BindingLock.TargetDigest ||
                request.Target.ToolchainDigest != request.BindingLock.ToolchainDigest ||
                request.Target.Name != request.Binding.Policy.Target ||
                request.BackendOptions.TargetFamily != request.Target.Family)
                return false;
            request.Session.Validate();
            HardwareBindingLockCodec.RequireCurrent(request.BindingLock,
                request.Manifest, [resolved], request.Target);
            return true;
        }
        catch (Exception ex) when (ex is HardwareBindingLockException or
            HardwareManifestException or InvalidOperationException)
        {
            return false;
        }
    }

    private static bool TryRequirements(HardwareBindingEntry binding,
        out HashSet<VerificationStage> required)
    {
        required = new HashSet<VerificationStage>();
        if (binding.Policy.RequiredLadder is null)
            return false;
        foreach (string? name in binding.Policy.RequiredLadder)
        {
            string normalized = new string((name ?? "").Where(char.IsLetterOrDigit).ToArray());
            if (!Enum.TryParse<VerificationStage>(normalized, ignoreCase: true, out VerificationStage stage) ||
                !Enum.IsDefined(stage) || !required.Add(stage) ||
                string.IsNullOrWhiteSpace(name) || char.IsDigit(name.Trim()[0]))
                return false;
        }
        return required.IsSupersetOf(MandatoryScalarStages);
    }

    /// <summary>Canonical digest of emitted RTL file identities, not a proof digest.</summary>
    public static string ComputeRtlSetDigest(IReadOnlyList<RtlSourceFile> files)
    {
        if (!ValidRtlFiles(files))
            throw new ArgumentException("Invalid candidate RTL file set.", nameof(files));
        // P06 ImmutableVerificationEvidence.HashFiles uses ordinal-sorted
        // relativePath NUL sha256 LF records, with no additional prefix.
        string manifest = string.Concat(files.OrderBy(x => x.Path, StringComparer.Ordinal)
            .Select(x => x.Path + "\0" + x.Sha256 + "\n"));
        return Sha256(manifest);
    }

    private static string Sha256(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();

    private static bool ValidateLadder(HardwareCompilationRequest request,
        HwValidatedDesign design, IReadOnlyList<RtlSourceFile> files,
        VerificationLadderResult result)
    {
        if (!TryRequirements(request.Binding, out HashSet<VerificationStage>? required) ||
            result.RequiredStages is null ||
            result.RequiredStages.Distinct().Count() != result.RequiredStages.Count ||
            result.RequiredStages.Any(stage => !Enum.IsDefined(stage)) ||
            !required.IsSubsetOf(result.RequiredStages.ToHashSet()) ||
            result.BindingId != request.Binding.BindingId ||
            result.Disposition != VerificationDisposition.Passed ||
            result.Evidence is null ||
            result.Evidence.Count != Enum.GetValues<VerificationStage>().Length ||
            result.Diagnostics is null ||
            result.Diagnostics.Any(d => d.Severity == HwDiagnosticSeverity.Error))
            return false;

        HashSet<VerificationStage> seen = new HashSet<VerificationStage>();
        HashSet<VerificationStage> passed = new HashSet<VerificationStage>();
        string rtlDigest = ComputeRtlSetDigest(files);
        string lockDigest = request.Session!.BindingsLockDigest;
        string targetDigest = request.BindingLock!.TargetDigest;

        foreach (VerificationEvidence? e in result.Evidence)
        {
            // P06 returns every stage, including optional NotRun entries. All
            // entries are content-addressed and share the same pinned provenance.
            if (e is null || !Enum.IsDefined(e.Stage) || !seen.Add(e.Stage) ||
                !ImmutableVerificationEvidence.IsAuthenticId(e) ||
                e.SourceDigest != request.Binding.Source.SourceDigest ||
                e.HwirDigest != design.CanonicalDigest ||
                e.RtlDigest != rtlDigest ||
                e.ToolchainDigest != request.BindingLock.ToolchainDigest ||
                e.TargetDigest != targetDigest ||
                e.LockDigest != lockDigest)
                return false;

            if (e.Disposition != VerificationDisposition.Passed)
            {
                // Optional NotRun/Blocked is not proof; a mandatory stage must
                // always pass. An optional Failed contradicts the overall Passed.
                if (required.Contains(e.Stage) ||
                    e.Disposition is not (VerificationDisposition.NotRun or
                        VerificationDisposition.Blocked))
                    return false;
                continue;
            }

            if (!HardwareBuildSession.IsSha256(e.ArtifactDigest) ||
                !string.IsNullOrEmpty(e.FailureReason))
                return false;
            passed.Add(e.Stage);

            // P06 GoldenVectors uses an independent oracle but has no CLI
            // command. Proof/simulation/synthesis tools must have binary pins,
            // immutable output SHA-256, version and successful external exit.
            if (e.Stage is VerificationStage.RtlSimulation or
                VerificationStage.BoundedFormal or VerificationStage.RtlEquivalence or
                VerificationStage.Synthesis or VerificationStage.TimingAndArea)
            {
                if (string.IsNullOrWhiteSpace(e.CommandLine) || e.ExitCode != 0 ||
                    !HardwareBuildSession.IsSha256(e.ToolBinarySha256) ||
                    !HardwareBuildSession.IsSha256(e.OutputSha256) ||
                    string.IsNullOrWhiteSpace(e.ToolVersion))
                    return false;
            }
            // A self-reported tool verdict, or a caller-recomputed EvidenceId hash,
            // cannot replace independently issued oracle/formal/EQY receipts.
            if (e.Stage is VerificationStage.BoundedFormal or VerificationStage.RtlEquivalence)
            {
                if (string.IsNullOrWhiteSpace(e.AuthorityId) ||
                    !HardwareBuildSession.IsSha256(e.AuthorityEvidenceSha256))
                    return false;
            }
            if (e.Stage == VerificationStage.GoldenVectors &&
                (!HardwareBuildSession.IsSha256(e.OracleSourceDigest) ||
                 !HardwareBuildSession.IsSha256(e.InputSha256) ||
                 string.IsNullOrWhiteSpace(e.OracleAuthorityId) ||
                 !HardwareBuildSession.IsSha256(e.OracleAuthorityEvidenceSha256)))
                return false;
        }
        return seen.Count == Enum.GetValues<VerificationStage>().Length &&
            required.IsSubsetOf(passed);
    }

    private static HwProofLevel ProofLevel(VerificationStage stage) => stage switch
    {
        VerificationStage.CycleEquivalence => HwProofLevel.CycleAccurate,
        VerificationStage.RetireTraceEquivalence => HwProofLevel.Architectural,
        VerificationStage.SourceIdentity or VerificationStage.HardwareAdmission or
            VerificationStage.CanonicalHwir => HwProofLevel.SyntaxOnly,
        _ => HwProofLevel.Functional
    };

    private sealed class State
    {
        public List<CompilationStageRecord> Stages { get; } =
            Enum.GetValues<CompilationStage>()
                .Select(x => new CompilationStageRecord(x,
                    CompilationStageStatus.NotRun, "Not run; no evidence.")).ToList();
        public List<HwDiagnostic> Diagnostics { get; } = [];
        public HardwareBackendResult? Rtl { get; set; }
        public VerificationLadderResult? Verification { get; set; }
        public HwValidatedDesign? Design { get; set; }
        public HardwarePassExecutionJournal? PassJournal { get; set; }
        public HardwarePassJournalInputSnapshot? PassJournalInputSnapshot { get; set; }
        public IReadOnlyList<ExternalOptimizationCandidate>? ExternalCandidates { get; set; }
        public bool Promoted { get; set; }
        public bool HasError => Diagnostics.Any(d => d.Severity == HwDiagnosticSeverity.Error);

        public State Refuse(CompilationStage stage, string code, string message)
        {
            Stages[(int)stage] = new CompilationStageRecord(stage, CompilationStageStatus.Refused,
                $"{code}: {message}");
            Diagnostics.Add(new HwDiagnostic(code, HwDiagnosticSeverity.Error, message));
            Promoted = false;
            return this;
        }

        public void Complete(CompilationStage stage, string message) =>
            Stages[(int)stage] = new CompilationStageRecord(stage, CompilationStageStatus.Completed, message);

        public void AddDiagnostics(IReadOnlyList<HwDiagnostic>? entries)
        {
            if (entries is not null)
                Diagnostics.AddRange(entries);
        }
    }
}
