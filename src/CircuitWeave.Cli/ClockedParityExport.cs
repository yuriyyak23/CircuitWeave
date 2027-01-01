using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Cli;

/// <summary>Reopens the exact pinned clocked export for candidate-only comparison.</summary>
internal static class ClockedParityExport
{
    private const int MaximumArtifactBytes = 8 * 1024 * 1024;
    private const int MaximumCirctBytes = 1_048_576;

    internal static HwValidatedDesign Open(JsonElement export)
    {
        try
        {
            Require(export.ValueKind == JsonValueKind.Object && export.EnumerateObject().Select(p => p.Name)
                .Distinct(StringComparer.Ordinal).Count() == export.EnumerateObject().Count(), "Duplicate export fields.");
            string schema = Text(export, "schema");
            bool audited = schema == "circuitweave.clocked-circt-sv-result/v2";
            Require((audited || schema == "circuitweave.clocked-circt-sv-result/v1") &&
                Text(export, "status") == "CandidateOnly" &&
                Text(export, "publication") == "NotRun" && Text(export, "verification") == "NotRun" &&
                Text(export, "release") == CirctScalarCandidateEmitter.QualifiedRelease &&
                Text(export, "circtExecutableSha256") == CirctScalarCandidateEmitter.QualifiedExecutableSha256,
                "Unsupported export profile or tool identity.");

            Require(Digest(export, "requestSha256") == Digest(export, "inputRequestSha256"),
                "Export request pin differs from the admitted input.");
            Require(Digest(export, "snapshotSha256") == Digest(export, "inputSnapshotSha256"),
                "Export snapshot pin differs from the admitted input.");
            _ = Digest(export, "producerImageSha256");
            _ = Digest(export, "producerSourceSnapshotSha256");
            bool guardedRam = export.TryGetProperty("guardedRam", out var ram);
            if (guardedRam)
            {
                Require(audited && !export.TryGetProperty("liveStep", out _) && ram.ValueKind == JsonValueKind.Object &&
                    ram.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() == 5 &&
                    ram.EnumerateObject().Count() == 5 &&
                    Text(ram, "schema") == "circuitweave.ram-guarded-circt-context/v1" &&
                    Text(ram, "side") is "shared" or "separate", "Invalid guarded RAM CIRCT context.");
                _ = Digest(ram, "mlirReportSha256");
                _ = Digest(ram, "pairPinsSha256");
                _ = Digest(ram, "vectorsSha256");
            }
            if (export.TryGetProperty("liveStep", out var liveStep))
            {
                Require(audited && liveStep.ValueKind == JsonValueKind.Object &&
                    liveStep.EnumerateObject().Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() == 6 &&
                    liveStep.EnumerateObject().Count() == 6 &&
                    Text(liveStep, "schema") == "circuitweave.live-step-circt-context/v1" &&
                    liveStep.GetProperty("attemptId").GetGuid() != Guid.Empty &&
                    CircuitWeave.Verification.IndependentLadder.LiveCpuStepReplay.SupportsBusProfile(Text(liveStep, "profile")),
                    "Invalid live Step CIRCT context.");
                _ = Digest(liveStep, "cpuInputSha256");
                _ = Digest(liveStep, "expectationSha256");
                _ = Digest(liveStep, "planSha256");
            }

            byte[] hwir = Bytes(export, "hwirBytes", MaximumArtifactBytes);
            byte[] native = Bytes(export, "nativeRtlBytes", MaximumArtifactBytes);
            byte[] circt = Bytes(export, "circtRtlBytes", MaximumCirctBytes);
            Require(Sha(hwir) == Digest(export, "hwirSha256") &&
                Sha(native) == Digest(export, "rtlSha256") &&
                Sha(circt) == Digest(export, "systemVerilogSha256"), "Export artifact pin differs.");
            string mlir = Text(export, "mlirText", MaximumArtifactBytes);
            string mlirSha = Digest(export, "mlirSha256");
            Require(Sha(Encoding.UTF8.GetBytes(mlir)) == mlirSha, "MLIR pin differs.");

            Require(Digest(export.GetProperty("versionToolAudit"), "inputSha256") !=
                Digest(export.GetProperty("exportToolAudit"), "inputSha256"), "Reused tool invocation.");
            CheckAudit(export.GetProperty("versionToolAudit"), null);
            CheckAudit(export.GetProperty("exportToolAudit"), Sha(circt));
            if (audited)
            {
                string executable = Text(export, "firtoolPath");
                string workspace = Text(export, "firtoolWorkingDirectory");
                Require(ClockedParityObservation.CanonicalLinuxPath(executable) && executable != "/" &&
                    ClockedParityObservation.CanonicalLinuxPath(workspace) && executable != workspace,
                    "Invalid firtool invocation paths.");
                string versionStdout = Text(export, "firtoolVersionStdout", 16_384);
                Require(versionStdout.Split('\n').Any(line => line.TrimEnd('\r') == "CIRCT " + CirctScalarCandidateEmitter.QualifiedRelease),
                    "Unqualified firtool version banner.");
                string versionSha = Sha(new UTF8Encoding(false, true).GetBytes(versionStdout));
                JsonElement versionAudit = export.GetProperty("versionToolAudit");
                JsonElement exportAudit = export.GetProperty("exportToolAudit");
                Require(Digest(versionAudit, "stdoutSha256") == versionSha, "Version stdout pin differs.");
                CheckInvocation(versionAudit, true, executable, workspace, mlirSha);
                CheckInvocation(exportAudit, false, executable, workspace, mlirSha);
            }
            else
            {
                Require(!export.TryGetProperty("firtoolPath", out _) && !export.TryGetProperty("firtoolWorkingDirectory", out _) &&
                    !export.TryGetProperty("firtoolVersionStdout", out _), "Mixed v1 and v2 audit fields.");
            }

            var codec = new CanonicalHwirSerializer();
            HwDesign design = codec.Deserialize(hwir);
            HwValidationResult check = new FailClosedHardwareIrValidator().Validate(design);
            Require(check.Accepted && check.Validated is not null, "HWIR validation refused.");
            HwValidatedDesign validated = check.Validated!;
            Require(validated.CanonicalDigest == Digest(export, "canonicalDigest") &&
                codec.Serialize(validated).AsSpan().SequenceEqual(hwir), "Canonical HWIR differs.");
            bool transaction = design.Toolchain.HardwareLanguageProfile == HwClockedProfiles.TransactionFsm;
            Require(design.Modules is [var module] && module.Name == Text(export, "moduleName") &&
                (transaction ? audited && guardedRam && validated.TransactionFsm is not null :
                    !guardedRam && design.Toolchain.HardwareLanguageProfile is "hwp-clocked-sync-enable-v1" or HwClockedProfiles.PerRegisterReset),
                "Unsupported clocked design.");

            // The canonical codec sorts ports. Both exporters preserve the original
            // interface order, recoverable from the native header and checked below
            // by a full byte-for-byte regeneration of both native SV and MLIR.
            HwModule original = design.Modules.Single();
            string nativeText = new UTF8Encoding(false, true).GetString(native);
            string[] lines = nativeText.Split('\n', 4);
            Require(lines.Length >= 4, "Missing native header.");
            Match header = Regex.Match(lines[2], @"^module ([a-zA-Z_][a-zA-Z0-9_]*)\((.*)\);$",
                RegexOptions.CultureInvariant);
            Require(header.Success && header.Groups[1].Value == original.Name, "Native module header differs.");
            Dictionary<string, HwPortContract> byName = original.Ports.ToDictionary(p => p.Name, StringComparer.Ordinal);
            string[] declarations = header.Groups[2].Value.Split(", ", StringSplitOptions.None);
            Require(declarations.Length == byName.Count, "Native interface size differs.");
            List<HwPortContract> ports = [];
            foreach (string declaration in declarations)
            {
                Match match = Regex.Match(declaration, @"^(input|output) logic (?:\[([0-9]+):0\] )?([a-zA-Z_][a-zA-Z0-9_]*)$",
                    RegexOptions.CultureInvariant);
                Require(match.Success, "Malformed native declaration.");
                Require(byName.Remove(match.Groups[3].Value, out var port),
                    "Unknown or repeated native port.");
                HwPortContract current = port!;
                Require(match.Groups[1].Value == (current.Direction == HwPortDirection.Output ? "output" : "input") &&
                    (match.Groups[2].Success ? match.Groups[2].Value : "0") ==
                        (current.Type.Width - 1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                    "Native port direction or width differs.");
                ports.Add(current);
            }
            Require(byName.Count == 0, "Incomplete native interface.");
            HwModule reordered = original with { Ports = ports, Contract = original.Contract! with { Ports = ports } };
            validated = validated with { Design = design with { Modules = [reordered] } };

            var lowerer = new CirctMlirLowerer();
            HardwareMlirModule rebuilt = lowerer.LowerToMlir(validated,
                new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>()));
            Require(rebuilt.Text == mlir && rebuilt.ContentDigest == mlirSha, "Recomputed MLIR differs.");
            // The pinned export writer runs on Linux, including when inspected on Windows.
            string rebuiltNative = new ClockedRegisterSystemVerilogEmitter().Emit(validated);
            Require(Encoding.UTF8.GetBytes(rebuiltNative.ReplaceLineEndings("\n")).AsSpan().SequenceEqual(native), "Recomputed native SV differs.");
            string circtText = new UTF8Encoding(false, true).GetString(circt);
            Require(CirctScalarCandidateEmitter.HasExpectedClockedModule(circtText, original.Name),
                "CIRCT SV module differs.");
            return validated;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or KeyNotFoundException or
            FormatException or ArgumentException or CirctScalarCandidateException)
        {
            throw new InvalidDataException("Invalid clocked export.", ex);
        }
    }

