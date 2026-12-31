using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

public sealed record CpuMixedCapturedInput(HardwareBindingSource Step, HardwareBindingSource ProcessOp,
    HardwareBindingSource Sta, HardwareBindingSource Nop, HardwareBindingSource Cma,
    CpuWindowRuntimeStateInput Initial, ImmutableArray<CpuWindowRuntimeStep> Expected)
{
    public ImmutableArray<string> CanonicalBirSha256 { get; init; }
}

public sealed record CpuMixedStepPreview(Guid AttemptId, string SnapshotSha256,
    ImmutableArray<CpuMixedBirFrame> Frames);

public sealed partial class CSharpHlsCompileService
{
    public static CpuMixedStepPreview PreviewCapturedMixedCpu(ReadOnlyMemory<byte> requestBytes,
        string expectedRequestSha256, CpuMixedCapturedInput input, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        static VerificationRefusal Refuse(string reason) => new("FG-CPU-MIXED-PREVIEW", reason);
        var initial = input?.Initial;
        if (initial is not { SchemaVersion: "cw.cpu-window-state/v1", Image.Length: 65536,
                State: { IsHalted: false, InterruptEnabled: false, InterruptQueueDepth: 0, InterruptEnableDelay: 0 } before } ||
            initial.AttemptId == Guid.Empty || initial.CpuId == Guid.Empty || initial.RegistersId == Guid.Empty ||
            initial.MemoryId == Guid.Empty || initial.CpuId == initial.RegistersId || initial.CpuId == initial.MemoryId ||
            initial.RegistersId == initial.MemoryId || initial.RequestSha256 != expectedRequestSha256 ||
            !ExternalSimulationDigests.IsSha256(initial.SnapshotSha256) || !ExternalSimulationDigests.IsSha256(before.PortsSha256) ||
            input.Expected.IsDefault || input.Expected.Length is < 2 or > 64 ||
            (!input.CanonicalBirSha256.IsDefault && (input.CanonicalBirSha256.Length != input.Expected.Length ||
                input.CanonicalBirSha256.Any(pin => !ExternalSimulationDigests.IsSha256(pin)))))
            throw Refuse("Expected a bounded pinned normal-entry CPU trace.");

        byte[] image = initial.Image.ToArray();
        var (frontend, toolchain, step, callees) = BindCpuCaptureSources(requestBytes, expectedRequestSha256,
            initial.SnapshotSha256, input.Step, token, input.ProcessOp, input.Sta, input.Nop, input.Cma);
        var frames = frontend.EvaluatePinnedMixedCpuWindow(initial.AttemptId, step, callees[0], callees[1], callees[2], callees[3],
            toolchain, before.ProgramCounter, (byte)(before.Registers >> 56), image, input.Expected.Length, token);
        if (frames.IsDefault || frames.Length != input.Expected.Length)
            throw Refuse("The source-bound CPU trace has a different extent.");
        var state = before;
        for (int i = 0; i < frames.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var frame = frames[i];
            var expected = input.Expected[i];
            if (frame is null || expected is null || frame.Ordinal != i || expected.Ordinal != i ||
                frame.ProgramCounter != state.ProgramCounter || frame.Accumulator != (byte)(state.Registers >> 56) ||
                expected.Before != state || frame.Reads.IsDefaultOrEmpty || expected.Reads.IsDefault ||
                !frame.Reads.SequenceEqual(expected.Reads) || frame.Write != expected.Write || frame.Cycles != expected.Cycles ||
                (!input.CanonicalBirSha256.IsDefault && frame.CanonicalBirSha256 != input.CanonicalBirSha256[i]))
                throw Refuse($"The independent CPU observation differs at ordinal {i}.");
            string imageSha = Convert.ToHexStringLower(SHA256.HashData(image));
            if (frame.InitialImageSha256 != imageSha || expected.InitialImageSha256 != imageSha)
                throw Refuse($"The memory input differs at ordinal {i}.");
            if (frame.Write is { } write) image[write.Address] = write.Value;
            string resultSha = Convert.ToHexStringLower(SHA256.HashData(image));
            state = state with { ProgramCounter = frame.NextPc,
                Registers = (state.Registers & 0x00FFFFFFFFFFFFFFUL) | ((ulong)frame.NextAccumulator << 56) };
            if (frame.ResultImageSha256 != resultSha || expected.ResultImageSha256 != resultSha || expected.After != state)
                throw Refuse($"The independent CPU retirement differs at ordinal {i}.");
        }
        return new(initial.AttemptId, initial.SnapshotSha256, frames);
    }
}
