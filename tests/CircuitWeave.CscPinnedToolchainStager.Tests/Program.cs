using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Bridge;

if (!OperatingSystem.IsWindows())
{
    Console.WriteLine("SKIP Windows path semantics are required by the pinned toolchain stager fixture.");
    return 0;
}

if (args.Length == 6 && args[0] == "--stage-manifest")
{
    string manifestPath = Path.GetFullPath(args[1]);
    string realSourceRoot = Path.GetFullPath(args[2]);
    string realSandboxRoot = Path.GetFullPath(args[3]);
    string realDestinationRoot = Path.GetFullPath(args[4]);
    byte[] realManifestBytes = File.ReadAllBytes(manifestPath);
    CscPinnedToolchainStagerV1.Result staged = CscPinnedToolchainStagerV1.Stage(new(
        realManifestBytes, args[5], realSourceRoot, realSandboxRoot, realDestinationRoot));
    Console.WriteLine("REAL_TOOLCHAIN_STAGE " + JsonSerializer.Serialize(staged));
    return staged.Status == "CandidateOnly" ? 0 : 2;
}

int checks = 0;
void Must(bool condition, string label)
{
    if (!condition) throw new InvalidOperationException("Pinned toolchain stager fixture: " + label);
    checks++;
    Console.WriteLine("PASS " + label);
}

string temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
string root = Path.Combine(temp, "cw-pinned-toolchain-stager-" + Guid.NewGuid().ToString("N"));
string sourceRoot = Path.Combine(root, "source");
string sandboxRoot = Path.Combine(root, "sandbox");
string firstDestination = Path.Combine(sandboxRoot, "toolchain-a");
string secondDestination = Path.Combine(sandboxRoot, "toolchain-b");
Directory.CreateDirectory(sourceRoot);
Directory.CreateDirectory(firstDestination);
Directory.CreateDirectory(secondDestination);

byte[] hostBytes = "native-host-placeholder"u8.ToArray();
byte[] runtimeBytes = "managed-runtime-placeholder"u8.ToArray();
File.WriteAllBytes(Path.Combine(sourceRoot, "dotnet.exe"), hostBytes);
Directory.CreateDirectory(Path.Combine(sourceRoot, "shared", "runtime"));
File.WriteAllBytes(Path.Combine(sourceRoot, "shared", "runtime", "coreclr.dll"), runtimeBytes);

CscPinnedToolchainStagerV1.ToolchainFile[] rows = new[]
{
    Row("host", "dotnet.exe", "dotnet.exe", hostBytes),
    Row("runtime", "shared/runtime/coreclr.dll", "shared/Microsoft.NETCore.App/11.0.0/coreclr.dll", runtimeBytes)
};
byte[] manifestBytes = SerializeManifest(rows);
string manifestSha = Sha(manifestBytes);
CscPinnedToolchainStagerV1.Result first = CscPinnedToolchainStagerV1.Stage(Request(manifestBytes, manifestSha, sourceRoot, sandboxRoot, firstDestination));
Console.WriteLine("FIRST_RESULT " + JsonSerializer.Serialize(first));
Must(first.Status == "CandidateOnly" && first.FileCount == rows.Length &&
    first.TotalBytes == hostBytes.Length + runtimeBytes.Length &&
    first.SourcePinsVerified == "Passed" && first.DestinationPinsVerified == "Passed" &&
    first.Provenance == "NotEstablished" && first.Admission == "NotAdmitted",
    "pinned inputs copied and destination bytes rehashed as CandidateOnly");
Must(File.ReadAllBytes(Path.Combine(firstDestination, "dotnet.exe")).SequenceEqual(hostBytes) &&
    File.ReadAllBytes(Path.Combine(firstDestination, "shared", "Microsoft.NETCore.App", "11.0.0", "coreclr.dll"))
        .SequenceEqual(runtimeBytes), "manifest staging paths preserve pinned bytes");

CscPinnedToolchainStagerV1.Result second = CscPinnedToolchainStagerV1.Stage(Request(manifestBytes, manifestSha, sourceRoot, sandboxRoot, secondDestination));
Must(second.Status == "CandidateOnly" &&
    CscPinnedToolchainStagerV1.SerializeReceipt(first).SequenceEqual(CscPinnedToolchainStagerV1.SerializeReceipt(second)) &&
    CscPinnedToolchainStagerV1.SerializeReceipt(first).SequenceEqual(CscPinnedToolchainStagerV1.SerializeReceipt(first)),
    "receipt bytes are deterministic and do not include host-specific roots");

string alteredDestination = Path.Combine(sandboxRoot, "altered-pin");
Directory.CreateDirectory(alteredDestination);
byte[] alteredPinManifest = SerializeManifest([rows[0] with { Sha256 = new string('0', 64) }]);
CscPinnedToolchainStagerV1.Result alteredPin = CscPinnedToolchainStagerV1.Stage(Request(alteredPinManifest, Sha(alteredPinManifest),
    sourceRoot, sandboxRoot, alteredDestination));
