using System.Collections.Immutable;
using System.Text;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    /// <summary>Issue and retain a CPU comparison in the normal immutable compiler stage store.</summary>
    public static async Task<CpuWindowCheckpointHandle> CompareAndRetainScheduledCpuWindowPairAsync(
        CompilerStageStore store, BoundedRoslynHardwareFrontend frontend,
        HardwareBindingSource step, HardwareBindingSource processOp, HardwareBindingSource sta, HardwareBindingSource? nop,
        HwToolchainIdentity toolchain, string requestSha256, string snapshotSha256, Guid attemptId,
        ReadOnlyMemory<byte> initialImage, ImmutableArray<CpuWindowFrame> frames, string expectedTraceSha256,
        ImmutableArray<CpuWindowArtifact> artifacts, CpuWindowTarget target, string dedicatedHwirSha256,
        string sharedHwirSha256, CancellationToken token = default, HardwareBindingSource? cma = null)
    {
        ArgumentNullException.ThrowIfNull(store);
        token.ThrowIfCancellationRequested();
        if ((cma is not null) != (!frames.IsDefault && frames.Any(frame => frame?.IsCma() == true)))
            throw new VerificationRefusal("FG-CPU-WINDOW-CHECKPOINT", "CMA binding must match the retained opcode profile.");
        if (initialImage.Length != 65_536 || artifacts.IsDefault || artifacts.Length is < 2 or > 64 ||
            artifacts[0]?.StorePins is not { } entry || entry.SourceBytes.Length is < 1 or > 16 * 1024 * 1024)
            throw new VerificationRefusal("FG-CPU-WINDOW-CHECKPOINT", "Missing bounded CPU reader artifacts.");

        byte[] image = initialImage.ToArray();
        byte[] source = entry.SourceBytes.ToArray();
        long remaining = 36L * 1024 * 1024 - source.Length - image.Length;
        var frozen = ImmutableArray.CreateBuilder<CpuWindowArtifact>(artifacts.Length);
        var retained = ImmutableArray.CreateBuilder<CpuWindowRetainedFrame>(artifacts.Length);
        foreach (var artifact in artifacts)
        {
            token.ThrowIfCancellationRequested();
            if (artifact is null || artifact.CanonicalBir.IsDefaultOrEmpty ||
                artifact.CanonicalBir.Length > 16 * 1024 * 1024 ||
                artifact.StorePins is { } p && (p.EffectMapBytes.Length is < 1 or > 65_536 ||
                    !p.SourceBytes.Span.SequenceEqual(source)))
                throw new VerificationRefusal("FG-CPU-WINDOW-CHECKPOINT", "The captured BIR or source/map bytes exceed their bounds.");
            remaining -= artifact.CanonicalBir.Length + (artifact.StorePins?.EffectMapBytes.Length ?? 0);
            if (remaining < 0)
                throw new VerificationRefusal("FG-CPU-WINDOW-CHECKPOINT", "The captured artifacts exceed the checkpoint budget.");
            byte[] bir = artifact.CanonicalBir.ToArray();
            byte[]? map = artifact.StorePins?.EffectMapBytes.ToArray();
            var pins = artifact.StorePins is { } captured ?
                captured with { SourceBytes = source, EffectMapBytes = map! } : null;
            frozen.Add(new(ImmutableArray.CreateRange(bir), pins));
            retained.Add(new(bir, map));
        }

        var result = await CompareScheduledCpuWindowPairAsync(frontend, step, processOp, sta, nop,
            toolchain, requestSha256, snapshotSha256, attemptId, image, frames, expectedTraceSha256,
            frozen.MoveToImmutable(), target, dedicatedHwirSha256, sharedHwirSha256, token, cma).ConfigureAwait(false);
        var savedFrames = retained.MoveToImmutable();
        _ = BoundedRoslynHardwareFrontend.ReplayRetainedCpuWindowBir(result.DedicatedPlan, image, source,
            savedFrames.Select(frame => ImmutableArray.CreateRange(frame.CanonicalBir)).ToImmutableArray(),
            savedFrames.Select(frame => frame.EffectMap is { } map ? ImmutableArray.CreateRange(map)
                : ImmutableArray<byte>.Empty).ToImmutableArray(), expectedTraceSha256, token);
        var expected = new CpuWindowCheckpointPins(attemptId, requestSha256, snapshotSha256,
            result.DedicatedPlan.BindingSha256, expectedTraceSha256, frames[0].InitialImageSha256,
            new(result.Dedicated.Invocation, dedicatedHwirSha256, result.Dedicated.Profile.Candidate!.RtlSha256!),
            new(result.Shared.Invocation, sharedHwirSha256, result.Shared.Profile.Candidate!.RtlSha256!));
        return CpuWindowCheckpointStore.Retain(store, expected, result.Dedicated, result.Shared,
            result.DedicatedPlan, result.SharedPlan, image, source, savedFrames, token);
    }

    /// <summary>Reopen retained BIR and both issued HWIR candidates without source compilation.</summary>
    public static CpuWindowCheckpointSnapshot OpenScheduledCpuWindowCheckpoint(CompilerStageStore store,
        string manifestSha256, CpuWindowCheckpointPins expected, CancellationToken token = default)
        => OpenScheduledCpuWindowCheckpoint(store, manifestSha256, expected, out _, token);

    internal static CpuWindowCheckpointSnapshot OpenScheduledCpuWindowCheckpoint(CompilerStageStore store,
        string manifestSha256, CpuWindowCheckpointPins expected, out CompilerStageGraph graph, CancellationToken token)
    {
        var snapshot = CpuWindowCheckpointStore.OpenWithGraph(store, manifestSha256, expected, out graph, token);
        var trace = BoundedRoslynHardwareFrontend.ReplayRetainedCpuWindowBir(snapshot.Dedicated.Plan,
            snapshot.InitialImage.ToArray(), snapshot.StepSource.ToArray(),
            snapshot.Frames.Select(frame => frame.CanonicalBir).ToImmutableArray(),
            snapshot.Frames.Select(frame => frame.EffectMap).ToImmutableArray(), expected.ExpectationSha256, token);
        if (CpuWindowPlan.ExpectationDigest(expected.AttemptId, trace) !=
            CpuWindowPlan.ExpectationDigest(expected.AttemptId, snapshot.Observations))
            throw new VerificationRefusal("FG-CPU-WINDOW-CHECKPOINT", "Retained typed BIR differs from the reopened HWIR observations.");
        RequireCpuWindowNativeRtl(snapshot.Dedicated, "dedicated", token);
        RequireCpuWindowNativeRtl(snapshot.Shared, "shared", token);
        CpuWindowCheckpointStore.Recheck(store, manifestSha256, token);
        return snapshot;
    }

    private static void RequireCpuWindowNativeRtl(CpuWindowVariantSnapshot side, string role, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var design = new CanonicalHwirSerializer().Deserialize(side.Hwir.ToArray());
        var validation = new FailClosedHardwareIrValidator().Validate(design, token);
        if (!validation.Accepted || validation.Validated is not { } validated ||
            design.Modules is not [var module] || module.Contract is null || module.Name != "cw_cpu_window")
            throw Refuse();

        // Canonical HWIR sorts ports. Restore the native CPU window ABI used
        // by the Step materializer before comparing its emitted bytes.
        string[] names = ["clk", "reset", "enable", "start", "response_valid", "read_data",
            "opcode", "ordinal", "gap", "phase", "fault", "low", "high", "request", "write",
            "write_data", "address", "pc", "next_pc", "cycles", "retired"];
        if (side.Plan.CmaComplement is not null)
            names = [.. names, "next_accumulator", "accumulator"];
        var byName = module.Ports.ToDictionary(port => port.Name, StringComparer.Ordinal);
        if (byName.Count != names.Length || names.Any(name => !byName.ContainsKey(name)))
            throw Refuse();
        var ordered = names.Select(name => byName[name]).ToArray();
        var restored = module with { Ports = ordered, Contract = module.Contract with { Ports = ordered } };
        string rtl = new ClockedRegisterSystemVerilogEmitter().Emit(validated with { Design = design with { Modules = [restored] } });
        token.ThrowIfCancellationRequested();
        // The producer uses AppendLine. A checkpoint may have been issued on
        // Windows or Linux, and its original byte digest stays pinned.
        var retained = side.Rtl.AsSpan();
        if (!retained.SequenceEqual(Encoding.UTF8.GetBytes(rtl)) &&
            !retained.SequenceEqual(Encoding.UTF8.GetBytes(rtl.ReplaceLineEndings(OperatingSystem.IsWindows() ? "\n" : "\r\n"))))
            throw Refuse();

        VerificationRefusal Refuse() =>
            new("FG-CPU-WINDOW-CHECKPOINT", $"Retained {role} native RTL differs from the reopened HWIR and CPU window ABI.");
    }

    /// <summary>Compare two issued scheduled controllers lowered from one admitted CPU window.</summary>
    public static async Task<(CompilationResult<ClockedCompilationOutcome> Dedicated,
        CompilationResult<ClockedCompilationOutcome> Shared, CpuWindowPlan DedicatedPlan,
        CpuWindowPlan SharedPlan, ImmutableArray<CpuWindowFrame> Observations)>
        CompareScheduledCpuWindowPairAsync(BoundedRoslynHardwareFrontend frontend,
        HardwareBindingSource step, HardwareBindingSource processOp, HardwareBindingSource sta, HardwareBindingSource? nop,
        HwToolchainIdentity toolchain, string requestSha256, string snapshotSha256, Guid attemptId,
        ReadOnlyMemory<byte> initialImage, ImmutableArray<CpuWindowFrame> frames, string expectedTraceSha256,
        ImmutableArray<CpuWindowArtifact> artifacts, CpuWindowTarget target, string dedicatedHwirSha256,
        string sharedHwirSha256, CancellationToken token = default, HardwareBindingSource? cma = null)
    {
        token.ThrowIfCancellationRequested();
        if (frontend is null || initialImage.Length != 65_536 ||
            dedicatedHwirSha256 == sharedHwirSha256 ||
            new[] { dedicatedHwirSha256, sharedHwirSha256 }.Any(d =>
                d is not { Length: 64 } || !d.All(char.IsAsciiHexDigitLower)) ||
            CpuWindowPlan.ExpectationDigest(attemptId, frames) != expectedTraceSha256)
            throw new VerificationRefusal("FG-CPU-WINDOW-PAIR", "A pinned CPU window and distinct candidate digests are required.");

        byte[] image = initialImage.ToArray();
        var first = frontend.ExtractPinnedCpuWindowPair(attemptId, step, processOp, sta, nop,
            image, frames, expectedTraceSha256, artifacts, target, toolchain,
            out var firstPlan, out var second, out var secondPlan, token, cma);
        if (!first.Accepted || firstPlan is null || second is not { Accepted: true } || secondPlan is null ||
            firstPlan.BindingSha256 != secondPlan.BindingSha256)
            throw new VerificationRefusal("FG-CPU-WINDOW-PAIR", first.Diagnostics.FirstOrDefault()?.Message ??
                "Both scheduled candidates must derive from the same admitted window.");

        using var work = new BoundedManagedWorkScheduler(1);
        var compiler = new HardwareCompiler(requestSha256, snapshotSha256, frontend, work,
            new ClockedRegisterSystemVerilogEmitter().Emit);
        async Task<(CompilationResult<ClockedCompilationOutcome> Result, ImmutableArray<CpuWindowFrame> Trace)> Issue(
            HwValidationResult input, CpuWindowPlan plan, string pin)
        {
            var result = await compiler.CompileAsync(new ClockedCompilationRequest(input, EmitCandidateRtl: true),
                token).ConfigureAwait(false);
            if (result.Profile.Candidate?.RtlSha256 is null || result.HwirSha256 != pin)
                throw new VerificationRefusal("FG-CPU-WINDOW-PAIR-HWIR", result.Diagnostics.FirstOrDefault()?.Message ??
                    "The issued scheduled candidate must match its independent HWIR pin and carry RTL.");
            try
            {
                var graph = result.OpenStateEvaluator(result.Invocation, requestSha256, snapshotSha256, pin, token);
                var trace = CpuWindowBusReplay.Observe(graph, plan, image, token);
                if (CpuWindowPlan.ExpectationDigest(attemptId, trace) != expectedTraceSha256)
                    throw new VerificationRefusal("FG-CPU-WINDOW-PAIR-TRACE", "A scheduled candidate differs from the independent expectation.");
                return (result, trace);
            }
            catch (InvalidDataException ex)
            {
                throw new VerificationRefusal("FG-CPU-WINDOW-PAIR-ISSUE", ex.Message);
            }
        }

        var dedicated = await Issue(first, firstPlan, dedicatedHwirSha256).ConfigureAwait(false);
        var shared = await Issue(second, secondPlan, sharedHwirSha256).ConfigureAwait(false);
        return (dedicated.Result, shared.Result, firstPlan, secondPlan, dedicated.Trace);
    }

    /// <summary>One issued Step controller and two independent packed lowerings for the full retirement stream.</summary>
    public static async Task<(CompilationResult<ClockedCompilationOutcome> Step,
        CompilationResult<ClockedCompilationOutcome> Combined, CompilationResult<ClockedCompilationOutcome> Shared,
        CpuWindowPlan Plan, ImmutableArray<CpuWindowFrame> Observations,
        ImmutableArray<ClockedWindowRetirement> CombinedTrace, ImmutableArray<ClockedWindowRetirement> SharedTrace)>
        CompareWholeCpuWindowAsync(BoundedRoslynHardwareFrontend frontend, CSharpHlsPackedTransitionV1 transition,
        HardwareBindingSource step, HardwareBindingSource processOp, HardwareBindingSource sta, HardwareBindingSource? nop,
        HwToolchainIdentity toolchain, string requestSha256, string snapshotSha256, Guid attemptId,
        ReadOnlyMemory<byte> initialImage, ImmutableArray<CpuWindowFrame> frames, string expectedTraceSha256,
        ImmutableArray<CpuWindowArtifact> artifacts, CpuWindowTarget target,
        ImmutableArray<ClockedStaReplayInputs> calendars, string stepHwirSha256, string sharedHwirSha256,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (frontend is null || transition?.RegisterControls is null || transition.Selection is null ||
            transition.ReturnPort is not null || step is null || initialImage.Length != 65_536 ||
            calendars.IsDefaultOrEmpty || frames.IsDefaultOrEmpty || calendars.Length != frames.Length ||
            calendars[0] is not { } entry || entry.AttemptId != attemptId ||
            transition.Selection.SourceSha256 != entry.TickSourceSha256 ||
            stepHwirSha256 == entry.HwirSha256 || sharedHwirSha256 == entry.HwirSha256 || stepHwirSha256 == sharedHwirSha256 ||
            new[] { stepHwirSha256, sharedHwirSha256, entry.HwirSha256 }.Any(d =>
                d is not { Length: 64 } || !d.All(char.IsAsciiHexDigitLower)) ||
            CpuWindowPlan.ExpectationDigest(attemptId, frames) != expectedTraceSha256)
            throw new VerificationRefusal("FG-CPU-WINDOW", "One approved trace, all reader artifacts and distinct issued graph pins are required.");

        byte[] image = initialImage.ToArray();
        var reference = frontend.ExtractPinnedCpuWindow(attemptId, step, processOp, sta, nop,
            image, frames, expectedTraceSha256, artifacts, target, toolchain, out var plan, token);
        if (!reference.Accepted || plan is null)
            throw new VerificationRefusal("FG-CPU-WINDOW-BIR", reference.Diagnostics.FirstOrDefault()?.Message ??
                "The versioned Step program was refused.");

        var clock = new HwSequentialClockIntent(transition.ModuleName, transition.ClockPort, HwClockEdge.Rising,
            new(transition.ResetPort, HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, transition.ResetBits ?? string.Empty),
            transition.EnablePort, null);
        var combined = frontend.ExtractPackedClockedPair(transition.Selection, transition.OutputPorts,
            transition.SemanticId, clock, toolchain, step.Repository, step.Commit, transition.RegisterControls,
            out _, out var shared, token);
        if (!combined.Accepted || shared is not { Accepted: true })
            throw new VerificationRefusal("FG-CPU-WINDOW-LOWERING", combined.Diagnostics.FirstOrDefault()?.Message ??
                "Expected two separately lowered packed designs.");

        using var work = new BoundedManagedWorkScheduler(1);
        var compiler = new HardwareCompiler(requestSha256, snapshotSha256, frontend, work,
            new ClockedRegisterSystemVerilogEmitter().Emit);
        async Task<(CompilationResult<ClockedCompilationOutcome> Result, ClockedStateEvaluator Graph)> Issue(
            HwValidationResult input, string pin)
        {
            var result = await compiler.CompileAsync(new ClockedCompilationRequest(input, EmitCandidateRtl: true),
                token).ConfigureAwait(false);
            if (result.Profile.Candidate?.RtlSha256 is null || result.HwirSha256 != pin)
                throw new VerificationRefusal("FG-CPU-WINDOW-HWIR", result.Diagnostics.FirstOrDefault()?.Message ??
                    "The issued design must match the independent HWIR pin and carry candidate RTL.");
            try
            {
                return (result, result.OpenStateEvaluator(result.Invocation, requestSha256, snapshotSha256, pin, token));
            }
            catch (InvalidDataException ex)
            {
                throw new VerificationRefusal("FG-CPU-WINDOW-ISSUE", ex.Message);
            }
        }

        var bus = await Issue(reference, stepHwirSha256).ConfigureAwait(false);
        var observed = CpuWindowBusReplay.Observe(bus.Graph, plan, image, token);
        var a = await Issue(combined, entry.HwirSha256).ConfigureAwait(false);
        var b = await Issue(shared, sharedHwirSha256).ConfigureAwait(false);
        var first = ClockedCpuWindowReplay.Observe(a.Graph, calendars, plan, image, token);
        var second = ClockedCpuWindowReplay.Observe(b.Graph,
            calendars.Select(c => c with { HwirSha256 = sharedHwirSha256 }).ToImmutableArray(), plan, image, token);
        if (CpuWindowPlan.ExpectationDigest(attemptId, observed) != expectedTraceSha256 ||
            first.Length != observed.Length || second.Length != observed.Length)
            throw new VerificationRefusal("FG-CPU-WINDOW-TRACE", "Architectural retirement count or the approved stream digest differs.");

        for (int i = 0; i < first.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var left = first[i];
            var right = second[i];
            if (left.Ordinal != i || right.Ordinal != i || left.EnabledEdges != right.EnabledEdges ||
                !left.Bus.SequenceEqual(right.Bus) || left.FinalState.Count != right.FinalState.Count ||
                left.FinalState.Any(p => !right.FinalState.TryGetValue(p.Key, out ulong value) || p.Value != value))
                throw new VerificationRefusal("FG-CPU-WINDOW-DIVERGENCE", $"Packed bus timing or CPU state differs at retirement {i}.");

            // Whole Tick and the scheduled Step share architectural ordering, not an edge calendar.
            var effects = left.Bus.Where(sample => sample.Accepted).ToArray();
            var observation = observed[i];
            if (effects.Length != observation.Reads.Length + (observation.Write is null ? 0 : 1) ||
                observation.Reads.Where((read, n) => effects[n].Write || effects[n].Fetch != (n == 0) ||
                    effects[n].Address != read.Address || effects[n].Data != read.Value).Any() ||
                observation.Write is { } write && (!effects[^1].Write || effects[^1].Address != write.Address ||
                    effects[^1].Data != write.Value))
                throw new VerificationRefusal("FG-CPU-WINDOW-EFFECTS", $"Accepted Step and Tick effects diverge at retirement {i}.");
        }
        return (bus.Result, a.Result, b.Result, plan, observed, first, second);
    }
}
