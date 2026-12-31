using System.Collections.Immutable;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Orchestration;

/// <summary>Retain and reopen a complete diagnostic CPU pair through the immutable compiler stage store.</summary>
public static class CpuWindowCheckpointStore
{
    /// <summary>Retain exact compiler-issued graphs only after the pair has passed its bounded reader.</summary>
    public static CpuWindowCheckpointHandle Retain(CompilerStageStore store, CpuWindowCheckpointPins pins,
        CompilationResult<ClockedCompilationOutcome> dedicated, CompilationResult<ClockedCompilationOutcome> shared,
        CpuWindowPlan dedicatedPlan, CpuWindowPlan sharedPlan, ReadOnlyMemory<byte> initialImage,
        ReadOnlyMemory<byte> stepSource, ImmutableArray<CpuWindowRetainedFrame> frames,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(pins);
        ArgumentNullException.ThrowIfNull(dedicated);
        ArgumentNullException.ThrowIfNull(shared);
        ArgumentNullException.ThrowIfNull(dedicatedPlan);
        ArgumentNullException.ThrowIfNull(sharedPlan);
        token.ThrowIfCancellationRequested();
        if (initialImage.Length != 65_536 || stepSource.Length is < 1 or > 16 * 1024 * 1024 ||
            frames.IsDefault || frames.Length is < 2 or > 64)
            throw new InvalidDataException("A CPU checkpoint requires one bounded capture and its retirement artifacts.");

        CpuWindowRetainedVariant Capture(CompilationResult<ClockedCompilationOutcome> result,
            CpuWindowPlan plan, CpuWindowVariantPins side)
        {
            if (side is null || result.Invocation != side.Invocation || result.HwirSha256 != side.HwirSha256)
                throw new InvalidDataException("Candidate differs from the intended issued run.");
            var (candidate, design) = result.OpenClockedPublication(pins.RequestSha256, pins.SnapshotSha256);
            if (candidate.RtlSha256 != side.RtlSha256 || candidate.CopyRtl() is not { Length: > 0 } rtl ||
                design.Design.Modules.Single().Contract?.SemanticId != plan.SemanticId)
                throw new InvalidDataException("The selected run lacks its pinned RTL or planned HWIR.");
            return new(plan, candidate.CopyHwir(), rtl);
        }

        // Encode into private bytes and immediately decode. Caller-owned arrays and
        // nested read-only interfaces must not remain mutable across replay and retention.
        var checkpoint = new CpuWindowCheckpoint(pins, initialImage.ToArray(), stepSource.ToArray(), frames,
            Capture(dedicated, dedicatedPlan, pins.Dedicated), Capture(shared, sharedPlan, pins.Shared));
        var payload = CpuWindowCheckpointCodec.Encode(checkpoint, token);
        var frozen = CpuWindowCheckpointCodec.Decode(payload, token);
        var (replayed, _, _) = CpuWindowCheckpointReader.Replay(frozen, pins, token);
        var graph = BuildGraph(replayed, token);

        token.ThrowIfCancellationRequested();
        RenewIfRequired(store, token);
        string manifest = store.Retain(graph, payload, token);
        // Retain already checks content identity and, for Host-owned storage,
        // authoritative read-back. Reopen exact bytes before returning the address.
        var retained = store.Open(manifest, token);
        RequireGraph(retained.Graph, graph);
        if (!retained.Payload.AsSpan().SequenceEqual(payload))
            throw new InvalidDataException("Retained CPU pair differs from the verified payload.");
        Recheck(store, manifest, token);
        return new(manifest, pins);
    }

    /// <summary>Reopen a stored pair with independent pins; replay HWIR without recompiling the source.</summary>
    public static CpuWindowCheckpointSnapshot Open(CompilerStageStore store, string manifestSha256,
        CpuWindowCheckpointPins expected, CancellationToken token = default)
        => OpenWithGraph(store, manifestSha256, expected, out _, token);

