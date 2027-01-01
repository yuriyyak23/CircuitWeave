using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Orchestration;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.IndependentLadder;
using static CircuitWeave.Cli.CpuWindowInspectCommand;

namespace CircuitWeave.Cli;

public sealed record CpuWindowMappedSide(CpuWindowVariantPins Variant, string WorkingDirectory,
    string MappedNetlistSha256, ImmutableArray<byte> MappedNetlist, ToolAuditRecord Audit);

/// <summary>Unqualified mapping outputs for the exact retained CPU RTL pair.</summary>
public sealed record CpuWindowMappedPair(CpuWindowCheckpointHandle Checkpoint, string MappingToolsSha256,
    CpuWindowMappedSide Dedicated, CpuWindowMappedSide Shared);

public sealed partial class CSharpHlsCompileService
{
    // EXT12 accepts at most this many bytes for a single netlist or Liberty.
    private const int CpuMappingInputLimit = 4 * 1024 * 1024;
    private static VerificationRefusal MappingRefuse(string reason) =>
        new("FG-CPU-WINDOW-PHYSICAL-MAPPING", reason);

    /// <summary>Runs the pinned mapping script in each approved Linux workspace.</summary>
    public static async Task<CpuWindowMappedPair> CaptureRetainedCpuWindowMappedNetlistsAsync(
        CompilerStageStore store, string manifestSha256, CpuWindowCheckpointPins expected,
        string mappingToolsPath, string mappingToolsSha256, string dedicatedWorkspace, string sharedWorkspace,
        IHardwareToolBridge approvedBridge, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(approvedBridge);
        token.ThrowIfCancellationRequested();
        if (!OperatingSystem.IsLinux() || !ClockedParityObservation.CanonicalLinuxPath(dedicatedWorkspace) ||
            !ClockedParityObservation.CanonicalLinuxPath(sharedWorkspace) ||
            dedicatedWorkspace == "/" || sharedWorkspace == "/" || dedicatedWorkspace == sharedWorkspace)
            throw MappingRefuse("Expected two distinct canonical workspaces on the approved Linux host.");

        var checkpoint = OpenScheduledCpuWindowCheckpoint(store, manifestSha256, expected, token);
        byte[] toolsBytes = ReadPinnedJson(mappingToolsPath, mappingToolsSha256, PhysicalMappingToolsLimit, token);
        var tools = OpenMappingTools(toolsBytes, mappingToolsSha256, checkpoint.Handle);

        void CheckInputs(CpuWindowVariantPins side, string workspace)
        {
            _ = ReadPinnedJson(Path.Combine(workspace, $"rtl_{side.RtlSha256}.sv"),
                side.RtlSha256, 8 * 1024 * 1024, token);
            _ = ReadPinnedJson(Path.Combine(workspace, $"lib_{tools.LibertySha256}.lib"),
                tools.LibertySha256, CpuMappingInputLimit, token);
        }

        CheckInputs(expected.Dedicated, dedicatedWorkspace);
        CheckInputs(expected.Shared, sharedWorkspace);
        async Task<CpuWindowMappedSide> Map(CpuWindowVariantPins side, string workspace)
        {
            var invocation = ToolAuditReplay.Sky130HdMappingInvocation(workspace, side.RtlSha256,
                tools.LibertySha256, tools.Abc.ExecutablePath);
            CheckInputs(side, workspace);
            await ToolAuditReplay.RequirePinnedSky130HdAbcAsync(
                tools.Abc.ExecutablePath, tools.Abc.ExecutableSha256, token).ConfigureAwait(false);
            var result = await approvedBridge.InvokeAsync(invocation, token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (!result.Succeeded || result.ToolId != "yosys" ||
                result.ExecutableSha256 != tools.Yosys.ExecutableSha256 ||
                result.Audit is not { DiagnosticCode: ToolBridgeDiagnosticCodes.Success, ElapsedMilliseconds: >= 0 } audit ||
                result.StandardOutput is null || result.StandardError is null)
                throw MappingRefuse("Mapping did not return a successful pinned Yosys result and audit.");
            var utf8 = new UTF8Encoding(false, true);
            int netlistBytes = utf8.GetByteCount(result.StandardOutput);
            if (netlistBytes is < 1 or > CpuMappingInputLimit ||
                result.StandardError.Length > invocation.MaxCapturedCharacters)
                throw MappingRefuse("Mapped netlist or diagnostics exceed their bounds.");
            byte[] netlist = utf8.GetBytes(result.StandardOutput);
            string netlistSha = Convert.ToHexStringLower(SHA256.HashData(netlist));
            string stderrSha = Convert.ToHexStringLower(SHA256.HashData(utf8.GetBytes(result.StandardError)));
            string auditSha = ToolAuditReplay.Sky130HdMappingSuccessDigest(tools.Yosys.ExecutablePath,
                tools.Yosys.ExecutableSha256, workspace, side.RtlSha256, tools.LibertySha256,
                tools.Abc.ExecutablePath, netlistSha, stderrSha);
            if (audit.DeterministicDigest != auditSha)
                throw MappingRefuse("Yosys audit differs from the exact invocation and output bytes.");
            await ToolAuditReplay.RequirePinnedSky130HdAbcAsync(
                tools.Abc.ExecutablePath, tools.Abc.ExecutableSha256, token).ConfigureAwait(false);
            CheckInputs(side, workspace);
            return new(side, workspace, netlistSha, ImmutableArray.CreateRange(netlist), audit);
        }

        var dedicated = await Map(expected.Dedicated, dedicatedWorkspace).ConfigureAwait(false);
        var shared = await Map(expected.Shared, sharedWorkspace).ConfigureAwait(false);
        CpuWindowCheckpointStore.Recheck(store, manifestSha256, token);
        return new(checkpoint.Handle, mappingToolsSha256, dedicated, shared);
    }

    /// <summary>Joins mapping outputs to physical report bytes and checks the capture with the cold reader.</summary>
    public static byte[] BindRetainedCpuWindowMappedReports(CompilerStageStore store, string manifestSha256,
        CpuWindowCheckpointPins expected, CpuWindowMappedPair mapped, string mappingToolsPath, string mappingToolsSha256,
        string dedicatedPhysicalPath, string dedicatedPhysicalSha256, string sharedPhysicalPath,
        string sharedPhysicalSha256, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(mapped);
        token.ThrowIfCancellationRequested();
        var dedicated = ReadPhysical(dedicatedPhysicalPath, dedicatedPhysicalSha256, token);
        var shared = ReadPhysical(sharedPhysicalPath, sharedPhysicalSha256, token);
        var comparison = CompareRetainedCpuWindowPhysicalReports(store, manifestSha256, expected, dedicated, shared, token);
        if (mapped.Checkpoint != comparison.Checkpoint || mapped.MappingToolsSha256 != mappingToolsSha256)
            throw MappingRefuse("Mapped pair belongs to a different checkpoint or mapping tools manifest.");
        byte[] toolsBytes = ReadPinnedJson(mappingToolsPath, mappingToolsSha256, PhysicalMappingToolsLimit, token);
        var tools = OpenMappingTools(toolsBytes, mappingToolsSha256, comparison.Checkpoint);

        static MappingSide Bind(CpuWindowMappedSide mappedSide, CpuWindowVariantPins variant,
            CpuWindowPhysicalReportInput physical, string physicalSha)
        {
            if (mappedSide is null || mappedSide.Variant != variant || mappedSide.MappedNetlist.IsDefaultOrEmpty ||
                !mappedSide.MappedNetlist.AsSpan().SequenceEqual(physical.Target.Descriptor!.Inputs["netlist"]))
                throw MappingRefuse("Physical report input differs from the captured mapped netlist.");
            return new(variant.Invocation, variant.RtlSha256, physicalSha, mappedSide.MappedNetlistSha256,
                mappedSide.WorkingDirectory, mappedSide.Audit);
        }

        var capture = new MappingCapture("cw.cpu-window-mapping-capture/v1", expected.AttemptId, manifestSha256,
            tools.LibertySha256, tools.Abc.ExecutablePath, tools.Abc.ExecutableSha256,
            Bind(mapped.Dedicated, expected.Dedicated, dedicated, dedicatedPhysicalSha256),
            Bind(mapped.Shared, expected.Shared, shared, sharedPhysicalSha256));
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(capture, PhysicalInputOptions());
        string pin = Convert.ToHexStringLower(SHA256.HashData(bytes));
        _ = CheckPhysicalMapping(bytes, pin, comparison, dedicated, dedicatedPhysicalSha256,
            shared, sharedPhysicalSha256, token, toolsBytes, mappingToolsSha256);
        CpuWindowCheckpointStore.Recheck(store, manifestSha256, token);
        return bytes;
    }
}
