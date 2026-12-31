using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

public sealed record CpuCmaCapturedInput(HardwareBindingSource Step, HardwareBindingSource ProcessOp,
    HardwareBindingSource Cma, CpuWindowRuntimeStateInput Initial, CpuWindowRuntimeStep Expected)
{
    public string? CanonicalBirSha256 { get; init; }
}

public sealed record CpuCmaStepPreview(Guid AttemptId, string SnapshotSha256, CpuCmaBirResult Bir,
    CpuWindowRuntimeStep Retirement);

public sealed partial class CSharpHlsCompileService
{
    public static CpuCmaStepPreview PreviewCapturedCmaStep(ReadOnlyMemory<byte> requestBytes, string expectedRequestSha256,
        CpuCmaCapturedInput input, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        static VerificationRefusal Refuse(string reason) => new("FG-CPU-CMA-PREVIEW", reason);
        var initial = input?.Initial;
        var expected = input?.Expected;
        if (initial is not { SchemaVersion: "cw.cpu-window-state/v1", Image.Length: 65536,
                State: { IsHalted: false, InterruptEnabled: false, InterruptQueueDepth: 0, InterruptEnableDelay: 0 } before } ||
            expected is null || initial.AttemptId == Guid.Empty || initial.CpuId == Guid.Empty ||
            initial.RegistersId == Guid.Empty || initial.MemoryId == Guid.Empty ||
            initial.CpuId == initial.RegistersId || initial.CpuId == initial.MemoryId || initial.RegistersId == initial.MemoryId ||
            initial.RequestSha256 != expectedRequestSha256 || !ExternalSimulationDigests.IsSha256(initial.SnapshotSha256) ||
            !ExternalSimulationDigests.IsSha256(before.PortsSha256) || expected.Ordinal != 0 ||
            expected.Before != before || expected.Reads.IsDefaultOrEmpty ||
            expected.Reads.Length != 1 || expected.Reads[0] != new StaOracleRead(before.ProgramCounter, 0x2F) ||
            expected.Write is not null || expected.Cycles != 4 ||
            input.CanonicalBirSha256 is { } birPin && !ExternalSimulationDigests.IsSha256(birPin))
            throw Refuse("Expected a pinned normal-entry CMA state and independent retirement.");
        var image = initial.Image.ToArray();
        string imagePin = Convert.ToHexStringLower(SHA256.HashData(image));
        if (expected.InitialImageSha256 != imagePin || expected.ResultImageSha256 != imagePin)
            throw Refuse("CMA must preserve the frozen memory image.");
        var (frontend, toolchain, step, callees) = BindCpuCaptureSources(requestBytes, expectedRequestSha256,
            initial.SnapshotSha256, input.Step, token, input.ProcessOp, input.Cma);
        var bir = frontend.EvaluatePinnedCmaStep(step, callees[0], callees[1], toolchain,
            before.ProgramCounter, (byte)(before.Registers >> 56), image, token);
        var after = before with { ProgramCounter = bir.NextPc,
            Registers = (before.Registers & 0x00FFFFFFFFFFFFFFUL) | ((ulong)bir.NextAccumulator << 56) };
        if (expected.After != after || expected.Cycles != bir.Cycles ||
            input.CanonicalBirSha256 is { } pin && pin != bir.CanonicalBirSha256)
            throw Refuse("The typed CMA BIR differs from the independent architectural transition or BIR pin.");
        return new(initial.AttemptId, initial.SnapshotSha256, bir, expected);
    }
}
