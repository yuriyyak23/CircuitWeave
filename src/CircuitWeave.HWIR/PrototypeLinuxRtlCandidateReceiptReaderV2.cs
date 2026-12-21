using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.HWIR;

/// <summary>Independent dynamic pins required to structurally bind a raw Linux Prototype receipt.</summary>
public sealed record PrototypeLinuxRtlCandidateReceiptExpectedPinsV2(
    string RunId,
    string RequestSha256,
    string InvocationSha256,
    string SourceSha256,
    string SelectedSymbolSha256,
    string MlirSha256,
    long MlirBytes,
    string ToolchainPackageArchiveSha256,
    string EmitterSha256,
    string BubblewrapSha256,
    string LauncherSha256,
    string OutputSha256,
    long OutputBytes,
    string StdoutSha256,
    string StderrSha256,
    string CgroupPath,
    string CpuMax,
    string MemoryMax,
    string PidsMax,
    string MemorySwapMax,
    string ProfileSha256,
    IReadOnlyList<string> ProvenanceGaps);

/// <summary>Parsed raw receipt fields. This is diagnostic structure, not emitter authentication.</summary>
public sealed record PrototypeLinuxRtlCandidateReceiptParsedV2(
    string RunId, string RequestSha256, string InvocationSha256, string SourceSha256,
    string SelectedSymbolSha256, string MlirSha256, long MlirBytes,
    string ToolchainPackageArchiveSha256, string EmitterSha256, string BubblewrapSha256,
    string LauncherSha256, string OutputFile, string OutputSha256, long OutputBytes,
    string StdoutSha256, string StderrSha256, int ExitCode, string CgroupPath,
    string CpuMax, string MemoryMax, string PidsMax, string MemorySwapMax,
    string ProfileSha256, IReadOnlyList<string> ProvenanceGaps);

/// <summary>
/// Bounded parser result. StructuralBindingMatched never implies authentication or admission.
/// </summary>
public sealed record PrototypeLinuxRtlCandidateReceiptReadResultV2(
    bool StructuralBindingMatched,
    string? Disposition,
    string Admission,
    bool AuthenticationEstablished,
    PrototypeLinuxRtlCandidateReceiptParsedV2? Receipt,
    string? Code,
    string? Reason);

/// <summary>
/// Read-only, standalone parser for the raw Linux emitter receipt. It is intentionally separate
/// from the Prototype project-bundle v2 reader and has no path to strict validation or publishing.
/// </summary>
public static class PrototypeLinuxRtlCandidateReceiptReaderV2
{
    /// <summary>Raw Linux RTL CandidateOnly receipt schema identifier.</summary>
    public const string Schema = "circuitweave.linux-rtl-candidate-receipt/v2";
    /// <summary>Stable code returned for any malformed, mismatched, or unsupported receipt.</summary>
    public const string RefusalCode = "HWI0430";
    private const int MaximumReceiptBytes = 64 * 1024;
    private const int MaximumDepth = 8;
    private const long MaximumMlirBytes = 4 * 1024 * 1024;
    private const long MaximumOutputBytes = 16 * 1024 * 1024;

    private static readonly string[] ReceiptProperties =
    [
        "schema", "qualification", "requestedMode", "effectiveMode", "runId",
        "requestSha256", "invocationSha256", "sourceSha256", "selectedSymbolSha256",
        "mlirSha256", "mlirBytes", "toolchainPackageArchiveSha256", "emitterSha256",
        "bubblewrapSha256", "launcherSha256", "outputFile", "outputSha256", "outputBytes",
        "stdoutSha256", "stderrSha256", "exitCode", "cgroupPath", "cpuMax", "memoryMax",
        "pidsMax", "memorySwapMax", "cgroupCleanup", "isolation", "profileStatus",
        "profileSha256", "provenanceGaps"
    ];

