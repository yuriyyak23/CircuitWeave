using System.Security.Cryptography;
using System.Diagnostics.CodeAnalysis;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>Strict parser for the externally pinned Bridge Csc output manifest.</summary>
/// <remarks>
/// Parsing this manifest only binds output claims to pinned raw Bridge capture/Csc profile facts and
/// primary argv. It does not establish a Csc task execution, byte provenance or admission.
/// </remarks>
public static class BridgeV4OutputManifestV1
{
    /// <summary>Schema identifier for HardwareBridge Csc output manifests.</summary>
    public const string Schema = "hybridcpu.hardwarebridge.csc-output-manifest/v1";
    /// <summary>Maximum accepted serialized manifest size.</summary>
    public const int MaxManifestBytes = 2 * 1024 * 1024;
    /// <summary>Maximum compiler-output rows, including the optional resource row.</summary>
    public const int MaxOutputCount = 4;
    /// <summary>Maximum bytes for one compiler output.</summary>
    public const int MaxOutputBytes = 32 * 1024 * 1024;
    /// <summary>Maximum combined compiler-output bytes.</summary>
    public const long MaxTotalOutputBytes = 128 * 1024 * 1024;
    private static readonly string[] RequiredRoles = ["compiler-pe", "compiler-pdb", "compiler-refout"];
    private const string ResourceRole = "win32-resource-output";
    private static readonly JsonSerializerOptions ArgvJson = new()
    { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>A manifest output row bound to primary Csc argv and byte identity claims.</summary>
    /// <param name="Role">Allowlisted compiler output role.</param>
    /// <param name="LogicalPath">Canonical workspace relative path.</param>
    /// <param name="SourcePath">Absolute source path claimed by the manifest.</param>
    /// <param name="Sha256">Lowercase SHA-256 claimed for the source bytes.</param>
    /// <param name="Bytes">Claimed source byte length.</param>
    public sealed record Output(string Role, string LogicalPath, string SourcePath,
        string Sha256, long Bytes);
    /// <summary>Validated manifest claims. These values do not attest task execution.</summary>
    /// <param name="Sha256">Externally pinned manifest digest.</param>
    /// <param name="BaseIndexSha256">Bound raw HardwareBridge capture index digest.</param>
    /// <param name="BaseClosureSha256">Bound raw HardwareBridge capture closure digest.</param>
    /// <param name="PrimaryNodeId">Pinned primary Csc node identity.</param>
    /// <param name="PrimaryArgvSha256">Pinned primary Csc ordered argv digest.</param>
    /// <param name="TaskCrosswalkSha256">External task-command crosswalk digest.</param>
    /// <param name="DirectBuildComparisonSha256">External direct-build comparison digest.</param>
    /// <param name="ResourceOutputStatus">Explicit optional resource-output status.</param>
    /// <param name="Outputs">Validated output rows.</param>
    public sealed record Manifest(string Sha256, string BaseIndexSha256, string BaseClosureSha256,
        string PrimaryNodeId, string PrimaryArgvSha256, string TaskCrosswalkSha256,
        string DirectBuildComparisonSha256, string ResourceOutputStatus, Output[] Outputs);

    /// <summary>Parse and bind a strict manifest against raw capture pins and the audited Csc profile.</summary>
    public static Manifest Parse(ReadOnlyMemory<byte> manifestBytes, string expectedManifestSha256,
        string expectedCaptureIndexSha256, string expectedCaptureRootSha256,
        CscClosureProfileV1.Profile profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        string manifestSha = Hash(manifestBytes.Span);
        if (manifestBytes.IsEmpty || manifestBytes.Length > MaxManifestBytes ||
            !EqualsHash(manifestSha, expectedManifestSha256))
            Refuse("Output manifest is empty, oversized or differs from its external SHA-256 pin.");
        RequireHash(expectedCaptureIndexSha256, "raw capture index");
        RequireHash(expectedCaptureRootSha256, "raw capture closure");
        if (profile.Schema != CscClosureProfileV1.Schema || profile.Disposition != "candidate-only" ||
            profile.Claims is not { Execution: "NotEstablished", Provenance: "NotEstablished", Admission: "NotAdmitted" })
            Refuse("Csc profile schema or candidate-only authority claims are invalid.");
        RequireHash(profile.HbClosureRootSha256, "raw capture closure");
        RequireHash(profile.HbIndexSha256, "raw capture index");
        if (profile.Commands is null || profile.Commands.Length is < 1 or > 100 || profile.Commands.Any(c => c is null))
            Refuse("Csc profile command collection is missing or outside bounds.");
        CscClosureProfileV1.Command[] primaries = profile.Commands.Where(c => c.ProjectRole == "primary").ToArray();
        if (primaries.Length != 1) Refuse("Csc profile must contain exactly one primary command.");
        CscClosureProfileV1.Command primary = primaries[0];
        if (string.IsNullOrWhiteSpace(primary.NodeId) || primary.Argv is not { Length: > 0 and <= 20_000 } ||
            primary.Argv.Any(token => token is null || string.IsNullOrWhiteSpace(token.Token)) ||
            !Path.IsPathFullyQualified(primary.WorkingDirectory))
            Refuse("Primary Csc command identity, argv or absolute working directory is missing.");
        string workingDirectory = Path.GetFullPath(primary.WorkingDirectory);
        string argvSha = Hash(JsonSerializer.SerializeToUtf8Bytes(
            primary.Argv.Select(x => x.Token).ToArray(), ArgvJson));
        if (!EqualsHash(argvSha, primary.ArgvSha256))
            Refuse("Primary Csc ordered argv differs from its pinned profile digest.");

        using JsonDocument doc = JsonDocument.Parse(manifestBytes, new JsonDocumentOptions
        { MaxDepth = 16, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        RejectDuplicateProperties(doc.RootElement);
        JsonElement root = doc.RootElement;
        ExactShape(root, "schema", "disposition", "baseIndexSha256", "baseClosureSha256",
            "primaryNodeId", "primaryArgvSha256", "taskCrosswalkSha256",
            "directBuildComparisonSha256", "resourceOutputStatus", "outputs");
        if (Text(root, "schema") != Schema ||
            Text(root, "disposition") != "unqualified-software-output-observation")
            Refuse("Unsupported output manifest schema or disposition.");
        string baseIndexSha = PinnedHash(root, "baseIndexSha256");
        string baseClosureSha = PinnedHash(root, "baseClosureSha256");
        if (!EqualsHash(profile.HbIndexSha256, expectedCaptureIndexSha256) ||
            !EqualsHash(profile.HbClosureRootSha256, expectedCaptureRootSha256) ||
            !EqualsHash(baseIndexSha, expectedCaptureIndexSha256) ||
            !EqualsHash(baseClosureSha, expectedCaptureRootSha256))
            Refuse("Output manifest is bound to stale/different raw HardwareBridge capture pins.");
        if (Text(root, "primaryNodeId") != primary.NodeId ||
            !EqualsHash(PinnedHash(root, "primaryArgvSha256"), argvSha))
            Refuse("Output manifest primary Csc command binding differs from the pinned profile.");
        string crosswalkSha = PinnedHash(root, "taskCrosswalkSha256");
        string directComparisonSha = PinnedHash(root, "directBuildComparisonSha256");
        string resourceStatus = Text(root, "resourceOutputStatus");
        if (resourceStatus is not ("NotPresent" or "CapturedTaskOutput"))
            Refuse("Output manifest resource-output status is missing or unsupported.");

        Dictionary<string, string?> expectedPaths = CommandOutputPaths(primary, workingDirectory);
        JsonElement rowsElement = root.GetProperty("outputs");
        if (rowsElement.ValueKind != JsonValueKind.Array || rowsElement.GetArrayLength() is < 1 or > MaxOutputCount)
            Refuse("Output manifest row count is empty or exceeds the supported bound.");
        List<Output> outputs = new List<Output>();
        HashSet<string> roles = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> logicalPaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        HashSet<string> sourcePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long totalBytes = 0;
        foreach (JsonElement row in rowsElement.EnumerateArray())
        {
            ExactShape(row, "role", "logicalPath", "sourcePath", "sha256", "bytes");
            string role = Text(row, "role");
            if (role is not ("compiler-pe" or "compiler-pdb" or "compiler-refout" or ResourceRole) || !roles.Add(role))
                Refuse("Output manifest contains an unsupported or duplicate role.");
            string logical = LogicalPath(Text(row, "logicalPath"));
            if (!logicalPaths.Add(logical)) Refuse("Output manifest contains duplicate logical paths.");
            if (expectedPaths.TryGetValue(role, out string? expectedLogical) && expectedLogical is not null &&
                !StringComparer.OrdinalIgnoreCase.Equals(logical, expectedLogical))
                Refuse("Output logical path differs from the primary Csc argv output switch: " + role);
            if (role is "compiler-pe" or "compiler-pdb" or "compiler-refout" &&
                !StringComparer.Ordinal.Equals(logical, expectedPaths[role]))
                Refuse("Required output logical path does not exactly match the primary Csc argv: " + role);

            string source = Text(row, "sourcePath");
            if (!Path.IsPathFullyQualified(source)) Refuse("Output source path must be absolute.");
            string fullSource = Path.GetFullPath(source);
            string sourceLogical = ToLogical(fullSource, workingDirectory);
            if (!StringComparer.OrdinalIgnoreCase.Equals(sourceLogical, logical))
                Refuse("Output source path differs from its logical Csc output path: " + role);
            string expectedSource = Path.GetFullPath(Path.Combine(workingDirectory,
                logical.Replace('/', Path.DirectorySeparatorChar)));
            if (!StringComparer.OrdinalIgnoreCase.Equals(fullSource, expectedSource))
                Refuse("Output absolute source path differs from primary Csc argv location: " + role);
            if (!sourcePaths.Add(fullSource)) Refuse("Multiple output roles alias one source file.");
            string digest = PinnedHash(row, "sha256");
            JsonElement bytesElement = row.GetProperty("bytes");
            if (bytesElement.ValueKind != JsonValueKind.Number)
                Refuse("Csc output size is outside the supported 1..32 MiB bound.");
            if (!bytesElement.TryGetInt64(out long bytes))
                Refuse("Csc output size is outside the supported 1..32 MiB bound.");
            if (bytes is < 1 or > MaxOutputBytes)
                Refuse("Csc output size is outside the supported 1..32 MiB bound.");
            totalBytes = checked(totalBytes + bytes);
            if (totalBytes > MaxTotalOutputBytes) Refuse("Combined Csc output bytes exceed the manifest budget.");
            outputs.Add(new(role, logical, fullSource, digest, bytes));
        }
        if (RequiredRoles.Any(role => !roles.Contains(role)))
            Refuse("Output manifest must contain PE, PDB and refout roles.");
        if ((resourceStatus == "NotPresent" && roles.Contains(ResourceRole)) ||
            (resourceStatus == "CapturedTaskOutput" && !roles.Contains(ResourceRole)))
            Refuse("Resource output role count differs from its explicit manifest status.");
        return new(manifestSha, baseIndexSha, baseClosureSha, primary.NodeId, argvSha,
            crosswalkSha, directComparisonSha, resourceStatus, outputs.ToArray());
    }

    private static Dictionary<string, string?> CommandOutputPaths(CscClosureProfileV1.Command command,
        string workingDirectory)
    {
        string? Single(string prefix, bool optional = false)
        {
            string[] found = command.Argv.Select(x => x.Token)
                .Where(token => token.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .Select(token => token[prefix.Length..]).ToArray();
            if (found.Length > 1 || (!optional && found.Length != 1))
                Refuse("Missing or duplicate primary Csc output switch " + prefix);
            return found.Length == 0 ? null : found[0];
        }
        string pe = Single("/out:")!;
        string refout = Single("/refout:")!;
        string? pdb = Single("/pdb:", optional: true);
        if (pdb is null) pdb = Path.ChangeExtension(pe, ".pdb");
        return new(StringComparer.Ordinal)
        {
            ["compiler-pe"] = ToLogical(pe, workingDirectory),
            ["compiler-pdb"] = ToLogical(pdb, workingDirectory),
            ["compiler-refout"] = ToLogical(refout, workingDirectory),
            [ResourceRole] = null
        };
    }

    private static string ToLogical(string path, string workingDirectory)
    {
        string full = Path.GetFullPath(Path.IsPathFullyQualified(path) ? path : Path.Combine(workingDirectory, path));
        string relative = Path.GetRelativePath(workingDirectory, full).Replace(Path.DirectorySeparatorChar, '/');
        if (Path.IsPathRooted(relative) || relative == ".." || relative.StartsWith("../", StringComparison.Ordinal))
            Refuse("Csc output path escapes the primary working directory.");
        return LogicalPath(relative);
    }

    private static string LogicalPath(string value)
    {
        if (string.IsNullOrEmpty(value) || value.Length > 512 || value.Contains('\\') || value.Contains(':') ||
            value.StartsWith('/') || value.Any(char.IsControl) ||
            value.Split('/').Any(segment => segment is "" or "." or ".."))
            Refuse("Output logical path must be canonical, relative and use forward slashes.");
        if (value.Split('/').Any(segment => segment.Trim() != segment))
            Refuse("Output logical path contains a noncanonical whitespace boundary.");
        return value;
    }

    private static void RejectDuplicateProperties(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in element.EnumerateObject())
            {
                if (!names.Add(property.Name)) Refuse("Duplicate JSON property: " + property.Name);
                RejectDuplicateProperties(property.Value);
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in element.EnumerateArray()) RejectDuplicateProperties(item);
    }

    private static void ExactShape(JsonElement element, params string[] fields)
    {
        if (element.ValueKind != JsonValueKind.Object) Refuse("Expected a JSON object.");
        HashSet<string> allowed = new HashSet<string>(fields, StringComparer.Ordinal);
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in element.EnumerateObject())
            if (!allowed.Contains(property.Name) || !seen.Add(property.Name)) Refuse("Unknown or duplicate JSON field " + property.Name);
        if (seen.Count != fields.Length) Refuse("Required JSON field is missing.");
    }

    private static string Text(JsonElement element, string name) =>
        element.GetProperty(name).ValueKind == JsonValueKind.String
            ? element.GetProperty(name).GetString()! : throw new InvalidDataException("Expected string field " + name + ".");

    private static string PinnedHash(JsonElement element, string name) => HashPin(Text(element, name), name);
    private static string HashPin(string value, string name)
    {
        if (value.Length != 64 || value.Any(c => !Uri.IsHexDigit(c)))
            Refuse("Invalid SHA-256 pin: " + name);
        return value.ToLowerInvariant();
    }

    private static void RequireHash(string value, string name) => _ = HashPin(value, name);
    private static bool EqualsHash(string a, string b) =>
        string.Equals(HashPin(a, "left hash"), HashPin(b, "right hash"), StringComparison.Ordinal);
    private static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    [DoesNotReturn]
    private static void Refuse(string reason) => throw new InvalidDataException("CWINT03_OUTPUT_MANIFEST: " + reason);
}