    internal static void CheckAudit(JsonElement audit, string? stdoutSha)
    {
        Require(audit.ValueKind == JsonValueKind.Object && audit.EnumerateObject().Select(p => p.Name)
            .Distinct(StringComparer.Ordinal).Count() == audit.EnumerateObject().Count(), "Duplicate tool audit fields.");
        Require(Text(audit, "toolId") == "firtool" &&
            Digest(audit, "executableSha256") == CirctScalarCandidateEmitter.QualifiedExecutableSha256 &&
            audit.GetProperty("exitCode").GetInt32() == 0 &&
            !audit.GetProperty("outputTruncated").GetBoolean() &&
            Text(audit, "diagnosticCode") == ToolBridgeDiagnosticCodes.Success &&
            (stdoutSha is null || Digest(audit, "stdoutSha256") == stdoutSha),
            "Tool audit differs.");
        _ = Digest(audit, "inputSha256");
        _ = Digest(audit, "stdoutSha256");
        _ = Digest(audit, "stderrSha256");
        ToolAuditRecord record = audit.Deserialize<ToolAuditRecord>(JsonSerializerOptions.Web)
            ?? throw new InvalidDataException("Missing tool audit.");
        Require(record.DeterministicDigest == Digest(audit, "deterministicDigest"), "Tool audit digest differs.");
    }