    /// <summary>Parses bounded raw receipt bytes and compares all variable values to independent pins.</summary>
    public static PrototypeLinuxRtlCandidateReceiptReadResultV2 Read(
        ReadOnlySpan<byte> receiptBytes,
        PrototypeLinuxRtlCandidateReceiptExpectedPinsV2? expectedPins)
    {
        try
        {
            if (expectedPins is null) throw new ReceiptRefusal("Expected pins are required.");
            if (receiptBytes.Length is < 1 or > MaximumReceiptBytes)
                throw new ReceiptRefusal("Receipt size is outside bounds.");
            ValidateExpectedPins(expectedPins);

            using JsonDocument document = JsonDocument.Parse(receiptBytes.ToArray(), new JsonDocumentOptions
            {
                MaxDepth = MaximumDepth,
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
            JsonElement root = document.RootElement;
            RequireExactProperties(root, ReceiptProperties);

            string schema = String(root, "schema");
            string qualification = String(root, "qualification");
            string requestedMode = String(root, "requestedMode");
            string effectiveMode = String(root, "effectiveMode");
            if (schema != Schema || qualification != "CandidateOnly" ||
                requestedMode != "Prototype" || effectiveMode != "Prototype")
                throw new ReceiptRefusal("Schema, qualification, or explicit mode is unsupported.");

            string runId = String(root, "runId");
            string requestSha = Hash(root, "requestSha256");
            string invocationSha = Hash(root, "invocationSha256");
            string sourceSha = Hash(root, "sourceSha256");
            string symbolSha = Hash(root, "selectedSymbolSha256");
            string mlirSha = Hash(root, "mlirSha256");
            long mlirBytes = Int64(root, "mlirBytes");
            string archiveSha = Hash(root, "toolchainPackageArchiveSha256");
            string emitterSha = Hash(root, "emitterSha256");
            string bubblewrapSha = Hash(root, "bubblewrapSha256");
            string launcherSha = Hash(root, "launcherSha256");
            string outputFile = String(root, "outputFile");
            string outputSha = Hash(root, "outputSha256");
            long outputBytes = Int64(root, "outputBytes");
            string stdoutSha = Hash(root, "stdoutSha256");
            string stderrSha = Hash(root, "stderrSha256");
            int exitCode = Int32(root, "exitCode");
            string cgroupPath = String(root, "cgroupPath");
            string cpuMax = String(root, "cpuMax");
            string memoryMax = String(root, "memoryMax");
            string pidsMax = String(root, "pidsMax");
            string memorySwapMax = String(root, "memorySwapMax");
            string cleanup = String(root, "cgroupCleanup");
            string isolation = String(root, "isolation");
            string profileStatus = String(root, "profileStatus");
            string profileSha = Hash(root, "profileSha256");
            string[] provenanceGaps = ReadProvenanceGaps(root);

            if (outputFile != "candidate.sv" || cleanup != "PopulatedZeroAndRemoved" ||
                isolation != "cgroup-v2+bubblewrap" || profileStatus != "Proposed" || exitCode != 0)
                throw new ReceiptRefusal("Receipt violates a fixed candidate-only result invariant.");
            if (mlirBytes is < 1 or > MaximumMlirBytes || outputBytes is < 1 or > MaximumOutputBytes)
                throw new ReceiptRefusal("MLIR or output size is outside bounds.");
            ValidateCgroupPath(cgroupPath);
            ValidateResourceValue(cpuMax);
            ValidateResourceValue(memoryMax);
            ValidateResourceValue(pidsMax);
            ValidateResourceValue(memorySwapMax);
            ValidateCgroupBudgets(cpuMax, memoryMax, pidsMax, memorySwapMax);

            if (runId != expectedPins.RunId || requestSha != expectedPins.RequestSha256 ||
                invocationSha != expectedPins.InvocationSha256 || sourceSha != expectedPins.SourceSha256 ||
                symbolSha != expectedPins.SelectedSymbolSha256 || mlirSha != expectedPins.MlirSha256 ||
                mlirBytes != expectedPins.MlirBytes || archiveSha != expectedPins.ToolchainPackageArchiveSha256 ||
                emitterSha != expectedPins.EmitterSha256 || bubblewrapSha != expectedPins.BubblewrapSha256 ||
                launcherSha != expectedPins.LauncherSha256 || outputSha != expectedPins.OutputSha256 ||
                outputBytes != expectedPins.OutputBytes || stdoutSha != expectedPins.StdoutSha256 ||
                stderrSha != expectedPins.StderrSha256 || cgroupPath != expectedPins.CgroupPath ||
                cpuMax != expectedPins.CpuMax || memoryMax != expectedPins.MemoryMax ||
                pidsMax != expectedPins.PidsMax || memorySwapMax != expectedPins.MemorySwapMax ||
                profileSha != expectedPins.ProfileSha256 ||
                !provenanceGaps.SequenceEqual(expectedPins.ProvenanceGaps, StringComparer.Ordinal))
                throw new ReceiptRefusal("Receipt fields differ from independent expected pins.");

            PrototypeLinuxRtlCandidateReceiptParsedV2 parsed = new PrototypeLinuxRtlCandidateReceiptParsedV2(runId, requestSha,
                invocationSha, sourceSha, symbolSha, mlirSha, mlirBytes, archiveSha, emitterSha,
                bubblewrapSha, launcherSha, outputFile, outputSha, outputBytes, stdoutSha,
                stderrSha, exitCode, cgroupPath, cpuMax, memoryMax, pidsMax, memorySwapMax,
                profileSha, provenanceGaps);
            return new(true, "CandidateOnly", "NotAdmitted", false, parsed, null, null);
        }
        catch (ReceiptRefusal refusal)
        {
            return Refused(refusal.Message);
        }
        catch (Exception error) when (error is JsonException or FormatException or InvalidOperationException or OverflowException or ArgumentException or NullReferenceException)
        {
            return Refused("Malformed receipt.");
        }
    }

    private static void ValidateExpectedPins(PrototypeLinuxRtlCandidateReceiptExpectedPinsV2 pins)
    {
        if (pins.RunId is null || pins.RunId.Length is < 1 or > 128 ||
            pins.RunId.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '_' or '.' or '-')))
            throw new ReceiptRefusal("Expected run id is invalid.");
        foreach (string digest in new[] { pins.RequestSha256, pins.InvocationSha256, pins.SourceSha256,
                     pins.SelectedSymbolSha256, pins.MlirSha256, pins.ToolchainPackageArchiveSha256,
                     pins.EmitterSha256, pins.BubblewrapSha256, pins.LauncherSha256, pins.OutputSha256,
                     pins.StdoutSha256, pins.StderrSha256, pins.ProfileSha256 })
            RequireLowerSha(digest);
        if (pins.MlirBytes is < 1 or > MaximumMlirBytes || pins.OutputBytes is < 1 or > MaximumOutputBytes)
            throw new ReceiptRefusal("Expected byte counts are outside bounds.");
        ValidateCgroupPath(pins.CgroupPath);
        ValidateResourceValue(pins.CpuMax);
        ValidateResourceValue(pins.MemoryMax);
        ValidateResourceValue(pins.PidsMax);
        ValidateResourceValue(pins.MemorySwapMax);
        ValidateCgroupBudgets(pins.CpuMax, pins.MemoryMax, pins.PidsMax, pins.MemorySwapMax);
        ValidateGaps(pins.ProvenanceGaps);
    }