    /// <summary>Return the exact stage graph validated against the replayed pair.</summary>
    public static CpuWindowCheckpointSnapshot OpenWithGraph(CompilerStageStore store, string manifestSha256,
        CpuWindowCheckpointPins expected, out CompilerStageGraph graph, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(expected);
        token.ThrowIfCancellationRequested();
        RenewIfRequired(store, token);
        var retained = store.Open(manifestSha256, token);
        var checkpoint = CpuWindowCheckpointCodec.Decode(retained.Payload, token);
        var (replayed, observations, sharedObservations) = CpuWindowCheckpointReader.Replay(checkpoint, expected, token);
        RequireGraph(retained.Graph, BuildGraph(replayed, token));
        token.ThrowIfCancellationRequested();
        Recheck(store, manifestSha256, token);
        graph = retained.Graph;

        CpuWindowVariantSnapshot Snapshot(CpuWindowRetainedVariant side) =>
            new(side.Plan, ImmutableArray.CreateRange(side.Hwir), ImmutableArray.CreateRange(side.Rtl));
        return new(new(manifestSha256, expected), Snapshot(replayed.Dedicated), Snapshot(replayed.Shared),
            observations, ImmutableArray.CreateRange(replayed.InitialImage),
            ImmutableArray.CreateRange(replayed.StepSource),
            replayed.Frames.Select(frame => new CpuWindowRetainedFrameSnapshot(
                ImmutableArray.CreateRange(frame.CanonicalBir),
                frame.EffectMap is { } map ? ImmutableArray.CreateRange(map) : ImmutableArray<byte>.Empty)).ToImmutableArray())
        {
            SharedObservations = sharedObservations
        };
    }

    /// <summary>Recheck the content address and current retained lease after any downstream replay.</summary>
    public static void Recheck(CompilerStageStore store, string manifestSha256, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        RenewIfRequired(store, token);
        store.RecheckAddress(manifestSha256, token);
    }

    private static void RenewIfRequired(CompilerStageStore store, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (store.RequireRetainedOwnership)
        {
            if (store.RenewRunLease is not { } renew)
                throw new InvalidDataException("The retained CPU pair requires current Host custody and a live run lease.");
            renew(token);
            token.ThrowIfCancellationRequested();
        }
    }

    private static CompilerStageGraph BuildGraph(CpuWindowCheckpoint checkpoint, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var pins = checkpoint.Pins;
        var a = checkpoint.Dedicated.Plan;
        var b = checkpoint.Shared.Plan;
        var graph = new CompilerStageGraph([]);
        graph = graph.Add(CompilerStep.Semantic, new
        {
            Contract = "cw.cpu-window-checkpoint/v2", pins.SnapshotSha256, pins.BindingSha256
        });
        graph = graph.Add(CompilerStep.Bir, new
        {
            pins.AttemptId, pins.InitialImageSha256, pins.ExpectationSha256,
            Frames = a.Frames.Select(f => new { f.Ordinal, f.CanonicalBirSha256, f.SourceSha256, f.EffectMapSha256 })
        }, CompilerStep.Semantic);
        graph = graph.Add(CompilerStep.Architecture, new { Dedicated = a.SemanticId, Shared = b.SemanticId }, CompilerStep.Bir);
        // The joined dispatch problem has no single BIR intent. Retain the checked
        // constituent problem pins as well, including null slots for NOP.
        object Calendar(CpuWindowPlan plan) => new
        {
            Dispatch = plan.CertifyDispatch(token).Certificate,
            Frames = plan.Schedules.Select(s => s?.Certificate.ProblemDigest)
        };
        graph = graph.Add(CompilerStep.Schedule, new
        {
            Dedicated = Calendar(a), Shared = Calendar(b)
        }, CompilerStep.Bir);
        graph = graph.Add(CompilerStep.Hwir, new
        {
            pins.RequestSha256,
            Dedicated = new { pins.Dedicated.Invocation, pins.Dedicated.HwirSha256 },
            Shared = new { pins.Shared.Invocation, pins.Shared.HwirSha256 }
        }, CompilerStep.Architecture, CompilerStep.Schedule);
        return graph.Add(CompilerStep.Rtl, new
        {
            Dedicated = pins.Dedicated.RtlSha256, Shared = pins.Shared.RtlSha256
        }, CompilerStep.Hwir);
    }

    private static void RequireGraph(CompilerStageGraph actual, CompilerStageGraph expected)
    {
        if (actual.Keys.Length != expected.Keys.Length || actual.Keys.Where((key, index) =>
                key.Step != expected.Keys[index].Step || key.Digest != expected.Keys[index].Digest ||
                !key.Dependencies.SequenceEqual(expected.Keys[index].Dependencies, StringComparer.Ordinal)).Any())
            throw new InvalidDataException("The retained CPU stage lineage differs from the checked plans and artifacts.");
    }
}