    internal static void CheckInvocation(JsonElement audit, bool version, string executable, string workspace, string mlirSha)
    {
        string replayed = CirctScalarCandidateEmitter.ReplayClockedAudit(version, executable, workspace, mlirSha,
            Digest(audit, "stdoutSha256"), Digest(audit, "stderrSha256"));
        Require(replayed == Digest(audit, "deterministicDigest"), "Firtool invocation differs from its pinned plan.");
    }

    private static byte[] Bytes(JsonElement element, string property, int limit)
    {
        string value = Text(element, property, checked((limit + 2) / 3 * 4));
        byte[] bytes = Convert.FromBase64String(value);
        Require(bytes.Length is > 0 && bytes.Length <= limit && Convert.ToBase64String(bytes) == value,
            "Invalid base64 artifact.");
        return bytes;
    }

    private static string Text(JsonElement element, string property, int limit = 4096)
    {
        string? value = element.GetProperty(property).GetString();
        Require(value is { Length: > 0 } && value.Length <= limit, "Missing or oversized " + property + ".");
        return value!;
    }

    private static string Digest(JsonElement element, string property)
    {
        string value = Text(element, property, 64);
        Require(value.Length == 64 && value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'),
            "Invalid SHA-256 pin.");
        return value;
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void Require(bool condition, string reason)
    {
        if (!condition) throw new InvalidDataException(reason);
    }
}
