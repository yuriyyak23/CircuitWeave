using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Joins the ordered Csc source operands, separately ordered captured GeneratorDriver
/// outputs, and task-bound compiler outputs into one versioned replay preflight.
/// This validates a candidate contract only. It does not run generators, authenticate
/// their process, or independently re-emit PE/PDB bytes.
/// </summary>
public static class CscCapturedGeneratedOutputProfileV3
{
    /// <summary>Schema identifier for the separately versioned captured-output profile.</summary>
    public const string Schema = "circuitweave.csc-captured-generated-output-profile/v3";
    /// <summary>Maximum size of the V3 profile.</summary>
    public const int MaxProfileBytes = 16 * 1024 * 1024;

    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };
    private static readonly JsonSerializerOptions GeneratedOrderJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true
    };

    /// <summary>A Csc source operand in its exact primary argv order.</summary>
    public sealed record SourceOperand(int Ordinal, int CoreRowOrdinal, string NodeId,
        string LogicalPath, string CorePath, long Bytes, string Sha256);

    /// <summary>A captured generator output in independently audited driver order.</summary>
    public sealed record GeneratedOutput(int DriverOrdinal, int CoreRowOrdinal,
        string NodeId, string LogicalPath, string CorePath, long Bytes, string Sha256);

    /// <summary>A compiler output or task-bound resource row in the imported closure.</summary>
    public sealed record OutputRow(string Role, int CoreRowOrdinal, string NodeId,
        string LogicalPath, string CorePath, long Bytes, string Sha256);

    /// <summary>A refout or task-observed resource row in the separately imported V3 supplement.</summary>
    public sealed record SupplementOutputRow(string Role, string RelativePath, long Bytes, string Sha256);

    /// <summary>
    /// V3 linkage manifest. PE, PDB and refout are required outputs. Resource output
    /// presence is explicit because some Csc invocations have no separate resource.
    /// </summary>
    public sealed record Profile(string Schema, string Disposition, string Execution,
        string Provenance, string Admission, string IndependentReplay,
        string CscClosureProfileSha256, string CoreIndexSha256,
        string CoreClosureSha256, string GeneratedSourceOrderManifestSha256,
        string PrimaryNodeId, string PrimaryArgvSha256,
        string[] RequiredOutputRoles, string ResourceOutputStatus, SourceOperand[] SourceOperands,
        GeneratedOutput[] GeneratedOutputs, OutputRow[] Outputs,
        string? OutputSupplementIndexSha256 = null, string? OutputSupplementClosureSha256 = null,
        string? TaskOutputWitnessSha256 = null, SupplementOutputRow[]? SupplementOutputs = null);

    /// <summary>Non-authoritative result of the V3 profile linkage audit.</summary>
    public sealed record Result(string Status, string ProfileSha256,
        string CscClosureProfileSha256, string GeneratedSourceOrderManifestSha256,
        int SourceOperands, int GeneratedOutputs, int CompilerOutputs,
        string IndependentReplay, string Execution, string Provenance, string Admission);

    /// <summary>
    /// Validates V3 ordering and output-role linkage after the caller has independently
    /// audited the V2 closure and V1 generated-source-order manifest. It preserves
    /// source argv order separately from GeneratorDriver output order.
    /// </summary>
    public static Result AuditBindings(ReadOnlyMemory<byte> profileBytes,
        string expectedProfileSha256, ReadOnlyMemory<byte> cscClosureProfileBytes,
        string expectedCscClosureProfileSha256, string expectedCoreIndexSha256,
        string expectedCoreClosureSha256, ReadOnlyMemory<byte> generatedOrderManifestBytes,
        string expectedGeneratedOrderManifestSha256)
        => AuditBindingsCore(profileBytes, expectedProfileSha256, cscClosureProfileBytes,
            expectedCscClosureProfileSha256, expectedCoreIndexSha256, expectedCoreClosureSha256,
            generatedOrderManifestBytes, expectedGeneratedOrderManifestSha256, null, null);

    /// <summary>
    /// Binds the Csc/generated-source profile to independently imported V2 inputs and
    /// the separately imported V3 output supplement. The structural witness remains
    /// non-authoritative and this method does not run Csc or admit the result.
    /// </summary>
    public static Result AuditBindingsV3(ReadOnlyMemory<byte> profileBytes,
        string expectedProfileSha256, ReadOnlyMemory<byte> cscClosureProfileBytes,
        string expectedCscClosureProfileSha256, ReadOnlyMemory<byte> generatedOrderManifestBytes,
        string expectedGeneratedOrderManifestSha256, BridgeV2IndexResult baseImport,
        BridgeV3OutputIndexResult outputImport)
    {
        ArgumentNullException.ThrowIfNull(baseImport);
        ArgumentNullException.ThrowIfNull(outputImport);
        if (baseImport.State != BridgeImportState.Candidate || baseImport.Inputs is null ||
            baseImport.IndexSha256 is null || baseImport.ClosureSha256 is null ||
            outputImport.State != BridgeImportState.Candidate || outputImport.Outputs is null ||
            outputImport.BaseImport is null ||
            outputImport.BaseImport.IndexSha256 != baseImport.IndexSha256 ||
            outputImport.BaseImport.ClosureSha256 != baseImport.ClosureSha256 ||
            outputImport.TaskWitness != "NotEstablished" || outputImport.Admission != "NotAdmitted")
            throw new InvalidDataException("V3 base/output imports are absent, stale or carry unexpected authority.");
        return AuditBindingsCore(profileBytes, expectedProfileSha256, cscClosureProfileBytes,
            expectedCscClosureProfileSha256, baseImport.IndexSha256, baseImport.ClosureSha256,
            generatedOrderManifestBytes, expectedGeneratedOrderManifestSha256, baseImport, outputImport);
    }

    private static Result AuditBindingsCore(ReadOnlyMemory<byte> profileBytes,
        string expectedProfileSha256, ReadOnlyMemory<byte> cscClosureProfileBytes,
        string expectedCscClosureProfileSha256, string expectedCoreIndexSha256,
        string expectedCoreClosureSha256, ReadOnlyMemory<byte> generatedOrderManifestBytes,
        string expectedGeneratedOrderManifestSha256, BridgeV2IndexResult? baseImport,
        BridgeV3OutputIndexResult? outputImport)
    {
        if (profileBytes.IsEmpty || profileBytes.Length > MaxProfileBytes ||
            !IsSha(expectedProfileSha256) || Hash(profileBytes.Span) != expectedProfileSha256.ToLowerInvariant())
            throw new InvalidDataException("V3 Csc profile is absent, oversized or differs from its external pin.");
        if (!Pinned(cscClosureProfileBytes.Span, expectedCscClosureProfileSha256) ||
            !Pinned(generatedOrderManifestBytes.Span, expectedGeneratedOrderManifestSha256) ||
            !IsSha(expectedCoreIndexSha256) || !IsSha(expectedCoreClosureSha256))
            throw new InvalidDataException("V3 Csc closure, generated order or Core pins are absent or stale.");

        CheckDuplicateFields(profileBytes.Span);
        CheckDuplicateFields(cscClosureProfileBytes.Span);
        CheckDuplicateFields(generatedOrderManifestBytes.Span);
        Profile profile = JsonSerializer.Deserialize<Profile>(profileBytes.Span, Json) ??
            throw new InvalidDataException("V3 Csc profile is missing.");
        CscClosureProfileV1.Profile closure = JsonSerializer.Deserialize<CscClosureProfileV1.Profile>(
            cscClosureProfileBytes.Span, Json) ??
            throw new InvalidDataException("Pinned V2 Csc closure profile is missing.");
        CscGeneratedSourceOrderV1.Manifest generated = JsonSerializer.Deserialize<CscGeneratedSourceOrderV1.Manifest>(
            generatedOrderManifestBytes.Span, GeneratedOrderJson) ??
            throw new InvalidDataException("Pinned generated-source order manifest is missing.");

        if (profile.Schema != Schema || profile.Disposition != "candidate-only" ||
            profile.Execution != "NotEstablished" || profile.Provenance != "NotEstablished" ||
            profile.Admission != "NotAdmitted" || profile.IndependentReplay != "NotRun" ||
            closure.Schema != CscClosureProfileV1.Schema || closure.Disposition != "candidate-only" ||
            closure.Claims is not { Execution: "NotEstablished", Provenance: "NotEstablished", Admission: "NotAdmitted" } ||
            closure.CoreIndexSha256 != expectedCoreIndexSha256.ToLowerInvariant() ||
            closure.CoreClosureSha256 != expectedCoreClosureSha256.ToLowerInvariant() ||
            generated.Schema != CscGeneratedSourceOrderV1.Schema ||
            generated.Disposition != "candidate-only" || generated.Execution != "NotEstablished" ||
            generated.Provenance != "NotEstablished" || generated.Admission != "NotAdmitted" ||
            generated.CoreIndexSha256 != expectedCoreIndexSha256.ToLowerInvariant() ||
            generated.CoreClosureSha256 != expectedCoreClosureSha256.ToLowerInvariant() ||
            generated.CscClosureProfileSha256 != expectedCscClosureProfileSha256.ToLowerInvariant() ||
            profile.CscClosureProfileSha256 != expectedCscClosureProfileSha256.ToLowerInvariant() ||
            profile.CoreIndexSha256 != expectedCoreIndexSha256.ToLowerInvariant() ||
            profile.CoreClosureSha256 != expectedCoreClosureSha256.ToLowerInvariant() ||
            profile.GeneratedSourceOrderManifestSha256 != expectedGeneratedOrderManifestSha256.ToLowerInvariant())
            throw new InvalidDataException("V3 schema, profile pins or non-authoritative claims disagree.");

        if (closure.Commands is not { Length: > 0 } || closure.Files is not { Length: > 0 } ||
            closure.Generated is null || generated.Rows is not { Length: > 0 } ||
            profile.SourceOperands is null || profile.GeneratedOutputs is null || profile.Outputs is null)
            throw new InvalidDataException("V3 source, generated or output collections are absent.");
        CscClosureProfileV1.Command[] primaryCommands = closure.Commands
            .Where(x => x?.ProjectRole == "primary").ToArray();
        if (primaryCommands.Length != 1)
            throw new InvalidDataException("V3 requires exactly one primary Csc command.");
        CscClosureProfileV1.Command primary = primaryCommands[0];
        if (profile.PrimaryNodeId != primary.NodeId || profile.PrimaryArgvSha256 != primary.ArgvSha256)
            throw new InvalidDataException("V3 primary command identity or complete argv digest is stale.");

        Dictionary<int, CscClosureProfileV1.FileEntry> files = closure.Files
            .ToDictionary(x => x.CoreRowOrdinal);
        CscClosureProfileV1.CommandToken[] sourceTokens = primary.Argv
            .Where(x => x?.Kind == "source").ToArray();
        if (sourceTokens.Length < 1 || profile.SourceOperands.Length != sourceTokens.Length)
            throw new InvalidDataException("V3 does not bind every primary Csc source operand exactly once.");
        for (int i = 0; i < sourceTokens.Length; i++)
        {
            CscClosureProfileV1.CommandToken token = sourceTokens[i];
            SourceOperand row = profile.SourceOperands[i] ??
                throw new InvalidDataException("Null V3 source operand row.");
            if (token.CoreRowOrdinal is not int ordinal || row.Ordinal != i ||
                row.CoreRowOrdinal != ordinal || !files.TryGetValue(ordinal, out CscClosureProfileV1.FileEntry? file) ||
                file.NodeId != primary.NodeId || file.Kind != "csc-source" ||
                row.NodeId != file.NodeId || row.LogicalPath != file.LogicalPath ||
                row.CorePath != file.CorePath || row.Bytes != file.Bytes ||
                !EqSha(row.Sha256, file.Sha256))
                throw new InvalidDataException("V3 source rows differ from exact Csc argv order or captured bytes.");
        }

        if (profile.GeneratedOutputs.Length != generated.Rows.Length ||
            profile.GeneratedOutputs.Length != closure.Generated.Length)
            throw new InvalidDataException("V3 generated rows do not cover the separately audited driver outputs.");
        Dictionary<int, CscClosureProfileV1.GeneratedEntry> generatedByOrdinal = closure.Generated.ToDictionary(x => x.CoreRowOrdinal);
        for (int i = 0; i < generated.Rows.Length; i++)
        {
            CscGeneratedSourceOrderV1.Row witness = generated.Rows[i] ??
                throw new InvalidDataException("Null generated order witness row.");
            GeneratedOutput row = profile.GeneratedOutputs[i] ??
                throw new InvalidDataException("Null V3 generated output row.");
            if (!generatedByOrdinal.TryGetValue(witness.CoreRowOrdinal, out CscClosureProfileV1.GeneratedEntry? closureRow) ||
                !files.TryGetValue(witness.CoreRowOrdinal, out CscClosureProfileV1.FileEntry? file) ||
                row.DriverOrdinal != i || row.CoreRowOrdinal != witness.CoreRowOrdinal ||
                row.NodeId != witness.NodeId || row.NodeId != closureRow.NodeId ||
                row.LogicalPath != witness.LogicalPath || row.LogicalPath != closureRow.LogicalPath ||
                row.CorePath != witness.CorePath || row.CorePath != closureRow.CorePath ||
                row.Bytes != witness.CapturedBytes || row.Bytes != closureRow.Bytes || row.Bytes != file.Bytes ||
                !EqSha(row.Sha256, witness.CapturedSha256) || !EqSha(row.Sha256, closureRow.Sha256) ||
                file.Kind != "generator-source")
                throw new InvalidDataException("V3 generated output order differs from captured driver rows or Core bytes.");
        }

        string[] requiredRoles = ["compiler-pe", "compiler-pdb", "compiler-refout"];
        if (profile.RequiredOutputRoles is null ||
            !profile.RequiredOutputRoles.SequenceEqual(requiredRoles, StringComparer.Ordinal))
            throw new InvalidDataException("V3 must require PE, PDB and refout in fixed order.");
        if (profile.ResourceOutputStatus is not ("NotPresent" or "CapturedTaskOutput"))
            throw new InvalidDataException("V3 resource output state must be explicit.");
        string[] expectedOutputRoles = profile.ResourceOutputStatus == "CapturedTaskOutput"
            ? [.. requiredRoles, "win32-resource-output"]
            : requiredRoles;
        if (profile.Outputs is null || outputImport is null &&
            profile.Outputs.Length != expectedOutputRoles.Length)
            throw new InvalidDataException("V3 compiler output set does not match required outputs and resource state.");
        Dictionary<string, string> outputKinds = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["compiler-pe"] = "compiler-pe",
            ["compiler-pdb"] = "compiler-pdb",
            ["compiler-refout"] = "compiler-refout",
            ["win32-resource-output"] = "win32-resource-output"
        };
        int compilerOutputCount;
        if (outputImport is null)
        {
            HashSet<string> outputRoles = new HashSet<string>(StringComparer.Ordinal);
            foreach (OutputRow row in profile.Outputs)
            {
                if (row is null || !outputKinds.TryGetValue(row.Role, out string? kind) ||
                    !outputRoles.Add(row.Role) || !files.TryGetValue(row.CoreRowOrdinal, out CscClosureProfileV1.FileEntry? file) ||
                    file.NodeId != primary.NodeId || file.Kind != kind || row.NodeId != file.NodeId ||
                    row.LogicalPath != file.LogicalPath || row.CorePath != file.CorePath ||
                    row.Bytes != file.Bytes || !IsSha(row.Sha256) || !EqSha(row.Sha256, file.Sha256))
                    throw new InvalidDataException("V3 output row is missing, duplicated or differs from the imported task-bound output.");
            }
            if (!outputRoles.SetEquals(expectedOutputRoles))
                throw new InvalidDataException("V3 output rows omit a required artifact or contradict resource state.");
            compilerOutputCount = profile.Outputs.Length;
        }
        else
        {
            if (baseImport?.Inputs is null || profile.OutputSupplementIndexSha256 != outputImport.OutputIndexSha256 ||
                profile.OutputSupplementClosureSha256 != outputImport.OutputClosureSha256 ||
                profile.TaskOutputWitnessSha256 != outputImport.TaskOutputWitnessSha256 ||
                !IsSha(profile.OutputSupplementIndexSha256) || !IsSha(profile.OutputSupplementClosureSha256) ||
                !IsSha(profile.TaskOutputWitnessSha256))
                throw new InvalidDataException("V3 profile output-supplement and task-witness pins disagree with the imported supplement.");
            string[] baseRoles = ["compiler-pe", "compiler-pdb"];
            if (profile.Outputs.Length != baseRoles.Length || profile.SupplementOutputs is null)
                throw new InvalidDataException("V3 profile must bind PE/PDB in the base and refout/resource in the supplement.");
            foreach (OutputRow row in profile.Outputs)
            {
                if (row is null || row.Role is not ("compiler-pe" or "compiler-pdb") ||
                    !files.TryGetValue(row.CoreRowOrdinal, out CscClosureProfileV1.FileEntry? file) ||
                    file.NodeId != primary.NodeId || file.Kind != row.Role || row.NodeId != file.NodeId ||
                    row.LogicalPath != file.LogicalPath || row.CorePath != file.CorePath ||
                    row.Bytes != file.Bytes || !EqSha(row.Sha256, file.Sha256) ||
                    !baseImport.Inputs.Any(x => x.Role == row.Role && x.RelativePath == row.CorePath &&
                        x.Bytes == row.Bytes && EqSha(x.Sha256, row.Sha256)))
                    throw new InvalidDataException("V3 PE/PDB profile row differs from the independently imported V2 base.");
            }
            if (!profile.Outputs.Select(x => x.Role).ToHashSet(StringComparer.Ordinal).SetEquals(baseRoles))
                throw new InvalidDataException("V3 base profile must contain exactly PE and PDB.");
            string[] supplementRoles = profile.ResourceOutputStatus == "CapturedTaskOutput"
                ? ["compiler-refout", "win32-resource-output"] : ["compiler-refout"];
            if (profile.SupplementOutputs.Length != supplementRoles.Length ||
                outputImport.Outputs.Count != expectedOutputRoles.Length)
                throw new InvalidDataException("V3 supplement output rows do not match the task-observed resource state.");
            foreach (SupplementOutputRow row in profile.SupplementOutputs)
            {
                if (row is null || !supplementRoles.Contains(row.Role, StringComparer.Ordinal) ||
                    !IsSha(row.Sha256) || row.Bytes < 0 ||
                    !outputImport.Outputs.Any(x => x.Role == row.Role && x.RelativePath == row.RelativePath &&
                        x.Bytes == row.Bytes && EqSha(x.Sha256, row.Sha256)))
                    throw new InvalidDataException("V3 supplemental output profile row differs from imported V3 bytes.");
            }
            if (!profile.SupplementOutputs.Select(x => x.Role).ToHashSet(StringComparer.Ordinal).SetEquals(supplementRoles))
                throw new InvalidDataException("V3 supplement profile omits refout or contradicts resource state.");
            foreach (string role in expectedOutputRoles)
                if (!outputImport.Outputs.Any(x => x.Role == role))
                    throw new InvalidDataException("V3 importer omitted required output role " + role + ".");
            compilerOutputCount = profile.Outputs.Length + profile.SupplementOutputs.Length;
        }

        return new("CandidateOnly", expectedProfileSha256.ToLowerInvariant(),
            expectedCscClosureProfileSha256.ToLowerInvariant(),
            expectedGeneratedOrderManifestSha256.ToLowerInvariant(), sourceTokens.Length,
            generated.Rows.Length, compilerOutputCount, "NotRun", "NotEstablished",
            "NotEstablished", "NotAdmitted");
    }

    private static bool Pinned(ReadOnlySpan<byte> bytes, string sha) => bytes.Length is > 0 and <= MaxProfileBytes &&
        IsSha(sha) && Hash(bytes) == sha.ToLowerInvariant();

    private static bool EqSha(string? a, string? b) => IsSha(a) && IsSha(b) &&
        a!.Equals(b, StringComparison.OrdinalIgnoreCase);

    private static bool IsSha(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f' or >= 'A' and <= 'F');

    private static string Hash(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void CheckDuplicateFields(ReadOnlySpan<byte> bytes)
    {
        using JsonDocument doc = JsonDocument.Parse(bytes.ToArray(),
            new JsonDocumentOptions { MaxDepth = 32, AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow });
        Visit(doc.RootElement);
        static void Visit(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                HashSet<string> names = new(StringComparer.Ordinal);
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name))
                        throw new InvalidDataException("Duplicate field in V3 Csc profile input.");
                    Visit(property.Value);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
                foreach (JsonElement child in element.EnumerateArray()) Visit(child);
        }
    }
}
