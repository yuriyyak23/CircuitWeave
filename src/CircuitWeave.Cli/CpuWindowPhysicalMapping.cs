using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Orchestration;
using CircuitWeave.Orchestration.External;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal static partial class CpuWindowInspectCommand
{
    internal const int PhysicalMappingLimit = 32 * 1024;
    internal const int PhysicalMappingToolsLimit = 8 * 1024;
    internal sealed record MappingTool(string ExecutablePath, string ExecutableSha256);
    internal sealed record MappingTools(string Schema, Guid AttemptId, string ManifestSha256,
        string LibertySha256, MappingTool Yosys, MappingTool Abc);
    internal sealed record MappingSide(Guid CompilerInvocation, string RtlSha256, string PhysicalInputSha256,
        string MappedNetlistSha256, string WorkingDirectory, ToolAuditRecord Audit);
    internal sealed record MappingCapture(string Schema, Guid AttemptId, string ManifestSha256,
        string LibertySha256, string AbcExecutablePath, string AbcExecutableSha256,
        MappingSide Dedicated, MappingSide Shared);

    internal static MappingTools OpenMappingTools(byte[] bytes, string pin, CpuWindowCheckpointHandle checkpoint)
    {
        if (bytes.Length is < 1 or > PhysicalMappingToolsLimit || Convert.ToHexStringLower(SHA256.HashData(bytes)) != pin)
            throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-MAPPING", "Mapping tools differ from the independent pin.");
        var options = PhysicalInputOptions();
        options.MaxDepth = 16;
        try
        {
            var tools = JsonSerializer.Deserialize<MappingTools>(bytes, options);
            if (tools is not { Schema: "cw.cpu-window-mapping-tools/v1", Yosys: { } yosys, Abc: { } abc } ||
                tools.AttemptId != checkpoint.Pins.AttemptId || tools.ManifestSha256 != checkpoint.ManifestSha256 ||
                !ExternalTargetDescriptorAdapter.IsSha256(tools.LibertySha256) ||
                !ExternalTargetDescriptorAdapter.IsSha256(yosys.ExecutableSha256) ||
                !ExternalTargetDescriptorAdapter.IsSha256(abc.ExecutableSha256) ||
                !ClockedParityObservation.CanonicalLinuxPath(yosys.ExecutablePath) ||
                !ClockedParityObservation.CanonicalLinuxPath(abc.ExecutablePath) ||
                yosys.ExecutablePath == "/" || abc.ExecutablePath == "/" || yosys.ExecutablePath == abc.ExecutablePath)
                throw new JsonException("Invalid checkpoint, Liberty or mapping executable pins.");
            return tools;
        }
        catch (JsonException ex)
        {
            throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-MAPPING", ex.Message);
        }
    }

    internal static object CheckPhysicalMapping(byte[] bytes, string capturePin,
        CpuWindowPhysicalReportComparison comparison, CpuWindowPhysicalReportInput dedicated,
        string dedicatedInputSha256, CpuWindowPhysicalReportInput shared, string sharedInputSha256,
        CancellationToken token, byte[]? toolPinsBytes = null, string? toolPinsSha256 = null)
    {
        static void Require([System.Diagnostics.CodeAnalysis.DoesNotReturnIf(false)] bool condition, string reason)
        {
            if (!condition) throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-MAPPING", reason);
        }

        static string Hash(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));
        token.ThrowIfCancellationRequested();
        Require(bytes.Length is > 0 and <= PhysicalMappingLimit && Hash(bytes) == capturePin,
            "Mapping capture differs from the external pin.");
        var options = PhysicalInputOptions();
        options.MaxDepth = 16;
        MappingCapture capture;
        try
        {
            capture = JsonSerializer.Deserialize<MappingCapture>(bytes, options) ??
                throw new JsonException("Missing mapping capture.");
        }
        catch (JsonException ex)
        {
            throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-MAPPING", ex.Message);
        }
        MappingTools? tools = null;
        if (toolPinsBytes is not null || toolPinsSha256 is not null)
        {
            Require(toolPinsBytes is not null && toolPinsSha256 is not null && toolPinsSha256 != capturePin,
                "Mapping tools differ from the independent pin.");
            tools = OpenMappingTools(toolPinsBytes, toolPinsSha256, comparison.Checkpoint);
            Require(tools.LibertySha256 == capture.LibertySha256 &&
                tools.Abc.ExecutablePath == capture.AbcExecutablePath &&
                tools.Abc.ExecutableSha256 == capture.AbcExecutableSha256,
                "Attempt, library or declared ABC executable differs from the independent tool pins.");
        }
        Require(comparison.SharedMinusDedicated is not null &&
            capture.Schema == "cw.cpu-window-mapping-capture/v1" &&
            capture.AttemptId != Guid.Empty && capture.AttemptId == comparison.Checkpoint.Pins.AttemptId &&
            capture.ManifestSha256 == comparison.Checkpoint.ManifestSha256 &&
            ExternalTargetDescriptorAdapter.IsSha256(capture.LibertySha256) &&
            ExternalTargetDescriptorAdapter.IsSha256(capture.AbcExecutableSha256) &&
            capture.Dedicated is not null && capture.Shared is not null &&
            capture.Dedicated.Audit is not null && capture.Shared.Audit is not null &&
            ClockedParityObservation.CanonicalLinuxPath(capture.Dedicated.WorkingDirectory) &&
            ClockedParityObservation.CanonicalLinuxPath(capture.Shared.WorkingDirectory) &&
            capture.Dedicated.WorkingDirectory != "/" && capture.Shared.WorkingDirectory != "/" &&
            capture.Dedicated.WorkingDirectory != capture.Shared.WorkingDirectory &&
            capture.Dedicated.Audit.InputSha256 != capture.Shared.Audit.InputSha256,
            "Mapping must bind two distinct invocations to a complete physical pair.");

        object Validate(MappingSide side, CpuWindowPhysicalVariantReport checkedSide,
            CpuWindowPhysicalReportInput input, string inputSha)
        {
            token.ThrowIfCancellationRequested();
            var target = input.Target;
            var descriptor = target.Descriptor!;
            var profile = target.Sky130HdProfile!;
            var audit = side.Audit;
            var yosys = profile.ToolPins.Single(p => p.Id == "yosys");
            if (tools is not null)
                Require(tools.Yosys.ExecutablePath == yosys.ExecutablePath &&
                    tools.Yosys.ExecutableSha256 == yosys.Sha256,
                    "Yosys executable differs from the independent tool pins.");
            Require(checkedSide.Result.Receipt.Status == ExternalTargetImplementationStatus.ReportOnly &&
                side.CompilerInvocation == checkedSide.Variant.Invocation &&
                side.RtlSha256 == checkedSide.Variant.RtlSha256 &&
                side.PhysicalInputSha256 == inputSha &&
                side.MappedNetlistSha256 == target.NetlistDigest &&
                Hash(descriptor.Inputs["netlist"]) == side.MappedNetlistSha256 &&
                capture.LibertySha256 == target.TechnologyLibraryDigest &&
                Hash(descriptor.Inputs["liberty"]) == capture.LibertySha256 &&
                input.Chain!.Stages[0].StageId == "synth" &&
                input.Chain.Stages[0].ConsumedDigests["input-netlist"] == side.MappedNetlistSha256 &&
                audit.ToolId == "yosys" && audit.ExecutableSha256 == yosys.Sha256 &&
                audit.StdoutSha256 == side.MappedNetlistSha256 &&
                audit.ExitCode == 0 && !audit.OutputTruncated &&
                audit.DiagnosticCode == ToolBridgeDiagnosticCodes.Success && audit.ElapsedMilliseconds >= 0,
                "Mapping differs from the checked RTL, raw physical input, library or tool pins.");
            string replayed;
            try
            {
                replayed = ToolAuditReplay.Sky130HdMappingSuccessDigest(yosys.ExecutablePath, yosys.Sha256,
                    side.WorkingDirectory, side.RtlSha256, capture.LibertySha256, capture.AbcExecutablePath,
                    audit.StdoutSha256!, audit.StderrSha256!);
            }
            catch (ArgumentException ex)
            {
                throw new VerificationRefusal("FG-CPU-WINDOW-PHYSICAL-MAPPING", ex.Message);
            }
            Require(replayed == audit.DeterministicDigest, "Mapping audit differs from the fixed invocation.");
            return new
            {
                compilerInvocation = side.CompilerInvocation, rtlSha256 = side.RtlSha256,
                physicalInputSha256 = side.PhysicalInputSha256, mappedNetlistSha256 = side.MappedNetlistSha256,
                auditSha256 = replayed
            };
        }

        return new
        {
            captureSha256 = capturePin, libertySha256 = capture.LibertySha256,
            abcExecutablePath = capture.AbcExecutablePath, abcExecutableSha256 = capture.AbcExecutableSha256,
            dedicated = Validate(capture.Dedicated, comparison.Dedicated, dedicated, dedicatedInputSha256),
            shared = Validate(capture.Shared, comparison.Shared, shared, sharedInputSha256)
        };
    }
}
