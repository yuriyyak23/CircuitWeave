using System.Collections.Immutable;
using System.Security.Cryptography;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>Owner-observed packed state. A is the most significant byte of Registers.</summary>
public sealed record CpuWindowRuntimeState(ushort ProgramCounter, ulong Registers, ushort StackPointer,
    bool IsHalted, bool InterruptEnabled, int InterruptQueueDepth, int InterruptEnableDelay, string PortsSha256);

/// <summary>Independently frozen entry bytes and object identities for one normal CPU attempt.</summary>
public sealed record CpuWindowRuntimeStateInput(string SchemaVersion, Guid AttemptId, string RequestSha256,
    string SnapshotSha256, Guid CpuId, Guid RegistersId, Guid MemoryId, CpuWindowRuntimeState State, byte[] Image);

/// <summary>One ordered source retirement, without any dependence on compiler-generated BIR identifiers.</summary>
public sealed record CpuWindowRuntimeStep(int Ordinal, CpuWindowRuntimeState Before, CpuWindowRuntimeState After,
    ImmutableArray<StaOracleRead> Reads, StaOracleWrite? Write, int Cycles, string InitialImageSha256, string ResultImageSha256);

public sealed record CpuWindowRuntimeTraceInput(string SchemaVersion, Guid AttemptId, string RequestSha256,
    string SnapshotSha256, Guid CpuId, Guid RegistersId, Guid MemoryId, string StateSha256, string StepSourceSha256,
    ImmutableArray<CpuWindowRuntimeStep> Steps, byte[] FinalImage);

/// <summary>Independent artifact pins in retirement order. Fetch-only NOP has no effect map.</summary>
public sealed record CpuWindowArtifactExpectation(int Ordinal, string CanonicalBirSha256, string? EffectMapSha256);

public sealed record CpuWindowArtifactExpectations(string SchemaVersion, Guid AttemptId, string RequestSha256,
    string SnapshotSha256, string StepSourceSha256, ImmutableArray<CpuWindowArtifactExpectation> Frames);

public sealed record CpuWindowPreparedExpectations(ImmutableArray<CpuWindowFrame> Frames, string ExpectationSha256,
    int TotalArchitecturalCycles);

/// <summary>Compare externally supplied normal-path observations with reopened HWIR observations.
/// Source execution, object identity attestation and capture custody are external to this reader.</summary>
public static class CpuWindowRuntimeEvidence
{
    /// <summary>Project owner-supplied Step events and separate artifact pins before any compiler invocation.
    /// The caller must authenticate the exact bytes of all three inputs independently.</summary>
    public static CpuWindowPreparedExpectations Prepare(CpuWindowRuntimeStateInput initial, string stateDigest,
        CpuWindowRuntimeTraceInput trace, CpuWindowArtifactExpectations artifacts, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (initial?.Image is not { Length: 65_536 } || trace is null || trace.Steps.IsDefault ||
            trace.Steps.Length is < 2 or > 64 ||
            artifacts is not { SchemaVersion: "cw.cpu-window-artifact-pins/v1" } ||
            artifacts.Frames.IsDefault || artifacts.Frames.Length != trace.Steps.Length ||
            artifacts.StepSourceSha256 != trace.StepSourceSha256 ||
            artifacts.AttemptId != initial.AttemptId || artifacts.RequestSha256 != initial.RequestSha256 ||
            artifacts.SnapshotSha256 != initial.SnapshotSha256 || trace.AttemptId != initial.AttemptId ||
            trace.RequestSha256 != initial.RequestSha256 || trace.SnapshotSha256 != initial.SnapshotSha256)
            throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-ARTIFACTS",
                "Expected one independent artifact pin per observed instruction and the same Step source.");