Must(alteredPin.Status == "Refused" && alteredPin.SourcePinsVerified == "NotPassed" &&
    !Directory.EnumerateFileSystemEntries(alteredDestination).Any(),
    "altered source pin is refused before any copy");

string missingDestination = Path.Combine(sandboxRoot, "missing-source");
Directory.CreateDirectory(missingDestination);
byte[] missingManifest = SerializeManifest([Row("host", "missing.dll", "missing.dll", hostBytes)]);
CscPinnedToolchainStagerV1.Result missing = CscPinnedToolchainStagerV1.Stage(Request(missingManifest, Sha(missingManifest),
    sourceRoot, sandboxRoot, missingDestination));
Must(missing.Status == "Refused" && missing.SourcePinsVerified == "NotPassed" &&
    !Directory.EnumerateFileSystemEntries(missingDestination).Any(),
    "missing source file is refused before any copy");

string duplicateDestination = Path.Combine(sandboxRoot, "duplicate-path");
Directory.CreateDirectory(duplicateDestination);
byte[] duplicateManifest = SerializeManifest([rows[0], rows[1] with { StageRelativePath = rows[0].StageRelativePath }]);
CscPinnedToolchainStagerV1.Result duplicate = CscPinnedToolchainStagerV1.Stage(Request(duplicateManifest, Sha(duplicateManifest),
    sourceRoot, sandboxRoot, duplicateDestination));
Must(duplicate.Status == "Refused" && duplicate.Diagnostics.Any(message => message.Contains("duplicate", StringComparison.OrdinalIgnoreCase)),
    "duplicate destination paths are refused");

string escapeDestination = Path.Combine(sandboxRoot, "escape-path");
Directory.CreateDirectory(escapeDestination);
byte[] escapeManifest = SerializeManifest([Row("host", "dotnet.exe", "../outside.exe", hostBytes)]);
CscPinnedToolchainStagerV1.Result escape = CscPinnedToolchainStagerV1.Stage(Request(escapeManifest, Sha(escapeManifest),
    sourceRoot, sandboxRoot, escapeDestination));
Must(escape.Status == "Refused" && !Directory.EnumerateFileSystemEntries(escapeDestination).Any(),
    "destination traversal path is refused without creating external files");

string badManifestHashDestination = Path.Combine(sandboxRoot, "bad-manifest-hash");
Directory.CreateDirectory(badManifestHashDestination);
CscPinnedToolchainStagerV1.Result badManifestHash = CscPinnedToolchainStagerV1.Stage(Request(manifestBytes, new string('a', 64),
    sourceRoot, sandboxRoot, badManifestHashDestination));
Must(badManifestHash.Status == "Refused" && badManifestHash.SourcePinsVerified == "NotPassed" &&
    !Directory.EnumerateFileSystemEntries(badManifestHashDestination).Any(),
    "manifest hash mismatch is refused before parsing or copying");

string sourceEscapeDestination = Path.Combine(sandboxRoot, "source-escape");
Directory.CreateDirectory(sourceEscapeDestination);
byte[] sourceEscapeManifest = SerializeManifest([Row("host", "../dotnet.exe", "dotnet.exe", hostBytes)]);
CscPinnedToolchainStagerV1.Result sourceEscape = CscPinnedToolchainStagerV1.Stage(Request(sourceEscapeManifest, Sha(sourceEscapeManifest),
    sourceRoot, sandboxRoot, sourceEscapeDestination));
Must(sourceEscape.Status == "Refused" && !Directory.EnumerateFileSystemEntries(sourceEscapeDestination).Any(),
    "source traversal path is refused before copy");

Console.WriteLine($"PINNED_TOOLCHAIN_STAGER_TESTS PASS checks={checks} root={root}");
return 0;

static CscPinnedToolchainStagerV1.ToolchainFile Row(string group, string source, string stage, byte[] bytes) =>
    new(group, source, stage, bytes.Length, Sha(bytes));

static byte[] SerializeManifest(CscPinnedToolchainStagerV1.ToolchainFile[] rows)
{
    long total = rows.Sum(row => row.Bytes);
    return JsonSerializer.SerializeToUtf8Bytes(new
    {
        Schema = CscPinnedToolchainStagerV1.Schema,
        Status = "CandidateToolchainPin",
        Sdk = "11.0.100",
        Runtime = "11.0.0",
        HostFxr = "11.0.0",
        Files = rows,
        TotalBytes = total
    });
}

static CscPinnedToolchainStagerV1.Request Request(byte[] manifest, string pin, string source,
    string sandbox, string destination) => new(manifest, pin, source, sandbox, destination);

static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
