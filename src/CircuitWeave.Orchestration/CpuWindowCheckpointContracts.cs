using System.Collections.Immutable;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Orchestration;

/// <summary>Exact compiler run and raw artifact digests for a single scheduled variant.</summary>
public sealed record CpuWindowVariantPins(Guid Invocation, string HwirSha256, string RtlSha256);

/// <summary>Externally retained expectations for reopening a CPU comparison.</summary>
public sealed record CpuWindowCheckpointPins(Guid AttemptId, string RequestSha256, string SnapshotSha256,
    string BindingSha256, string ExpectationSha256, string InitialImageSha256,
    CpuWindowVariantPins Dedicated, CpuWindowVariantPins Shared);

/// <summary>Exact previously admitted artifacts for a retirement, including the STA effect map when present.</summary>
public sealed record CpuWindowRetainedFrame(byte[] CanonicalBir, byte[]? EffectMap);

internal sealed record CpuWindowRetainedVariant(CpuWindowPlan Plan, byte[] Hwir, byte[] Rtl);

internal sealed record CpuWindowCheckpoint(CpuWindowCheckpointPins Pins, byte[] InitialImage, byte[] StepSource,
    ImmutableArray<CpuWindowRetainedFrame> Frames, CpuWindowRetainedVariant Dedicated, CpuWindowRetainedVariant Shared);

/// <summary>Content-addressed candidate checkpoint. Retain the expected pins outside the checkpoint.</summary>
public sealed record CpuWindowCheckpointHandle(string ManifestSha256, CpuWindowCheckpointPins Pins);

/// <summary>Reopened diagnostic candidate data. No compiler invocation or qualification authority is issued.</summary>
public sealed record CpuWindowVariantSnapshot(CpuWindowPlan Plan, ImmutableArray<byte> Hwir, ImmutableArray<byte> Rtl);

public sealed record CpuWindowRetainedFrameSnapshot(ImmutableArray<byte> CanonicalBir, ImmutableArray<byte> EffectMap);

public sealed record CpuWindowCheckpointSnapshot(CpuWindowCheckpointHandle Handle,
    CpuWindowVariantSnapshot Dedicated, CpuWindowVariantSnapshot Shared,
    ImmutableArray<CpuWindowFrame> Observations, ImmutableArray<byte> InitialImage,
    ImmutableArray<byte> StepSource, ImmutableArray<CpuWindowRetainedFrameSnapshot> Frames)
{
    /// <summary>Retirements independently observed from the shared HWIR during cold replay.</summary>
    public ImmutableArray<CpuWindowFrame> SharedObservations { get; init; }
}