        // Use the same owned images for preparation and verification. The
        // caller still supplies the independently authenticated input pins.
        (initial, trace) = FreezeImages(initial, trace);
        var frames = ImmutableArray.CreateBuilder<CpuWindowFrame>(trace.Steps.Length);
        for (int i = 0; i < trace.Steps.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (trace.Steps[i] is not { Before: { } before, After: { } after } step ||
                artifacts.Frames[i] is not { } pins || pins.Ordinal != i || step.Ordinal != i)
                throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-ORDER", $"Missing or reordered evidence at Step {i}.");
            byte beforeA = (byte)(before.Registers >> 56), afterA = (byte)(after.Registers >> 56);
            bool cma = step.Reads is { Length: 1 } && step.Reads[0]?.Value == 0x2F;
            if (cma && afterA != unchecked((byte)~beforeA))
                throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-RETIREMENT", $"CMA accumulator result differs at Step {i}.");
            if (!cma && afterA != beforeA)
                throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-RETIREMENT", $"Unsupported accumulator change at Step {i}.");
            frames.Add(new(artifacts.AttemptId, i, before.ProgramCounter, beforeA,
                step.InitialImageSha256, step.ResultImageSha256, after.ProgramCounter, step.Cycles, step.Reads,
                step.Write, trace.StepSourceSha256, pins.CanonicalBirSha256, pins.EffectMapSha256)
            { NextAccumulator = cma ? afterA : null });
        }

