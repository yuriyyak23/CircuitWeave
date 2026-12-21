using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Produces a strict, unqualified V4 output manifest from independently SHA-pinned
/// captured output inventory, task crosswalk and direct PE comparison inputs.
/// It does not attest that Csc consumed the inputs or wrote the output bytes.
/// </summary>
public static class CscCapturedOutputManifestProducerV1
{
    public const string PinnedGoldenCommit = "6946ccab9d888f7dae0a4d8e18480f436138acd9";
    public const string PinnedGoldenTree = "243a67c8ef462c1da2d1f06df9bee2c31508cb40";
    public const string PinnedSdk = "11.0.100";
    public const int MaxInventoryBytes = 4 * 1024 * 1024;
    public const int MaxCrosswalkBytes = 8 * 1024 * 1024;
    public const int MaxComparisonBytes = 2 * 1024 * 1024;
    private const long MaxFileBytes = BridgeV4OutputManifestV1.MaxOutputBytes;

    private static readonly JsonSerializerOptions InventoryJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 32
    };

    private static readonly JsonSerializerOptions ProfileJson = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        MaxDepth = 32
    };

    private static readonly JsonSerializerOptions CanonicalJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private static readonly JsonSerializerOptions ArgvJson = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
    };

    private sealed record Inventory(string Schema, string Status, string GoldenCommit,
        string GoldenTree, string Sdk, int CscTaskEvents, OutputRow[] Outputs,
        string Limitation);
    private sealed record OutputRow(string Project, string Role, string Path, long Bytes,
        string Sha256);

    /// <summary>Validated candidate manifest and its non-authoritative parsing result.</summary>
    public sealed record Produced(byte[] ManifestBytes, string ManifestSha256,
        BridgeV4OutputManifestV1.Manifest ParsedManifest, string Status,
        string Execution, string Provenance, string Admission);

    /// <summary>
    /// Builds a canonical output manifest after re-auditing the current Core V2 Csc
    /// profile, validating all external artifact pins, checking output bytes, and
    /// parsing the result through the strict existing V4 manifest contract.
    /// </summary>
    public static Produced CreateCandidate(string ownedWorkspace,
        ReadOnlyMemory<byte> coreIndexBytes, string expectedCoreIndexSha256,
        string expectedCoreClosureSha256,
        ReadOnlyMemory<byte> cscProfileBytes, string expectedCscProfileSha256,
        string expectedCaptureIndexSha256, string expectedCaptureRootSha256,
        ReadOnlyMemory<byte> outputInventoryBytes, string expectedOutputInventorySha256,
        ReadOnlyMemory<byte> taskCrosswalkBytes, string expectedTaskCrosswalkSha256,
        ReadOnlyMemory<byte> directComparisonBytes, string expectedDirectComparisonSha256,
        CancellationToken cancellationToken = default)
    {
        CheckPinnedBytes(coreIndexBytes, BridgeSegmentIndexImporterV2.MaxIndexBytes,
            expectedCoreIndexSha256, "Core V2 index");
        CheckPinnedBytes(cscProfileBytes, CscClosureProfileV1.MaxProfileBytes,
            expectedCscProfileSha256, "Csc closure profile");
        CheckPinnedBytes(outputInventoryBytes, MaxInventoryBytes,
            expectedOutputInventorySha256, "Csc output inventory");
        CheckPinnedBytes(taskCrosswalkBytes, MaxCrosswalkBytes,
            expectedTaskCrosswalkSha256, "Csc task crosswalk");
        CheckPinnedBytes(directComparisonBytes, MaxComparisonBytes,
            expectedDirectComparisonSha256, "direct PE comparison");
        RequireSha(expectedCaptureIndexSha256, "raw capture index");
        RequireSha(expectedCaptureRootSha256, "raw capture closure");

        CscClosureProfileV1.Result profileAudit = CscClosureProfileV1.Audit(
            ownedWorkspace, cscProfileBytes, expectedCscProfileSha256,
            coreIndexBytes, expectedCoreIndexSha256, expectedCoreClosureSha256,
            cancellationToken);
        if (profileAudit.Status != "CandidateOnly" ||
            profileAudit.Execution != "NotEstablished" ||
            profileAudit.Provenance != "NotEstablished" ||
            profileAudit.Admission != "NotAdmitted")
            Refuse("Independent Core Csc-profile audit did not return a non-admitted candidate.");

        CscClosureProfileV1.Profile profile = JsonSerializer.Deserialize<CscClosureProfileV1.Profile>(
            cscProfileBytes.Span, ProfileJson) ?? throw new InvalidDataException("Csc closure profile is missing.");
        if (profile.HbIndexSha256 != expectedCaptureIndexSha256.ToLowerInvariant() ||
            profile.HbClosureRootSha256 != expectedCaptureRootSha256.ToLowerInvariant())
            Refuse("Csc profile does not bind the caller-pinned raw capture index/root.");

        CscClosureProfileV1.Command[] primaries = profile.Commands
            .Where(x => x.ProjectRole == "primary").ToArray();
        if (primaries.Length != 1) Refuse("Csc profile must contain exactly one primary command.");
        CscClosureProfileV1.Command primary = primaries[0];
        string projectPath = ProjectPath(primary.NodeId);
        string workingDirectory = Path.GetFullPath(primary.WorkingDirectory);
        string? projectDirectory = Path.GetDirectoryName(projectPath);
        if (projectDirectory is null || !Path.GetFullPath(projectDirectory)
                .Equals(workingDirectory, StringComparison.OrdinalIgnoreCase))
            Refuse("Primary project path and Csc working directory identify different project scopes.");
        string argvSha = Hash(JsonSerializer.SerializeToUtf8Bytes(
            primary.Argv.Select(x => x.Token).ToArray(), ArgvJson));
        if (!EqSha(argvSha, primary.ArgvSha256)) Refuse("Primary argv digest differs from the current Csc profile.");

        Inventory inventory = ParseInventory(outputInventoryBytes);
        if (inventory.GoldenCommit != PinnedGoldenCommit || inventory.GoldenTree != PinnedGoldenTree ||
            inventory.Sdk != PinnedSdk || inventory.Status != "CandidateOnly" ||
            inventory.CscTaskEvents is < 1 or > 100 ||
            string.IsNullOrWhiteSpace(inventory.Limitation))
            Refuse("Output inventory is not the pinned Golden/.NET capture or has unsupported claims.");

        using JsonDocument crosswalk = ParseStrict(taskCrosswalkBytes, "task crosswalk");
        ValidateCrosswalk(crosswalk.RootElement, primary, projectPath, profile,
            inventory.CscTaskEvents, expectedTaskCrosswalkSha256);
        using JsonDocument comparison = ParseStrict(directComparisonBytes, "direct PE comparison");

        CscClosureProfileV1.CommandToken[] resourceSwitches = primary.Argv.Where(x =>
            x.Token.Equals("/win32res", StringComparison.OrdinalIgnoreCase) ||
            x.Token.Equals("-win32res", StringComparison.OrdinalIgnoreCase) ||
            x.Token.StartsWith("/win32res:", StringComparison.OrdinalIgnoreCase) ||
            x.Token.StartsWith("-win32res:", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (resourceSwitches.Any(x => x.Token.EndsWith(':')) ||
            resourceSwitches.Any(x => x.Token.Equals("/win32res", StringComparison.OrdinalIgnoreCase) ||
                                     x.Token.Equals("-win32res", StringComparison.OrdinalIgnoreCase)))
            Refuse("Separate-token or empty /win32res forms are not qualified for output manifest production.");
        bool hasWin32ResourceOutput = resourceSwitches.Length != 0;
        OutputRow[] primaryRows = inventory.Outputs
            .Where(x => Path.GetFullPath(x.Project).Equals(projectPath, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (primaryRows.Any(x => x.Role == "win32-resource-output") != hasWin32ResourceOutput)
            Refuse("Resource output rows must match the primary Csc /win32res option exactly.");
        if (primaryRows.Length != (hasWin32ResourceOutput ? 4 : 3))
            Refuse("Primary output inventory must contain exactly PE, PDB, refout and any declared resource output.");

        List<BridgeV4OutputManifestV1.Output> mapped = new List<BridgeV4OutputManifestV1.Output>(primaryRows.Length);
        HashSet<string> seenRoles = new HashSet<string>(StringComparer.Ordinal);
        string? peSha = null;
        foreach (OutputRow row in primaryRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string role = row.Role switch
            {
                "pe" => "compiler-pe",
                "pdb" => "compiler-pdb",
                "refout" => "compiler-refout",
                "win32-resource-output" when hasWin32ResourceOutput => "win32-resource-output",
                _ => throw new InvalidDataException("Primary output inventory contains an unsupported role: " + row.Role)
            };
            if (!seenRoles.Add(role)) Refuse("Primary output inventory contains duplicate role " + role + ".");
            string sourcePath = Path.GetFullPath(row.Path);
            if (row.Bytes is < 1 or > MaxFileBytes || !IsSha(row.Sha256))
                Refuse("Primary output row size or SHA-256 is outside the supported bound.");
            string actualSha = HashFile(sourcePath, row.Bytes, cancellationToken);
            if (!EqSha(actualSha, row.Sha256)) Refuse("Primary output bytes differ from the externally pinned inventory: " + role);
            string logicalPath = RelativeLogicalPath(workingDirectory, sourcePath);
            if (role == "compiler-pe") peSha = actualSha;
            mapped.Add(new(role, logicalPath, sourcePath, actualSha, row.Bytes));
        }
        if (!seenRoles.SetEquals(hasWin32ResourceOutput
                ? ["compiler-pe", "compiler-pdb", "compiler-refout", "win32-resource-output"]
                : ["compiler-pe", "compiler-pdb", "compiler-refout"]))
            Refuse("Primary output inventory does not contain the required output roles exactly once.");
        if (peSha is null) Refuse("Primary PE output is missing.");
        ValidateDirectComparison(comparison.RootElement, peSha);

        mapped.Sort((left, right) => RoleOrder(left.Role).CompareTo(RoleOrder(right.Role)));
        string resourceStatus = hasWin32ResourceOutput ? "CapturedTaskOutput" : "NotPresent";
        byte[] manifestBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = BridgeV4OutputManifestV1.Schema,
            disposition = "unqualified-software-output-observation",
            baseIndexSha256 = expectedCaptureIndexSha256.ToLowerInvariant(),
            baseClosureSha256 = expectedCaptureRootSha256.ToLowerInvariant(),
            primaryNodeId = primary.NodeId,
            primaryArgvSha256 = argvSha,
            taskCrosswalkSha256 = expectedTaskCrosswalkSha256.ToLowerInvariant(),
            directBuildComparisonSha256 = expectedDirectComparisonSha256.ToLowerInvariant(),
            resourceOutputStatus = resourceStatus,
            outputs = mapped
        }, CanonicalJson);
        string manifestSha = Hash(manifestBytes);
        BridgeV4OutputManifestV1.Manifest parsed = BridgeV4OutputManifestV1.Parse(
            manifestBytes, manifestSha, expectedCaptureIndexSha256,
            expectedCaptureRootSha256, profile);
        return new(manifestBytes, manifestSha, parsed, "CandidateOnly",
            "NotEstablished", "NotEstablished", "NotAdmitted");
    }

    private static Inventory ParseInventory(ReadOnlyMemory<byte> bytes)
    {
        using JsonDocument doc = ParseStrict(bytes, "output inventory");
        ExactShape(doc.RootElement, "schema", "status", "goldenCommit", "goldenTree",
            "sdk", "cscTaskEvents", "outputs", "limitation");
        if (Text(doc.RootElement, "schema") != "circuitweave.pinned-golden-csc-project-output-hash-manifest/v1")
            Refuse("Unsupported Csc output inventory schema.");
        Inventory inventory = JsonSerializer.Deserialize<Inventory>(bytes.Span, InventoryJson) ??
            throw new InvalidDataException("Csc output inventory is missing.");
        if (inventory.Outputs is not { Length: > 0 and <= 100 } ||
            inventory.Outputs.Any(x => x is null))
            Refuse("Csc output inventory rows are missing or outside the supported bound.");
        return inventory;
    }

    private static void ValidateCrosswalk(JsonElement root,
        CscClosureProfileV1.Command primary, string projectPath,
        CscClosureProfileV1.Profile profile, int expectedTaskCount,
        string expectedCrosswalkSha256)
    {
        if (Text(root, "schema") != "circuitweave.pinned-golden-windows-csc-probe-crosswalk/v1" ||
            Text(root, "status") != "PASS_UNQUALIFIED_PINNED_RELEASE_CSC_TASK_PROCESS_RSP_CROSSWALK" ||
            Text(root, "goldenCommit") != PinnedGoldenCommit || Text(root, "tree") != PinnedGoldenTree ||
            Text(root, "sdk") != PinnedSdk ||
            !Text(root, "rootProject").Equals(projectPath, StringComparison.OrdinalIgnoreCase) ||
            root.GetProperty("allTaskEventsSucceeded").ValueKind != JsonValueKind.True ||
            root.GetProperty("allCompilerPinsMatched").ValueKind != JsonValueKind.True ||
            root.GetProperty("taskEventCount").GetInt32() != expectedTaskCount ||
            root.GetProperty("probeProcessCount").GetInt32() != expectedTaskCount)
            Refuse("Task crosswalk does not bind the pinned primary project and successful current task set.");

        JsonElement response = root.GetProperty("rootResponse");
        if (!EqSha(Text(response, "compilerExeSha256"), PrimaryCompilerHash(profile, primary.NodeId)) ||
            response.GetProperty("responseArgvCount").GetInt32() != primary.Argv.Length)
            Refuse("Crosswalk primary response command/compiler pins differ from the Csc profile.");
        JsonElement counts = response.GetProperty("responseCounts");
        string[] kinds = ["source", "reference", "analyzer", "analyzer-config", "embedded", "additional-file", "resource"];
        string[] fieldNames = ["sources", "references", "analyzers", "analyzerConfigs", "embedded", "additionalFiles", "resources"];
        for (int i = 0; i < kinds.Length; i++)
        {
            int actual = primary.Argv.Count(x => x.Kind == kinds[i]);
            if (counts.GetProperty(fieldNames[i]).GetInt32() != actual)
                Refuse("Crosswalk primary response count differs from the current ordered argv: " + kinds[i]);
        }
        JsonElement events = root.GetProperty("events");
        if (events.ValueKind != JsonValueKind.Array || events.GetArrayLength() != expectedTaskCount)
            Refuse("Task crosswalk event cardinality differs from the output inventory.");
        int matchingPrimary = 0;
        foreach (JsonElement task in events.EnumerateArray())
        {
            if (Text(task, "projectFile").Equals(projectPath, StringComparison.OrdinalIgnoreCase))
            {
                matchingPrimary++;
                if (task.GetProperty("taskSucceeded").ValueKind != JsonValueKind.True ||
                    task.GetProperty("responseArgvCount").GetInt32() != primary.Argv.Length)
                    Refuse("Primary task event is unsuccessful or has a different response argv cardinality.");
            }
        }
        if (matchingPrimary != 1) Refuse("Crosswalk must contain exactly one primary task event.");
        RequireSha(expectedCrosswalkSha256, "task crosswalk");
    }

    private static void ValidateDirectComparison(JsonElement root, string primaryPeSha256)
    {
        if (Text(root, "schema") != "circuitweave.pe-method-il-comparison/v1" ||
            !EqSha(Text(root, "rightSha256"), primaryPeSha256))
            Refuse("Direct PE comparison does not bind the current primary PE output bytes.");
        int left = root.GetProperty("leftMethodDefinitions").GetInt32();
        int right = root.GetProperty("rightMethodDefinitions").GetInt32();
        if (left <= 0 || left != right || root.GetProperty("missingFromLeft").GetInt32() != 0 ||
            root.GetProperty("missingFromRight").GetInt32() != 0 ||
            root.GetProperty("methodBodyDifferences").GetInt32() != 0 ||
            root.GetProperty("signatureOrMethodFlagsDifferences").GetInt32() != 0)
            Refuse("Direct PE comparison reports MethodDef/body/signature/flags differences.");
    }

    private static string PrimaryCompilerHash(CscClosureProfileV1.Profile profile, string nodeId)
    {
        CscClosureProfileV1.Toolchain[] matches = profile.Toolchains
            .Where(x => x.NodeId == nodeId).ToArray();
        if (matches.Length != 1 || !IsSha(matches[0].CompilerSha256))
            Refuse("Csc profile must have exactly one pinned primary compiler toolchain.");
        return matches[0].CompilerSha256;
    }

    private static string ProjectPath(string nodeId)
    {
        int delimiter = nodeId.IndexOf('|');
        if (delimiter <= 0) Refuse("Primary Csc node identifier does not contain a project path.");
        string path = nodeId[..delimiter];
        if (!Path.IsPathFullyQualified(path)) Refuse("Primary Csc node project path is not absolute.");
        return Path.GetFullPath(path);
    }

    private static string RelativeLogicalPath(string workingDirectory, string sourcePath)
    {
        string relative = Path.GetRelativePath(workingDirectory, sourcePath)
            .Replace(Path.DirectorySeparatorChar, '/');
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith("../", StringComparison.Ordinal))
            Refuse("Primary output path escapes the captured Csc working directory.");
        return relative;
    }

    private static int RoleOrder(string role) => role switch
    {
        "compiler-pe" => 0,
        "compiler-pdb" => 1,
        "compiler-refout" => 2,
        "win32-resource-output" => 3,
        _ => 4
    };

    private static string HashFile(string path, long expectedBytes, CancellationToken cancellationToken)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            128 * 1024, FileOptions.SequentialScan);
        if (stream.Length != expectedBytes) Refuse("Output source length differs from the pinned inventory.");
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        byte[] buffer = new byte[128 * 1024];
        long readTotal = 0;
        while (true)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = stream.Read(buffer, 0, buffer.Length);
            if (count == 0) break;
            readTotal = checked(readTotal + count);
            if (readTotal > expectedBytes) Refuse("Output source grew beyond the pinned length during hashing.");
            hash.AppendData(buffer, 0, count);
        }
        if (readTotal != expectedBytes || stream.Length != expectedBytes)
            Refuse("Output source length changed while hashing.");
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static JsonDocument ParseStrict(ReadOnlyMemory<byte> bytes, string name)
    {
        JsonDocument doc = JsonDocument.Parse(bytes, new JsonDocumentOptions
        { MaxDepth = 32, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        try
        {
            RejectDuplicates(doc.RootElement);
            return doc;
        }
        catch { doc.Dispose(); throw; }
    }

    private static void RejectDuplicates(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) Refuse("Duplicate JSON property " + property.Name + ".");
                RejectDuplicates(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement child in element.EnumerateArray()) RejectDuplicates(child);
    }

    private static void ExactShape(JsonElement element, params string[] fields)
    {
        if (element.ValueKind != JsonValueKind.Object) Refuse("Expected a JSON object.");
        HashSet<string> allowed = new HashSet<string>(fields, StringComparer.Ordinal);
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!allowed.Contains(property.Name) || !seen.Add(property.Name)) Refuse("Unknown/duplicate JSON field " + property.Name + ".");
        if (seen.Count != fields.Length) Refuse("Required JSON field is missing.");
    }

    private static string Text(JsonElement element, string name) =>
        element.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()! : throw new InvalidDataException("Missing or invalid string field " + name + ".");

    private static void CheckPinnedBytes(ReadOnlyMemory<byte> bytes, int maxBytes,
        string expectedSha256, string name)
    {
        if (bytes.IsEmpty || bytes.Length > maxBytes || !IsSha(expectedSha256) ||
            !EqSha(Hash(bytes.Span), expectedSha256))
            Refuse(name + " is absent, over its bound or differs from its external SHA-256 pin.");
    }

    private static void RequireSha(string value, string name)
    {
        if (!IsSha(value)) Refuse("Invalid external SHA-256 pin for " + name + ".");
    }

    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static bool EqSha(string left, string right) => left.Equals(right, StringComparison.OrdinalIgnoreCase);
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static string Hash(byte[] bytes) => Hash(bytes.AsSpan());
    private static void Refuse(string message) => throw new InvalidDataException("CWINT03_OUTPUT_MANIFEST_PRODUCER: " + message);
}
