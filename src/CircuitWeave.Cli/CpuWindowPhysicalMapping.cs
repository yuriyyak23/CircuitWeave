using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Orchestration.External;
using CircuitWeave.ToolBridge;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal static partial class CpuWindowInspectCommand
{
    internal const int PhysicalMappingLimit = 32 * 1024;
    private sealed record MappingSide(Guid CompilerInvocation, string RtlSha256, string PhysicalInputSha256,
        string MappedNetlistSha256, string WorkingDirectory, ToolAuditRecord Audit);
    private sealed record MappingCapture(string Schema, Guid AttemptId, string ManifestSha256,
        string LibertySha256, string AbcExecutablePath, string AbcExecutableSha256,
        MappingSide Dedicated, MappingSide Shared);

    internal static object CheckPhysicalMapping(byte[] bytes, string capturePin,
        CpuWindowPhysicalReportComparison comparison, CpuWindowPhysicalReportInput dedicated,
        string dedicatedInputSha256, CpuWindowPhysicalReportInput shared, string sharedInputSha256,
        CancellationToken token)
    {
        static void Require(bool condition, string reason)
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
        Require(comparison.SharedMinusDedicated is not null &&
            capture.Schema == "cw.cpu-window-mapping-capture/v1" &&
            capture.AttemptId != Guid.Empty && capture.AttemptId == comparison.Checkpoint.Pins.AttemptId &&
            capture.ManifestSha256 == comparison.Checkpoint.ManifestSha256 &&
            ExternalTargetDescriptorAdapter.IsSha256(capture.LibertySha256) &&
            ExternalTargetDescriptorAdapter.IsSha256(capture.AbcExecutableSha256) &&
            capture.Dedicated is not null && capture.Shared is not null &&
            capture.Dedicated.Audit is not null && capture.Shared.Audit is not null &&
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