        // Check the instruction shapes and control flow independently of the
        // reported image versions. Compare then checks the exact read/write bytes.
        var window = frames.MoveToImmutable();
        string digest = CpuWindowPlan.ExpectationDigest(artifacts.AttemptId, window);
        int cycles = CompareFrozen(artifacts.AttemptId, artifacts.RequestSha256, artifacts.SnapshotSha256,
            ImmutableArray.CreateRange(initial.Image), window, initial, stateDigest, trace, token);
        ClockedStaReplay.RequireSemVector(window[0].AsSta(), window[0].InitialImageSha256);
        return new(window, digest, cycles);
    }

    public static int Compare(Guid attempt, string request, string snapshot, ImmutableArray<byte> image,
        ImmutableArray<CpuWindowFrame> observations, CpuWindowRuntimeStateInput initial, string stateDigest,
        CpuWindowRuntimeTraceInput trace, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(initial);
        ArgumentNullException.ThrowIfNull(trace);
        (initial, trace) = FreezeImages(initial, trace);
        return CompareFrozen(attempt, request, snapshot, image, observations, initial, stateDigest, trace, token);
    }

    private static (CpuWindowRuntimeStateInput Initial, CpuWindowRuntimeTraceInput Trace) FreezeImages(
        CpuWindowRuntimeStateInput initial, CpuWindowRuntimeTraceInput trace) =>
        (initial.Image is { Length: 65_536 } ? initial with { Image = initial.Image.ToArray() } : initial,
         trace.FinalImage is { Length: 65_536 } ? trace with { FinalImage = trace.FinalImage.ToArray() } : trace);

    private static int CompareFrozen(Guid attempt, string request, string snapshot, ImmutableArray<byte> image,
        ImmutableArray<CpuWindowFrame> observations, CpuWindowRuntimeStateInput initial, string stateDigest,
        CpuWindowRuntimeTraceInput trace, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        static void Require(bool accepted, string code, string reason)
        {
            if (!accepted) throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-" + code, reason);
        }

        Require(attempt != Guid.Empty && Digest(request) && Digest(snapshot) && Digest(stateDigest) &&
            initial.SchemaVersion == "cw.cpu-window-state/v1" && trace.SchemaVersion == "cw.cpu-window-step-trace/v1" &&
            initial.AttemptId == attempt && trace.AttemptId == attempt && trace.StateSha256 == stateDigest &&
            initial.RequestSha256 == request && trace.RequestSha256 == request &&
            initial.SnapshotSha256 == snapshot && trace.SnapshotSha256 == snapshot,
            "PINS", "Expected a state and trace from the same pinned CPU compilation.");
        Require(initial.CpuId != Guid.Empty && initial.RegistersId != Guid.Empty && initial.MemoryId != Guid.Empty &&
            initial.CpuId != initial.RegistersId && initial.CpuId != initial.MemoryId && initial.RegistersId != initial.MemoryId &&
            initial.CpuId == trace.CpuId && initial.RegistersId == trace.RegistersId && initial.MemoryId == trace.MemoryId,
            "IDENTITY", "The captured CPU, registers and memory must have distinct stable identities.");
        Require(!observations.IsDefault && observations.Length is >= 2 and <= 64 &&
            !trace.Steps.IsDefault && trace.Steps.Length == observations.Length &&
            observations[0] is not null && Digest(trace.StepSourceSha256) && trace.StepSourceSha256 == observations[0].SourceSha256 &&
            !image.IsDefault && image.Length == 65_536 && initial.Image is { Length: 65_536 } && trace.FinalImage is { Length: 65_536 } &&
            image.AsSpan().SequenceEqual(initial.Image),
            "WINDOW", "The frozen image, source or retirement count differs from the candidate.");
        // Reuse the canonical v1/v2 shape validator. v1 bytes remain unchanged
        // when no frame carries an accumulator transition.
        _ = CpuWindowPlan.ExpectationDigest(attempt, observations);
        Require(initial.State is { IsHalted: false, InterruptEnabled: false, InterruptQueueDepth: 0, InterruptEnableDelay: 0 }
            && Digest(initial.State.PortsSha256), "CONTROL", "Expected a normal, interrupt-free entry with frozen ports.");

        byte[] current = image.ToArray();
        string version = Convert.ToHexStringLower(SHA256.HashData(current));
        var state = initial.State;
        int cycles = 0;
        for (int i = 0; i < observations.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var step = trace.Steps[i] ?? throw new VerificationRefusal("FG-CPU-WINDOW-RUNTIME-TRACE", $"Missing Step {i}.");
            var frame = observations[i] ?? throw new VerificationRefusal("HWV1040", $"Missing frame {i}.");
            bool cma = frame.IsCma();
            byte derivedA = cma ? unchecked((byte)~frame.Accumulator) : frame.Accumulator;
            byte nextA = frame.NextAccumulator ?? frame.Accumulator;
            Require(!frame.Reads.IsDefault && frame.Reads.Length is 1 or 3 &&
                frame.Reads.All(read => read is not null) && frame.SourceSha256 == trace.StepSourceSha256 &&
                (cma ? frame.NextAccumulator == derivedA && frame.Write is null && frame.Cycles == 4 :
                    frame.NextAccumulator is null) &&
                step.Ordinal == i && step.Before == state && frame.Ordinal == i && frame.AttemptId == attempt &&
                frame.ProgramCounter == state.ProgramCounter && frame.Accumulator == (byte)(state.Registers >> 56) &&
                step.InitialImageSha256 == version && frame.InitialImageSha256 == version,
                "ENTRY", $"CPU or memory lineage differs before Step {i}.");
            Require(!step.Reads.IsDefault && step.Reads.SequenceEqual(frame.Reads) &&
                step.Write == frame.Write && step.Cycles == frame.Cycles &&
                step.After == state with
                {
                    ProgramCounter = frame.NextPc,
                    Registers = (state.Registers & 0x00FFFFFFFFFFFFFFUL) | ((ulong)nextA << 56)
                },
                "RETIREMENT", $"Bus effects, cycles or architectural state differ at Step {i}.");
            foreach (var read in step.Reads)
                Require(current[read.Address] == read.Value, "READ", $"Read sees the wrong image at Step {i}.");
            if (step.Write is { } write)
            {
                current[write.Address] = write.Value;
                version = Convert.ToHexStringLower(SHA256.HashData(current));
            }
            Require(step.ResultImageSha256 == version && frame.ResultImageSha256 == version,
                "COMMIT", $"Store visibility differs after Step {i}.");
            cycles = checked(cycles + step.Cycles);
            state = step.After;
        }
        Require(current.AsSpan().SequenceEqual(trace.FinalImage), "IMAGE", "Final memory differs from the ordered effects.");
        return cycles;
    }
}
