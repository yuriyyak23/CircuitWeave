using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Export and cold-open the instrumented CIRCT candidates built from the pinned probe.</summary>
internal static class GuardedRamCirctProbeExport
{
    private const int MaximumBytes = GuardedRamRtlInspectCommand.MaximumPlanBytes;
    private const int MaximumSvBytes = 1_048_576;
    private const string Schema = "circuitweave.ram-guarded-circt-probe-sv/v1";

    internal sealed record Side(string HwirSha256, string MlirSha256, string Top, string SystemVerilogText,
        string SystemVerilogSha256, string Workspace, string VersionStdout, ToolAuditRecord VersionToolAudit,
        ToolAuditRecord ExportToolAudit);

    internal sealed record Receipt(string Schema, string Status, string ObservationScope, string ProbeSha256,
        string RequestSha256, string SnapshotSha256, string FirtoolPath, string CirctExecutableSha256, string Release,
        Side Shared, Side Separate, string RtlSimulation, string Publication);

    private sealed record ExportInputs(string Executable, string Workspace, string RequestPin, string ProbePin);

    internal static (Receipt Receipt, byte[] Bytes) Inspect(IReadOnlyDictionary<string, string> options,
        GuardedRamCirctProbeCommand.Prepared probe, CancellationToken token)
    {
        var inputs = ReadInputs(options, probe, token);
        var bytes = CpuWindowInspectCommand.ReadPinnedJson(options["--sv-export"], options["--sv-export-sha256"],
            MaximumBytes, token);
        return Open(bytes, probe, inputs, token);
    }

    private static ExportInputs ReadInputs(IReadOnlyDictionary<string, string> options,
        GuardedRamCirctProbeCommand.Prepared probe, CancellationToken token)
    {
        string Pin(string key) => options[key + "-sha256"];
        byte[] Read(string key, int limit) => CpuWindowInspectCommand.ReadPinnedJson(options[key], Pin(key), limit, token);
        if (!HasCanonicalBytes(Read("--probe", MaximumBytes), probe.Bytes))
            throw new InvalidDataException("CIRCT probe differs from the independently reconstructed pair.");

        string executable = options["--clocked-firtool"], workspace = options["--workspace"];
        string requestPin = Pin("--request"), probePin = Pin("--probe");
        var request = CSharpHlsRequestReaderV2.ReadForProduction(Read("--request", CSharpHlsRequestReaderV2.MaxRequestBytes),
            requestPin, out _, token);
        if (requestPin != probe.RequestSha256 || request.SnapshotDigest != probe.SnapshotSha256 ||
            request.RamTransition is null || request.Request?.Toolchain.CirctExecutablePath != executable ||
            request.Request.Toolchain.CirctExecutableSha256 != CirctScalarCandidateEmitter.QualifiedExecutableSha256 ||
            executable == "/" || workspace == "/" || !ClockedParityObservation.CanonicalLinuxPath(executable) ||
            !ClockedParityObservation.CanonicalLinuxPath(workspace))
            throw new InvalidDataException("Expected the qualified Linux firtool from the original guarded RAM request.");

        return new(executable, workspace, requestPin, probePin);
    }

