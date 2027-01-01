using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Exports or reopens the SV for an independently pinned, recompiled elastic core.</summary>
internal static class ElasticCoreCirctSv
{
    private const int MaximumReceiptBytes = 8 * 1024 * 1024;
    private const int MaximumSvBytes = 1_048_576;
    private const string Schema = "circuitweave.elastic-core-circt-sv/v1";

    private sealed record Receipt(string Schema, string Status, string ReportSha256, Guid OriginalInvocation,
        string RequestSha256, string SnapshotSha256, string ScheduleInputSha256, string CoreHwirSha256,
        string CoreMlirSha256, string CoreRtlSha256, string WrapperSha256, string HandshakeSha256,
        string Top, string SystemVerilogText, string SystemVerilogSha256, string FirtoolPath,
        string CirctExecutableSha256, string Release, string Workspace, string VersionStdout,
        ToolAuditRecord VersionToolAudit, ToolAuditRecord ExportToolAudit,
        string RtlSimulation, string Publication);

    internal static async Task<string> RunAsync(HwValidatedDesign design, HardwareMlirModule mlir,
        ElasticHandshakePlan plan, Guid originalInvocation, string reportSha256, string originalHandshakeSha256,
        string scheduleSha256, CSharpHlsToolchainV1 toolchain, string workspace,
        IReadOnlyDictionary<string, string> options, CancellationToken token)
    {
        string executable = options["--clocked-firtool"];
        if (toolchain.CirctExecutablePath != executable ||
            toolchain.CirctExecutableSha256 != CirctScalarCandidateEmitter.QualifiedExecutableSha256 ||
            options["--expected-hwir-sha256"] != plan.HwirSha256 ||
            options["--expected-mlir-sha256"] != mlir.ContentDigest)
            throw Refuse("The request or inspected core pins differ.");

        byte[] bytes;
        if (options.TryGetValue("--elastic-core-check-sv", out string? receiptPath))
        {
            bytes = CpuWindowInspectCommand.ReadPinnedJson(receiptPath, options["--elastic-core-check-sv-sha256"],
                MaximumReceiptBytes, token);
        }
        else
        {
            if (!OperatingSystem.IsLinux()) throw Refuse("Approved Linux firtool is required.");
            workspace = HardwareBuildSessionFactory.RequireCanonicalDirectory(workspace);
            string work = Path.Combine(workspace, "cw-clocked-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(work, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            CirctScalarCandidateArtifacts result;
            try
            {
                var bridge = new PinnedProcessToolBridge([new PinnedTool("firtool", executable,
                    CirctScalarCandidateEmitter.QualifiedExecutableSha256)]);
                result = await new CirctScalarCandidateEmitter(bridge).EmitFixedPipelineCandidateAsync(
                    design, work, plan.HwirSha256, mlir.ContentDigest, token).ConfigureAwait(false);
            }
            finally
            {
                Directory.Delete(work, recursive: false);
            }

            if (result.CanonicalHwirSha256 != design.CanonicalDigest ||
                result.MlirText != mlir.Text || result.MlirSha256 != mlir.ContentDigest ||
                result.VersionToolAudit is null || result.ExportToolAudit is null)
                throw Refuse("Unbound core SV export.");
            using var buffer = new BoundedCaptureStream(MaximumReceiptBytes, token);
            JsonSerializer.Serialize(buffer, new Receipt(Schema, "CandidateOnly", reportSha256, originalInvocation,
                plan.RequestSha256, plan.SnapshotSha256, scheduleSha256, plan.HwirSha256, mlir.ContentDigest,
                plan.RtlSha256, plan.WrapperSha256, originalHandshakeSha256, result.ModuleName,
                result.SystemVerilogText, result.SystemVerilogSha256, executable, result.CirctExecutableSha256,
                CirctScalarCandidateEmitter.QualifiedRelease, work, result.FirtoolVersionStdout,
                result.VersionToolAudit, result.ExportToolAudit, "NotRun", "NotRun"), JsonSerializerOptions.Web);
            bytes = buffer.ToArray();
        }

        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        var receipt = document.RootElement.Deserialize<Receipt>(ClockedParityCommand.Strict)
            ?? throw Refuse("Missing SV receipt.");
        using var canonical = new BoundedCaptureStream(MaximumReceiptBytes, token);
        JsonSerializer.Serialize(canonical, receipt, JsonSerializerOptions.Web);
        if (!SameBytes(bytes, canonical.GetBuffer().AsSpan(0, checked((int)canonical.Length))) ||
            receipt.Schema != Schema || receipt.Status != "CandidateOnly" ||
            receipt.ReportSha256 != reportSha256 || receipt.OriginalInvocation != originalInvocation ||
            receipt.RequestSha256 != plan.RequestSha256 || receipt.SnapshotSha256 != plan.SnapshotSha256 ||
            receipt.ScheduleInputSha256 != scheduleSha256 || receipt.CoreHwirSha256 != plan.HwirSha256 ||
            receipt.CoreMlirSha256 != mlir.ContentDigest || receipt.CoreRtlSha256 != plan.RtlSha256 ||
            receipt.WrapperSha256 != plan.WrapperSha256 || receipt.HandshakeSha256 != originalHandshakeSha256 ||
            receipt.Top != design.Design.Modules.Single().Name || receipt.FirtoolPath != executable ||
            receipt.CirctExecutableSha256 != CirctScalarCandidateEmitter.QualifiedExecutableSha256 ||
            receipt.Release != CirctScalarCandidateEmitter.QualifiedRelease ||
            !ClockedParityObservation.CanonicalLinuxPath(receipt.Workspace) ||
            !Path.GetFileName(receipt.Workspace).StartsWith("cw-clocked-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(Path.GetFileName(receipt.Workspace)["cw-clocked-".Length..], "N", out _) ||
            receipt.SystemVerilogText is not { Length: > 0 and <= MaximumSvBytes } ||
            Encoding.UTF8.GetByteCount(receipt.SystemVerilogText) > MaximumSvBytes ||
            receipt.SystemVerilogSha256 != Sha(receipt.SystemVerilogText) ||
            !CirctScalarCandidateEmitter.HasExpectedClockedModule(receipt.SystemVerilogText, receipt.Top) ||
            receipt.VersionStdout is not { Length: > 0 and <= 16_384 } ||
            !receipt.VersionStdout.Split('\n').Any(line => line.TrimEnd('\r') == "CIRCT " + receipt.Release) ||
            receipt.RtlSimulation != "NotRun" || receipt.Publication != "NotRun")
            throw Refuse("SV receipt differs from the reconstructed fixed pipeline.");

        var ports = design.Design.Modules.Single().Ports.Select(p => new ExternalSimulationPort(p.Name, p.Type.Width,
            p.Direction == HwPortDirection.Input ? ExternalSimulationDirection.Input : ExternalSimulationDirection.Output)).ToArray();
        GuardedRamCirctSvAbi.RequireMatch(receipt.SystemVerilogText, receipt.Top, ports);
        var version = document.RootElement.GetProperty("versionToolAudit");
        var export = document.RootElement.GetProperty("exportToolAudit");
        ClockedParityExport.CheckAudit(version, Sha(receipt.VersionStdout));
        ClockedParityExport.CheckAudit(export, receipt.SystemVerilogSha256);
        ClockedParityExport.CheckInvocation(version, true, executable, receipt.Workspace, mlir.ContentDigest);
        ClockedParityExport.CheckInvocation(export, false, executable, receipt.Workspace, mlir.ContentDigest);
        token.ThrowIfCancellationRequested();
        return Encoding.UTF8.GetString(canonical.GetBuffer(), 0, checked((int)canonical.Length));
    }

    private static bool SameBytes(ReadOnlySpan<byte> supplied, ReadOnlySpan<byte> canonical)
    {
        if (!supplied.IsEmpty && supplied[^1] == (byte)'\n')
        {
            supplied = supplied[..^1];
            if (!supplied.IsEmpty && supplied[^1] == (byte)'\r') supplied = supplied[..^1];
        }
        return supplied.SequenceEqual(canonical);
    }

    private static string Sha(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(new UTF8Encoding(false, true).GetBytes(value)));

    private static InvalidDataException Refuse(string reason) => new("FG14-ELASTIC-CIRCT: " + reason);
}