    private static string[] ReadProvenanceGaps(JsonElement root)
    {
        JsonElement element = Property(root, "provenanceGaps");
        if (element.ValueKind != JsonValueKind.Array || element.GetArrayLength() is < 1 or > 16)
            throw new ReceiptRefusal("Provenance gap count is outside bounds.");
        string[] gaps = element.EnumerateArray().Select(value =>
        {
            if (value.ValueKind != JsonValueKind.String) throw new ReceiptRefusal("Provenance gap must be a string.");
            return value.GetString()!;
        }).ToArray();
        ValidateGaps(gaps);
        return gaps;
    }

    private static void ValidateGaps(IReadOnlyList<string> gaps)
    {
        if (gaps is null || gaps.Count is < 1 or > 16 || gaps.Any(gap =>
                string.IsNullOrWhiteSpace(gap) || gap.Length > 256 || gap.Any(char.IsControl)) ||
            gaps.Distinct(StringComparer.Ordinal).Count() != gaps.Count)
            throw new ReceiptRefusal("Provenance gaps must be bounded, nonempty, and unique.");
    }

    private static void ValidateCgroupPath(string path)
    {
        if (path is null || path.Length is < 1 or > 4096 || !path.StartsWith("/sys/fs/cgroup/cw.slice/", StringComparison.Ordinal) ||
            path.Contains('\\') || path.Contains(':') || path.Any(char.IsControl) ||
            path.Split('/').Any(part => part is "." or "..") || path.Contains("//", StringComparison.Ordinal) ||
            path.Any(character => !(char.IsAsciiLetterOrDigit(character) || character is '/' or '.' or '_' or '-')) ||
            path.EndsWith("/", StringComparison.Ordinal))
            throw new ReceiptRefusal("Cgroup path is not a bounded absolute cgroup path.");
    }

