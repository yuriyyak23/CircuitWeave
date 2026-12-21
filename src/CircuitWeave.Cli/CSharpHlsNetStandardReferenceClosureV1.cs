using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Contracts;

namespace CircuitWeave.Cli;

internal sealed record CSharpHlsNetStandardReferenceClosureV1(
    string ReferenceDirectory,
    string NuGetPackageRoot,
    CSharpHlsFrameworkReferenceProfileV1 Profile,
    IReadOnlyList<(string Path, string Sha256)> PhysicalPins)
{
    private const long MaxAssetsBytes = 64L * 1024 * 1024;
    private const string PackageKey = "NETStandard.Library/2.0.3";
    private const string TargetName = "build/netstandard2.0/NETStandard.Library.targets";
    private const string ReferencePrefix = "build/netstandard2.0/ref/";

    public static CSharpHlsNetStandardReferenceClosureV1 Capture(string projectPath,
        string configuration, string sdkVersion, string dotnetRoot,
        IReadOnlyDictionary<string, string> expectedProperties,
        bool allowApprovedDirectoryBuildImports, bool useSdkRoslynForCompanionFalseProfile)
    {
        string project = Path.GetFullPath(projectPath);
        string projectRoot = Path.GetDirectoryName(project) ?? throw new InvalidDataException("netstandard project has no directory.");
        string extensionsPath = Path.GetFullPath(Path.Combine(projectRoot, "obj"));
        string assetsPath = Path.Combine(extensionsPath, "project.assets.json");
        EnsureRegularFile(assetsPath, MaxAssetsBytes);
        byte[] assetsBytes = File.ReadAllBytes(assetsPath);
        string assetsSha256 = Sha256(assetsBytes);

        using JsonDocument assets = JsonDocument.Parse(assetsBytes, new JsonDocumentOptions { MaxDepth = 64 });
        JsonElement root = assets.RootElement;
        JsonElement targets = RequiredObject(root, "targets");
        JsonElement target = RequiredObject(targets, "netstandard2.0");
        JsonElement packageTarget = RequiredObject(target, PackageKey);
        if (!TryGetObject(packageTarget, "build", out JsonElement build) ||
            build.EnumerateObject().Select(property => property.Name).Distinct(StringComparer.Ordinal).Count() != 1 ||
            !build.TryGetProperty(TargetName, out _))
            throw new InvalidDataException("project.assets.json does not select exactly the pinned NETStandard.Library targets file.");
        JsonElement libraries = RequiredObject(root, "libraries");
        JsonElement library = RequiredObject(libraries, PackageKey);
        if (GetString(library, "type") != "package" ||
            GetString(library, "sha512") != CSharpHlsFrameworkReferenceProfileCodecV1.PackageContentHash)
            throw new InvalidDataException("project.assets.json package identity or SHA512 does not match NETStandard.Library 2.0.3.");

        JsonElement folders = RequiredObject(root, "packageFolders");
        JsonElement restore = RequiredObject(RequiredObject(root, "project"), "restore");
        string packagesPath = GetString(restore, "packagesPath") ??
            throw new InvalidDataException("project.assets.json has no canonical NuGet packagesPath.");
        if (!Path.IsPathFullyQualified(packagesPath))
            throw new InvalidDataException("project.assets.json NuGet packagesPath must be absolute.");
        List<string> packageDirectories = [];
        foreach (JsonProperty folder in folders.EnumerateObject())
        {
            if (folder.Value.ValueKind != JsonValueKind.Object) continue;
            string candidate = Path.GetFullPath(Path.Combine(folder.Name,
                "netstandard.library", "2.0.3"));
            if (Directory.Exists(candidate)) packageDirectories.Add(candidate);
        }
        string[] matchingPackages = packageDirectories.Distinct(PathComparer).Where(directory =>
        {
            string archive = Path.Combine(directory, "netstandard.library.2.0.3.nupkg");
            return File.Exists(archive) && Sha256File(archive) == CSharpHlsFrameworkReferenceProfileCodecV1.PackageArchiveSha256;
        }).ToArray();
        if (matchingPackages.Length != 1)
            throw new InvalidDataException("Restored assets must resolve to exactly one exact NETStandard.Library 2.0.3 package archive.");
        string packageDirectory = matchingPackages[0];
        string archivePath = Path.Combine(packageDirectory, "netstandard.library.2.0.3.nupkg");
        string sidecarPath = archivePath + ".sha512";
        string metadataPath = Path.Combine(packageDirectory, ".nupkg.metadata");
        string targetsPath = Path.Combine(packageDirectory, TargetName.Replace('/', Path.DirectorySeparatorChar));
        EnsureRegularFile(archivePath, 16L * 1024 * 1024);
        EnsureRegularFile(sidecarPath, 4096);
        EnsureRegularFile(metadataPath, 64 * 1024);
        EnsureRegularFile(targetsPath, 2 * 1024 * 1024);
        string archiveSha256 = Sha256File(archivePath);
        string archiveSha512 = Convert.ToHexString(SHA512.HashData(File.ReadAllBytes(archivePath))).ToLowerInvariant();
        string sidecar = File.ReadAllText(sidecarPath).Trim();
        using JsonDocument packageMetadata = JsonDocument.Parse(File.ReadAllBytes(metadataPath),
            new JsonDocumentOptions { MaxDepth = 8 });
        if (archiveSha256 != CSharpHlsFrameworkReferenceProfileCodecV1.PackageArchiveSha256 ||
            archiveSha512 != CSharpHlsFrameworkReferenceProfileCodecV1.PackageArchiveSha512 ||
            sidecar != Convert.ToBase64String(Convert.FromHexString(
                CSharpHlsFrameworkReferenceProfileCodecV1.PackageArchiveSha512)) ||
            GetString(packageMetadata.RootElement, "contentHash") != CSharpHlsFrameworkReferenceProfileCodecV1.PackageContentHash)
            throw new InvalidDataException("NETStandard.Library package archive, sidecar or NuGet contentHash does not match the pinned package.");

        Dictionary<string, string> archiveReferences = new(StringComparer.Ordinal);
        byte[] archiveTargets;
        using (FileStream file = File.OpenRead(archivePath))
        using (ZipArchive zip = new(file, ZipArchiveMode.Read, leaveOpen: false))
        {
            ZipArchiveEntry entry = zip.GetEntry(TargetName) ??
                throw new InvalidDataException("Pinned NETStandard.Library targets file is missing from the package archive.");
            archiveTargets = ReadEntry(entry, 2 * 1024 * 1024);
            foreach (ZipArchiveEntry reference in zip.Entries.Where(entry =>
                         entry.FullName.StartsWith(ReferencePrefix, StringComparison.Ordinal) &&
                         entry.FullName.EndsWith(".dll", StringComparison.Ordinal)))
            {
                string fileName = entryFileName(reference.FullName);
                if (!SafeDllName(fileName) || !archiveReferences.TryAdd(fileName,
                        Sha256(ReadEntry(reference, 32 * 1024 * 1024))))
                    throw new InvalidDataException("NETStandard.Library archive reference closure contains an unsafe or duplicate DLL.");
            }
        }
        if (archiveReferences.Count != CSharpHlsFrameworkReferenceProfileCodecV1.ReferenceCount ||
            archiveTargets.Length == 0 || Sha256(archiveTargets) != CSharpHlsFrameworkReferenceProfileCodecV1.TargetsSha256)
            throw new InvalidDataException("NETStandard.Library archive target/reference closure differs from the exact pinned profile.");

        string referenceDirectory = Path.Combine(packageDirectory, "build", "netstandard2.0", "ref");
        string[] extractedReferences = Directory.Exists(referenceDirectory)
            ? Directory.GetFiles(referenceDirectory, "*.dll", SearchOption.TopDirectoryOnly)
                .OrderBy(Path.GetFileName, StringComparer.Ordinal).ToArray()
            : [];
        if (extractedReferences.Length != archiveReferences.Count)
            throw new InvalidDataException("Extracted NETStandard.Library reference directory does not match the package archive entry count.");
        List<(string Path, string Sha256)> closureRows = [];
        long referenceBytes = 0;
        foreach (string referencePath in extractedReferences)
        {
            string name = Path.GetFileName(referencePath);
            EnsureRegularFile(referencePath, 32L * 1024 * 1024);
            byte[] bytes = File.ReadAllBytes(referencePath);
            string sha256 = Sha256(bytes);
            if (!archiveReferences.TryGetValue(name, out string? archiveSha) || archiveSha != sha256)
                throw new InvalidDataException("Extracted NETStandard.Library reference bytes differ from the pinned package archive: " + name);
            referenceBytes += bytes.Length;
            closureRows.Add((CSharpHlsFrameworkReferenceProfileCodecV1.ReferencePrefix + name, sha256));
        }
        if (referenceBytes != CSharpHlsFrameworkReferenceProfileCodecV1.ReferenceBytes ||
            CSharpHlsFrameworkReferenceProfileCodecV1.ComputeReferenceClosureSha256(closureRows) !=
                CSharpHlsFrameworkReferenceProfileCodecV1.ReferenceClosureSha256)
            throw new InvalidDataException("Extracted NETStandard.Library reference bytes differ from the pinned closure digest.");
        byte[] extractedTargets = File.ReadAllBytes(targetsPath);
        if (Sha256(extractedTargets) != CSharpHlsFrameworkReferenceProfileCodecV1.TargetsSha256 ||
            !extractedTargets.AsSpan().SequenceEqual(archiveTargets))
            throw new InvalidDataException("Extracted NETStandard.Library targets bytes differ from the package archive.");

        CSharpHlsMsBuildEvaluationV1 evaluated = CSharpHlsMsBuildEvaluatorV1.Evaluate(project,
            "netstandard2.0", configuration, sdkVersion, null, null, null, null, null,
            expectedProperties, dotnetRoot, allowApprovedDirectoryBuildImports,
            useSdkRoslynForCompanionFalseProfile, projectExtensionsPathForReferenceQuery: extensionsPath,
            queryMetadataReferences: true, nuGetPackageRootForReferenceQuery: packagesPath);
        if (evaluated.EvaluatedProperties.GetValueOrDefault("TargetFrameworkIdentifier") !=
                CSharpHlsFrameworkReferenceProfileCodecV1.FrameworkIdentifier ||
            evaluated.MetadataReferenceFiles.Count != archiveReferences.Count)
            throw new InvalidDataException("SDK ResolveReferences did not select the pinned .NETStandard framework identity/reference count.");
        string[] selectedNames = evaluated.MetadataReferenceFiles.Select(path => Path.GetFileName(path) ?? "")
            .Order(StringComparer.Ordinal).ToArray();
        string[] archiveNames = archiveReferences.Keys.Order(StringComparer.Ordinal).ToArray();
        if (!selectedNames.SequenceEqual(archiveNames, StringComparer.Ordinal) ||
            evaluated.MetadataReferenceFiles.Any(path => !string.Equals(Path.GetDirectoryName(Path.GetFullPath(path)),
                Path.GetFullPath(referenceDirectory), PathComparison)))
            throw new InvalidDataException("SDK ReferencePath selection differs from the exact NETStandard.Library archive closure.");

        CSharpHlsFrameworkReferenceProfileV1 profile = CSharpHlsFrameworkReferenceProfileCodecV1.Create(assetsSha256);
        List<(string Path, string Sha256)> pins = new List<(string Path, string Sha256)>
        {
            (assetsPath, assetsSha256), (archivePath, archiveSha256),
            (sidecarPath, Sha256File(sidecarPath)), (metadataPath, Sha256File(metadataPath)),
            (targetsPath, CSharpHlsFrameworkReferenceProfileCodecV1.TargetsSha256)
        };
        return new(referenceDirectory, Path.GetFullPath(packagesPath), profile, pins);
    }

    private static string entryFileName(string path) => path[(path.LastIndexOf('/') + 1)..];
    private static bool SafeDllName(string value) => value.Length is > 4 and <= 256 &&
        value.EndsWith(".dll", StringComparison.Ordinal) && value.IndexOfAny(['/', '\\', ':']) < 0 &&
        !value.Any(char.IsControl);
    private static JsonElement RequiredObject(JsonElement parent, string name) =>
        parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.Object ? value : throw new InvalidDataException("Required project.assets.json object is missing: " + name);
    private static bool TryGetObject(JsonElement parent, string name, out JsonElement value)
    {
        value = default;
        return parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(name, out value) &&
            value.ValueKind == JsonValueKind.Object;
    }
    private static string? GetString(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static byte[] ReadEntry(ZipArchiveEntry entry, int maxBytes)
    {
        if (entry.Length is < 1 || entry.Length > maxBytes)
            throw new InvalidDataException("NETStandard.Library archive entry is empty or exceeds its bound: " + entry.FullName);
        using Stream stream = entry.Open();
        using MemoryStream bytes = new((int)entry.Length);
        stream.CopyTo(bytes);
        if (bytes.Length != entry.Length || bytes.Length > maxBytes)
            throw new InvalidDataException("NETStandard.Library archive entry expanded beyond its declared size: " + entry.FullName);
        return bytes.ToArray();
    }
    private static void EnsureRegularFile(string path, long maxBytes)
    {
        FileInfo file = new(path);
        if (!file.Exists || file.Length is < 1 || file.Length > maxBytes ||
            (file.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new InvalidDataException("Missing, oversized or reparse-point framework reference evidence: " + path);
    }
    private static string Sha256File(string path) => Sha256(File.ReadAllBytes(path));
    private static string Sha256(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static StringComparer PathComparer => OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal;
    private static StringComparison PathComparison => OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
}
