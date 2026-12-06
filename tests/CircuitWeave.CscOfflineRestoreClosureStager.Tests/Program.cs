using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Bridge;

int checks = 0;
void Must(bool value, string label)
{
    if (!value) throw new InvalidOperationException(label);
    checks++;
    Console.WriteLine("PASS " + label);
}

string root = Path.Combine(Path.GetTempPath(), "cw-offline-restore-closure-" + Guid.NewGuid().ToString("N"));
string source = Path.Combine(root, "source"), sandbox = Path.Combine(root, "sandbox"), dest = Path.Combine(sandbox, "offline");
Directory.CreateDirectory(source); Directory.CreateDirectory(sandbox); Directory.CreateDirectory(dest);
try
{
    var blobs = new Dictionary<string, (string Group, string Stage, byte[] Bytes)>
    {
        ["sdk/11.0.100/MSBuild.dll"] = ("sdk", "dotnet/sdk/11.0.100/MSBuild.dll", "synthetic-msbuild"u8.ToArray()),
        ["packs/Microsoft.NETCore.App.Ref/11.0.0/ref/net11.0/System.Runtime.dll"] = ("reference-pack", "dotnet/packs/Microsoft.NETCore.App.Ref/11.0.0/ref/net11.0/System.Runtime.dll", "synthetic-ref"u8.ToArray()),
        ["nuget/packages/synthetic/1.0.0/synthetic.nupkg"] = ("nuget-package", "nuget/packages/synthetic/1.0.0/synthetic.nupkg", "synthetic-package"u8.ToArray()),
        ["nuget/packages/synthetic/1.0.0/synthetic.nuspec"] = ("nuget-package", "nuget/packages/synthetic/1.0.0/synthetic.nuspec", "synthetic-nuspec"u8.ToArray())
    };
    var rows = ImmutableArray.CreateBuilder<CscOfflineRestoreClosureStagerV1.FilePin>();
    foreach (var (rel, row) in blobs)
    {
        string full = Path.Combine(source, rel.Replace('/', Path.DirectorySeparatorChar));
        Directory.CreateDirectory(Path.GetDirectoryName(full)!); File.WriteAllBytes(full, row.Bytes);
        rows.Add(new(row.Group, rel, row.Stage, row.Bytes.Length, Sha(row.Bytes)));
    }
    var manifest = new
    {
        Schema = CscOfflineRestoreClosureStagerV1.Schema,
        Status = "CandidateOfflineRestoreClosurePin",
        SdkVersion = "11.0.100", RuntimeVersion = "11.0.0", Architecture = "x64",
        NuGetPackagesRelativePath = "nuget/packages", Files = rows.ToImmutable(), TotalBytes = rows.Sum(r => r.Bytes)
    };
    byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(manifest);
    var result = CscOfflineRestoreClosureStagerV1.Stage(new(bytes, Sha(bytes), source, sandbox, dest));
    Must(result.Status == "CandidateOnly" && result.FileCount == 4 && result.SourcePinsVerified == "Passed" && result.DestinationPinsVerified == "Passed",
        "synthetic SDK/refpack/NuGet restore closure staged and rehashed");
    Must(result.ClosureCompleteness == "NotEstablished" && result.Provenance == "NotEstablished",
        "synthetic closure cannot assert completeness or provenance");
    string volumeRoot = Path.GetPathRoot(Path.GetFullPath(source))!;
    string volumeDest = Path.Combine(sandbox, "volume-root-source"); Directory.CreateDirectory(volumeDest);
    var volumeRows = rows.Select(row => row with
    {
        SourceRelativePath = Path.GetRelativePath(volumeRoot, Path.Combine(source, row.SourceRelativePath.Replace('/', Path.DirectorySeparatorChar))).Replace('\\', '/')
    }).ToImmutableArray();
    byte[] volumeManifest = JsonSerializer.SerializeToUtf8Bytes(new
    {
        manifest.Schema, manifest.Status, manifest.SdkVersion, manifest.RuntimeVersion, manifest.Architecture,
        manifest.NuGetPackagesRelativePath, Files = volumeRows, manifest.TotalBytes
    });
    var volumeResult = CscOfflineRestoreClosureStagerV1.Stage(new(volumeManifest, Sha(volumeManifest), volumeRoot, sandbox, volumeDest));
    Must(volumeResult.Status == "CandidateOnly" && volumeResult.SourcePinsVerified == "Passed" && volumeResult.DestinationPinsVerified == "Passed",
        "volume-root source is handled without path escape false positives");
    Must(File.ReadAllBytes(Path.Combine(dest, "nuget/packages/synthetic/1.0.0/synthetic.nupkg")).SequenceEqual(blobs["nuget/packages/synthetic/1.0.0/synthetic.nupkg"].Bytes),
        "offline package cache bytes preserved under staged NUGET_PACKAGES root");

    string refusedDest = Path.Combine(sandbox, "refused"); Directory.CreateDirectory(refusedDest);
    var bad = CscOfflineRestoreClosureStagerV1.Stage(new(bytes, new string('0', 64), source, sandbox, refusedDest));
    Must(bad.Status == "Refused" && bad.SourcePinsVerified == "NotPassed" && !Directory.EnumerateFileSystemEntries(refusedDest).Any(),
        "wrong external manifest pin refuses before copying");

    string duplicateProperty = Encoding.UTF8.GetString(bytes).Replace("\"SdkVersion\":\"11.0.100\"", "\"SdkVersion\":\"11.0.100\",\"SdkVersion\":\"11.0.100\"", StringComparison.Ordinal);
    byte[] duplicateBytes = Encoding.UTF8.GetBytes(duplicateProperty);
    string duplicateDest = Path.Combine(sandbox, "duplicate-property"); Directory.CreateDirectory(duplicateDest);
    var duplicate = CscOfflineRestoreClosureStagerV1.Stage(new(duplicateBytes, Sha(duplicateBytes), source, sandbox, duplicateDest));
    Must(duplicate.Status == "Refused" && !Directory.EnumerateFileSystemEntries(duplicateDest).Any(),
        "duplicate JSON properties refused before copying");

    string invalidSegment = Encoding.UTF8.GetString(bytes).Replace("dotnet/sdk/11.0.100/MSBuild.dll", "dotnet/CON.txt", StringComparison.Ordinal);
    byte[] invalidBytes = Encoding.UTF8.GetBytes(invalidSegment);
    string invalidDest = Path.Combine(sandbox, "windows-alias"); Directory.CreateDirectory(invalidDest);
    var invalid = CscOfflineRestoreClosureStagerV1.Stage(new(invalidBytes, Sha(invalidBytes), source, sandbox, invalidDest));
    Must(invalid.Status == "Refused" && !Directory.EnumerateFileSystemEntries(invalidDest).Any(),
        "Windows reserved device path refused before copying");

    string trailingDot = Encoding.UTF8.GetString(bytes).Replace("dotnet/sdk/11.0.100/MSBuild.dll", "dotnet/sdk/11.0.100./MSBuild.dll", StringComparison.Ordinal);
    byte[] dotBytes = Encoding.UTF8.GetBytes(trailingDot);
    string dotDest = Path.Combine(sandbox, "trailing-dot"); Directory.CreateDirectory(dotDest);
    var dot = CscOfflineRestoreClosureStagerV1.Stage(new(dotBytes, Sha(dotBytes), source, sandbox, dotDest));
    Must(dot.Status == "Refused" && !Directory.EnumerateFileSystemEntries(dotDest).Any(),
        "Windows trailing-dot path alias refused before copying");
    Console.WriteLine($"OFFLINE_RESTORE_CLOSURE_STAGER PASS checks={checks} root={root}");
    return 0;
}
finally { try { Directory.Delete(root, true); } catch { } }

static string Sha(ReadOnlySpan<byte> b) => Convert.ToHexStringLower(SHA256.HashData(b));