    private static void ValidateResourceValue(string value)
    {
        if (value is null || value.Length is < 1 or > 64 || value.Any(character => character is < (char)0x20 or > (char)0x7e))
            throw new ReceiptRefusal("Resource value is not bounded printable ASCII.");
    }

    private static void ValidateCgroupBudgets(string cpuMax, string memoryMax, string pidsMax, string memorySwapMax)
    {
        string[] cpu = cpuMax.Split(' ', StringSplitOptions.None);
        if (cpuMax.Length > 64 || cpu.Length != 2 || !CanonicalPositiveLong(cpu[0], out long quota) || !CanonicalPositiveLong(cpu[1], out long period) ||
            quota is < 1_000 or > 100_000 || period is < 10_000 or > 1_000_000)
            throw new ReceiptRefusal("cpu.max does not match the bounded profile range.");
        if (memoryMax.Length > 32 || !CanonicalPositiveLong(memoryMax, out long memory) || memory is < 16_777_216 or > 2_147_483_648)
            throw new ReceiptRefusal("memory.max does not match the bounded profile range.");
        if (pidsMax.Length > 32 || !CanonicalPositiveLong(pidsMax, out long pids) || pids is < 1 or > 128)
            throw new ReceiptRefusal("pids.max does not match the bounded profile range.");
        if (memorySwapMax.Length > 32 || memorySwapMax != "0")
            throw new ReceiptRefusal("memory.swap.max must be zero.");
    }

    private static bool CanonicalPositiveLong(string value, out long parsed)
    {
        parsed = 0;
        return value.Length > 0 && value[0] is >= '1' and <= '9' &&
            value.All(character => character is >= '0' and <= '9') &&
            long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out parsed) && parsed > 0;
    }

    private static void RequireExactProperties(JsonElement element, IReadOnlyList<string> expected)
    {
        if (element.ValueKind != JsonValueKind.Object)
            throw new ReceiptRefusal("Receipt root must be an object.");
        string[] actual = element.EnumerateObject().Select(property => property.Name).ToArray();
        if (actual.Distinct(StringComparer.Ordinal).Count() != actual.Length ||
            !actual.ToHashSet(StringComparer.Ordinal).SetEquals(expected))
            throw new ReceiptRefusal("Receipt fields are missing, duplicated, or unknown.");
    }

    private static JsonElement Property(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) ? value : throw new ReceiptRefusal("Receipt field is missing.");

    private static string String(JsonElement element, string name)
    {
        JsonElement value = Property(element, name);
        if (value.ValueKind != JsonValueKind.String || value.GetString() is not { Length: > 0 } text)
            throw new ReceiptRefusal("Receipt string field is invalid.");
        return text;
    }

    private static string Hash(JsonElement element, string name)
    {
        string value = String(element, name);
        RequireLowerSha(value);
        return value;
    }

    private static long Int64(JsonElement element, string name) =>
        Property(element, name).TryGetInt64(out long value) ? value : throw new ReceiptRefusal("Receipt integer field is invalid.");

    private static int Int32(JsonElement element, string name) =>
        Property(element, name).TryGetInt32(out int value) ? value : throw new ReceiptRefusal("Receipt integer field is invalid.");

    private static void RequireLowerSha(string value)
    {
        if (value is null || value.Length != 64 || value.Any(character => !(character is >= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new ReceiptRefusal("SHA-256 value is not lowercase hexadecimal.");
    }

    private static PrototypeLinuxRtlCandidateReceiptReadResultV2 Refused(string reason) =>
        new(false, null, "NotAdmitted", false, null, RefusalCode,
            reason.Length <= 256 ? reason : reason[..256]);

    private sealed class ReceiptRefusal(string message) : Exception(message);
}
