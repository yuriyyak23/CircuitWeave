using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

internal static class FixedPointCirctSv
{
    internal const int MaximumReceiptBytes = 8 * 1024 * 1024;
    private const int MaximumSvBytes = 1024 * 1024;
    private const string Schema = "cw.fixed-point-circt-sv/v1";

    internal sealed record Context(string RequestSha256, string SnapshotSha256, string ScheduleInputSha256,
        string ProducerImageSha256, string ProducerSourceSnapshotSha256, string ProfileSha256, string VectorsSha256,
        string HwirSha256, string HwirCanonicalDigest, string NativeRtlSha256, string MlirSha256,
        FixedPointReplayResult Replay);

    internal sealed record Receipt(string Schema, string Status, Guid Invocation, Context Context, string Top,
        string SystemVerilogText, string SystemVerilogSha256, string FirtoolPath, string CirctExecutableSha256,
        string Release, string Workspace, string VersionStdout, ToolAuditRecord VersionToolAudit,
        ToolAuditRecord ExportToolAudit, string RtlExecution, string Publication, string Qualification);

    private static InvalidDataException Refuse(string reason) => new("FG10-FIXED-CIRCT: " + reason);

    private static string Sha(string value) =>
        Convert.ToHexStringLower(SHA256.HashData(new UTF8Encoding(false, true).GetBytes(value)));

    internal static (Receipt Receipt, string Json) Read(byte[] bytes, HwValidatedDesign design, Context expected, string executable,
        CancellationToken token)
    {
        using var document = JsonDocument.Parse(bytes,
            new JsonDocumentOptions { MaxDepth = 16, AllowDuplicateProperties = false });
        var receipt = document.RootElement.Deserialize<Receipt>(ClockedParityCommand.Strict)
            ?? throw Refuse("Missing SV receipt.");
        var module = design.Design.Modules.Single();
        if (receipt.Schema != Schema || receipt.Status != "CandidateOnly" || receipt.Invocation == Guid.Empty ||
            receipt.Context != expected || receipt.Top != module.Name || receipt.FirtoolPath != executable ||
            receipt.CirctExecutableSha256 != CirctScalarCandidateEmitter.QualifiedExecutableSha256 ||
            receipt.Release != CirctScalarCandidateEmitter.QualifiedRelease ||
            !ClockedParityObservation.CanonicalLinuxPath(receipt.Workspace) ||
            Path.GetFileName(receipt.Workspace) is not { Length: 43 } leaf ||
            !leaf.StartsWith("cw-clocked-", StringComparison.Ordinal) ||
            !Guid.TryParseExact(leaf["cw-clocked-".Length..], "N", out _) ||
            receipt.SystemVerilogText is not { Length: > 0 and <= MaximumSvBytes } ||
            Encoding.UTF8.GetByteCount(receipt.SystemVerilogText) > MaximumSvBytes ||
            receipt.SystemVerilogSha256 != Sha(receipt.SystemVerilogText) ||
            !CirctScalarCandidateEmitter.HasExpectedClockedModule(receipt.SystemVerilogText, receipt.Top) ||
            receipt.VersionStdout is not { Length: > 0 and <= 16_384 } ||
            !receipt.VersionStdout.Split('\n').Any(line => line.TrimEnd('\r') == "CIRCT " + receipt.Release) ||
            receipt.RtlExecution != "NotRun" || receipt.Publication != "NotRun" || receipt.Qualification != "NotRun")
            throw Refuse("SV receipt differs from the reconstructed fixed-point result.");

        var ports = module.Ports.Select(port => new ExternalSimulationPort(port.Name, port.Type.Width,
            port.Direction == HwPortDirection.Input ? ExternalSimulationDirection.Input :
                ExternalSimulationDirection.Output)).ToArray();
        GuardedRamCirctSvAbi.RequireMatch(receipt.SystemVerilogText, receipt.Top, ports);
        var version = document.RootElement.GetProperty("versionToolAudit");
        var export = document.RootElement.GetProperty("exportToolAudit");
        ClockedParityExport.CheckAudit(version, Sha(receipt.VersionStdout));
        ClockedParityExport.CheckAudit(export, receipt.SystemVerilogSha256);
        ClockedParityExport.CheckInvocation(version, true, executable, receipt.Workspace, expected.MlirSha256);
        ClockedParityExport.CheckInvocation(export, false, executable, receipt.Workspace, expected.MlirSha256);

        byte[] canonical = Encode(receipt, token);
        ReadOnlySpan<byte> supplied = bytes;
        if (supplied.EndsWith("\r\n"u8)) supplied = supplied[..^2];
        else if (supplied.EndsWith("\n"u8)) supplied = supplied[..^1];
        if (!supplied.SequenceEqual(canonical)) throw Refuse("SV receipt is not canonical.");
        token.ThrowIfCancellationRequested();
        return (receipt, Encoding.UTF8.GetString(canonical));
    }

    private static byte[] Encode(Receipt receipt, CancellationToken token)
    {
        using var buffer = new BoundedCaptureStream(MaximumReceiptBytes, token);
        JsonSerializer.Serialize(buffer, receipt, JsonSerializerOptions.Web);
        return buffer.ToArray();
    }

    internal static string RequirePins(HardwareMlirModule mlir, Context context, CSharpHlsToolchainV1 toolchain,
        IReadOnlyDictionary<string, string> options)
    {
        string executable = options["--clocked-firtool"];
        if (toolchain.CirctExecutablePath != executable ||
            toolchain.CirctExecutableSha256 != CirctScalarCandidateEmitter.QualifiedExecutableSha256 ||
            options["--expected-hwir-sha256"] != context.HwirSha256 ||
            options["--expected-mlir-sha256"] != mlir.ContentDigest)
            throw Refuse("Request toolchain or independently pinned HWIR and MLIR differ.");
        return executable;
    }

    internal static async Task<string> RunAsync(HwValidatedDesign design, HardwareMlirModule mlir, Context context,
        Guid invocation, CSharpHlsToolchainV1 toolchain, string workspace,
        IReadOnlyDictionary<string, string> options, CancellationToken token)
    {
        string executable = RequirePins(mlir, context, toolchain, options);

        if (options.TryGetValue("--fixed-point-check-sv", out string? receiptPath))
        {
            byte[] retained = CpuWindowInspectCommand.ReadPinnedJson(receiptPath,
                options["--fixed-point-check-sv-sha256"], MaximumReceiptBytes, token);
            return Read(retained, design, context, executable, token).Json;
        }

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
                design, work, context.HwirSha256, mlir.ContentDigest, token).ConfigureAwait(false);
        }
        finally
        {
            Directory.Delete(work, recursive: false);
        }
        if (result.CanonicalHwirSha256 != design.CanonicalDigest ||
            result.MlirText != mlir.Text || result.MlirSha256 != mlir.ContentDigest ||
            result.VersionToolAudit is null || result.ExportToolAudit is null)
            throw Refuse("Unbound fixed-point SV export.");
        var receipt = new Receipt(Schema, "CandidateOnly", invocation, context, result.ModuleName,
            result.SystemVerilogText, result.SystemVerilogSha256, executable, result.CirctExecutableSha256,
            CirctScalarCandidateEmitter.QualifiedRelease, work, result.FirtoolVersionStdout,
            result.VersionToolAudit, result.ExportToolAudit, "NotRun", "NotRun", "NotRun");
        return Read(Encode(receipt, token), design, context, executable, token).Json;
    }
}