    internal static async Task<byte[]> ExportAsync(IReadOnlyDictionary<string, string> options,
        GuardedRamCirctProbeCommand.Prepared probe, CancellationToken token)
    {
        var inputs = ReadInputs(options, probe, token);
        var (executable, workspace, requestPin, probePin) = inputs;
        if (!OperatingSystem.IsLinux())
            throw new InvalidDataException("CIRCT write probe export requires Linux.");
        workspace = HardwareBuildSessionFactory.RequireCanonicalDirectory(workspace);
        var bridge = new PinnedProcessToolBridge([new PinnedTool("firtool", executable,
            CirctScalarCandidateEmitter.QualifiedExecutableSha256)]);
        var emitter = new CirctScalarCandidateEmitter(bridge);

        async Task<Side> ExportAsync(GuardedRamCirctProbeCommand.Side candidate)
        {
            string work = Path.Combine(workspace, "cw-clocked-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            CirctScalarCandidateArtifacts result;
            try
            {
                result = await emitter.EmitGuardedRamProbeCandidateAsync(candidate.Design, work,
                    candidate.HwirSha256, candidate.MlirSha256, probe.Bank, probe.Cells, token,
                    probe.Native.StateProbe, probe.Native.IntentProbe).ConfigureAwait(false);
            }
            finally
            {
                Directory.Delete(work, recursive: false);
            }

            if (result.CanonicalHwirSha256 != candidate.Design.CanonicalDigest ||
                result.MlirText != candidate.MlirText || result.MlirSha256 != candidate.MlirSha256 ||
                result.CirctExecutableSha256 != CirctScalarCandidateEmitter.QualifiedExecutableSha256 ||
                result.VersionToolAudit is null || result.ExportToolAudit is null)
                throw new InvalidDataException("Unbound CIRCT write probe export.");
            return new(candidate.HwirSha256, result.MlirSha256, result.ModuleName, result.SystemVerilogText,
                result.SystemVerilogSha256, work, result.FirtoolVersionStdout, result.VersionToolAudit, result.ExportToolAudit);
        }

        var shared = await ExportAsync(probe.Shared).ConfigureAwait(false);
        var separate = await ExportAsync(probe.Separate).ConfigureAwait(false);
        using var buffer = new BoundedCaptureStream(MaximumBytes, token);
        JsonSerializer.Serialize(buffer, new Receipt(Schema, "CandidateOnly", probe.Native.ObservationScope, probePin,
            requestPin, probe.SnapshotSha256, executable, CirctScalarCandidateEmitter.QualifiedExecutableSha256,
            CirctScalarCandidateEmitter.QualifiedRelease, shared, separate, "NotRun", "NotRun"), JsonSerializerOptions.Web);
        return Open(buffer.ToArray(), probe, inputs, token).Bytes;
    }

    private static (Receipt Receipt, byte[] Bytes) Open(byte[] bytes, GuardedRamCirctProbeCommand.Prepared probe,
        ExportInputs inputs, CancellationToken token)
    {
        var (executable, workspace, requestPin, probePin) = inputs;
        using var document = JsonDocument.Parse(bytes);
        var receipt = document.RootElement.Deserialize<Receipt>(ClockedParityCommand.Strict)
            ?? throw new InvalidDataException("Missing CIRCT write probe SV receipt.");
        using var canonical = new BoundedCaptureStream(MaximumBytes, token);
        JsonSerializer.Serialize(canonical, receipt, JsonSerializerOptions.Web);
        if (!HasCanonicalBytes(bytes, canonical.GetBuffer().AsSpan(0, checked((int)canonical.Length))) ||
            receipt.Schema != Schema || receipt.Status != "CandidateOnly" ||
            receipt.ObservationScope != probe.Native.ObservationScope || receipt.ProbeSha256 != probePin ||
            receipt.RequestSha256 != requestPin || receipt.SnapshotSha256 != probe.SnapshotSha256 ||
            receipt.FirtoolPath != executable || receipt.CirctExecutableSha256 != CirctScalarCandidateEmitter.QualifiedExecutableSha256 ||
            receipt.Release != CirctScalarCandidateEmitter.QualifiedRelease || receipt.Shared is null || receipt.Separate is null ||
            receipt.Shared.Workspace == receipt.Separate.Workspace || receipt.RtlSimulation != "NotRun" || receipt.Publication != "NotRun")
            throw new InvalidDataException("CIRCT write probe SV receipt differs from the pinned inputs.");

        CheckSide(document.RootElement.GetProperty("shared"), receipt.Shared, probe.Shared,
            probe.Native.Shared.Request.Scenario!.Ports, executable, workspace);
        CheckSide(document.RootElement.GetProperty("separate"), receipt.Separate, probe.Separate,
            probe.Native.Separate.Request.Scenario!.Ports, executable, workspace);
        token.ThrowIfCancellationRequested();
        return (receipt, canonical.ToArray());
    }

    private static void CheckSide(JsonElement json, Side side, GuardedRamCirctProbeCommand.Side candidate,
        IReadOnlyList<ExternalSimulationPort> ports, string executable, string workspace)
    {
        if (side.HwirSha256 != candidate.HwirSha256 || side.MlirSha256 != candidate.MlirSha256 || side.Top != candidate.Top ||
            side.Workspace is null || !ClockedParityObservation.CanonicalLinuxPath(side.Workspace) ||
            !side.Workspace.StartsWith(workspace + "/cw-clocked-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(side.Workspace[(workspace.Length + "/cw-clocked-".Length)..], "N", out _) ||
            side.SystemVerilogText is not { Length: > 0 and <= MaximumSvBytes } ||
            Encoding.UTF8.GetByteCount(side.SystemVerilogText) > MaximumSvBytes ||
            side.SystemVerilogSha256 != Sha(side.SystemVerilogText) ||
            !CirctScalarCandidateEmitter.HasExpectedClockedModule(side.SystemVerilogText, candidate.Top) ||
            side.VersionStdout is not { Length: > 0 and <= 16_384 } ||
            !side.VersionStdout.Split('\n').Any(line => line.TrimEnd('\r') == "CIRCT " + CirctScalarCandidateEmitter.QualifiedRelease))
            throw new InvalidDataException("Invalid CIRCT write probe SV side.");

        GuardedRamCirctSvAbi.RequireMatch(side.SystemVerilogText, candidate.Top, ports);

        var version = json.GetProperty("versionToolAudit");
        var export = json.GetProperty("exportToolAudit");
        ClockedParityExport.CheckAudit(version, Sha(side.VersionStdout));
        ClockedParityExport.CheckAudit(export, side.SystemVerilogSha256);
        ClockedParityExport.CheckInvocation(version, true, executable, side.Workspace, side.MlirSha256);
        ClockedParityExport.CheckInvocation(export, false, executable, side.Workspace, side.MlirSha256);
    }

    private static bool HasCanonicalBytes(ReadOnlySpan<byte> supplied, ReadOnlySpan<byte> canonical)
    {
        // CLI stdout adds a platform newline after the canonical document.
        if (!supplied.IsEmpty && supplied[^1] == (byte)'\n')
        {
            supplied = supplied[..^1];
            if (!supplied.IsEmpty && supplied[^1] == (byte)'\r') supplied = supplied[..^1];
        }
        return supplied.SequenceEqual(canonical);
    }

    private static string Sha(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(new UTF8Encoding(false, true).GetBytes(value)));
}
