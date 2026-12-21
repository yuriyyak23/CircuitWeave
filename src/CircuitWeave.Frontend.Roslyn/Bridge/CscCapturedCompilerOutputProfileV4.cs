using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Frontend.Roslyn.Bridge;

/// <summary>
/// Candidate linkage for V2 inputs, a separately audited generated-source order, and
/// V4 compiler outputs. This contract does not establish producer execution or trust.
/// </summary>
public static class CscCapturedCompilerOutputProfileV4
{
    public const string Schema = "circuitweave.csc-captured-compiler-output-profile/v4";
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

    /// <summary>One imported compiler-output row pinned by role/path/hash/length.</summary>
    public sealed record OutputRow(string Role, string RelativePath, long Bytes, string Sha256);

    /// <summary>Versioned pins and claims joining independent Core candidate audits.</summary>
    public sealed record Profile(string Schema, string Disposition,
        string Execution, string Provenance, string Admission, string IndependentReplay,
        string CscClosureProfileSha256, string CoreIndexSha256, string CoreClosureSha256,
        string GeneratedSourceOrderManifestSha256, string OutputIndexSha256,
        string OutputClosureSha256, string TaskOutputWitnessSha256,
        string CaptureIndexSha256, string CaptureRootSha256,
        string PrimaryNodeId, string PrimaryArgvSha256, string[] RequiredOutputRoles,
        OutputRow[] OutputRows,
        string ResourceOutputStatus, string TaskCrosswalkSha256,
        string DirectBuildComparisonSha256);

    /// <summary>Non-authoritative V4 profile result.</summary>
    public sealed record Result(string Status, string ProfileSha256,
        string CscClosureProfileSha256, string GeneratedSourceOrderManifestSha256,
        string OutputIndexSha256, string OutputClosureSha256, int SourceInputs,
        int GeneratedOutputs, int CompilerOutputs, string PrimaryNodeId,
        string PrimaryArgvSha256, string IndependentReplay,
        string Execution, string Provenance, string Admission);

    /// <summary>Canonical candidate profile produced only from independently imported V2/V4 bytes.</summary>
    public sealed record Produced(byte[] ProfileBytes, string ProfileSha256, Result Audit);

    /// <summary>
    /// Builds the join profile from already imported candidate results, then runs the
    /// independent binding audit before returning it. This records byte linkage only.
    /// </summary>
    public static Produced CreateCandidate(ReadOnlyMemory<byte> cscClosureProfileBytes,
        string expectedCscClosureProfileSha256, ReadOnlyMemory<byte> baseV2IndexBytes,
        string expectedCoreIndexSha256, string expectedCoreClosureSha256,
        string expectedCaptureIndexSha256, string expectedCaptureRootSha256,
        ReadOnlyMemory<byte> generatedOrderManifestBytes, string expectedGeneratedOrderManifestSha256,
        string ownedWorkspace, BridgeV2IndexResult baseImport, BridgeV4OutputIndexResult outputImport)
    {
        ArgumentNullException.ThrowIfNull(baseImport);
        ArgumentNullException.ThrowIfNull(outputImport);
        if (baseImport.Inputs is null || outputImport.Outputs is null ||
            outputImport.TaskCrosswalkSha256 is null || outputImport.DirectBuildComparisonSha256 is null ||
            outputImport.OutputIndexSha256 is null || outputImport.OutputClosureSha256 is null ||
            outputImport.TaskOutputWitnessSha256 is null || outputImport.PrimaryNodeId is null ||
            outputImport.PrimaryArgvSha256 is null || outputImport.ResourceOutputStatus is null)
            throw new InvalidDataException("V2/V4 candidate imports are incomplete; no profile can be produced.");
        Profile profile = new Profile(Schema, "candidate-only", "NotEstablished", "NotEstablished",
            "NotAdmitted", "NotRun", expectedCscClosureProfileSha256.ToLowerInvariant(),
            expectedCoreIndexSha256.ToLowerInvariant(), expectedCoreClosureSha256.ToLowerInvariant(),
            expectedGeneratedOrderManifestSha256.ToLowerInvariant(),
            outputImport.OutputIndexSha256.ToLowerInvariant(), outputImport.OutputClosureSha256.ToLowerInvariant(),
            outputImport.TaskOutputWitnessSha256.ToLowerInvariant(), expectedCaptureIndexSha256.ToLowerInvariant(),
            expectedCaptureRootSha256.ToLowerInvariant(), outputImport.PrimaryNodeId,
            outputImport.PrimaryArgvSha256.ToLowerInvariant(), ["compiler-pe", "compiler-pdb", "compiler-refout"],
            outputImport.Outputs.Select(row => new OutputRow(row.Role, row.RelativePath, row.Bytes, row.Sha256)).ToArray(),
            outputImport.ResourceOutputStatus, outputImport.TaskCrosswalkSha256.ToLowerInvariant(),
            outputImport.DirectBuildComparisonSha256.ToLowerInvariant());
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(profile);
        string sha = Hash(bytes);
        Result audit = AuditBindings(bytes, sha, cscClosureProfileBytes, expectedCscClosureProfileSha256,
            baseV2IndexBytes, expectedCoreIndexSha256, expectedCoreClosureSha256,
            expectedCaptureIndexSha256, expectedCaptureRootSha256, generatedOrderManifestBytes,
            expectedGeneratedOrderManifestSha256, ownedWorkspace, baseImport, outputImport);
        return new(bytes, sha, audit);
    }

    /// <summary>
    /// Independently re-audits V2 Csc inputs and generated-source/PDB order, then binds
    /// all compiler outputs from the V4 supplement. Every authority claim stays closed.
    /// </summary>
    public static Result AuditBindings(ReadOnlyMemory<byte> profileBytes,
        string expectedProfileSha256, ReadOnlyMemory<byte> cscClosureProfileBytes,
        string expectedCscClosureProfileSha256, ReadOnlyMemory<byte> baseV2IndexBytes,
        string expectedCoreIndexSha256, string expectedCoreClosureSha256,
        string expectedCaptureIndexSha256, string expectedCaptureRootSha256,
        ReadOnlyMemory<byte> generatedOrderManifestBytes,
        string expectedGeneratedOrderManifestSha256, string ownedWorkspace,
        BridgeV2IndexResult baseImport, BridgeV4OutputIndexResult outputImport)
    {
        ArgumentNullException.ThrowIfNull(baseImport);
        ArgumentNullException.ThrowIfNull(outputImport);
        if (profileBytes.IsEmpty || profileBytes.Length > MaxProfileBytes ||
            !IsSha(expectedProfileSha256) || Hash(profileBytes.Span) != expectedProfileSha256.ToLowerInvariant())
            throw new InvalidDataException("V4 profile is absent, oversized or differs from its external pin.");
        if (!IsSha(expectedCscClosureProfileSha256) || !IsSha(expectedCoreIndexSha256) ||
            !IsSha(expectedCoreClosureSha256) || !IsSha(expectedCaptureIndexSha256) ||
            !IsSha(expectedCaptureRootSha256) || !IsSha(expectedGeneratedOrderManifestSha256))
            throw new InvalidDataException("External Csc, Core V2, raw capture and generated-order pins are required.");
        if (baseImport.State != BridgeImportState.Candidate || baseImport.Inputs is null ||
            baseImport.IndexSha256 != expectedCoreIndexSha256.ToUpperInvariant() ||
            baseImport.ClosureSha256 != expectedCoreClosureSha256.ToUpperInvariant() ||
            outputImport.State != BridgeImportState.Candidate || outputImport.BaseImport is null ||
            outputImport.BaseImport.IndexSha256 != baseImport.IndexSha256 ||
            outputImport.BaseImport.ClosureSha256 != baseImport.ClosureSha256 ||
            outputImport.Outputs is null || outputImport.OutputIndexSha256 is null ||
            outputImport.OutputClosureSha256 is null || outputImport.TaskOutputWitnessSha256 is null ||
            outputImport.PrimaryNodeId is null || outputImport.PrimaryArgvSha256 is null ||
            outputImport.ResourceOutputStatus is null || outputImport.Execution != "NotEstablished" ||
            outputImport.Provenance != "NotEstablished" || outputImport.TaskWitness != "NotEstablished" ||
            outputImport.Admission != "NotAdmitted")
            throw new InvalidDataException("V4 output import is absent, stale or carries unexpected authority.");
        if (generatedOrderManifestBytes.IsEmpty ||
            generatedOrderManifestBytes.Length > CscGeneratedSourceOrderV1.MaxManifestBytes ||
            Hash(generatedOrderManifestBytes.Span) != expectedGeneratedOrderManifestSha256.ToLowerInvariant())
            throw new InvalidDataException("Generated-source order manifest is absent, oversized or stale.");
        CheckDuplicates(profileBytes.Span);
        CheckDuplicates(cscClosureProfileBytes.Span);
        using JsonDocument profileDoc = JsonDocument.Parse(profileBytes, new JsonDocumentOptions
            { MaxDepth = 16, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
        if (!profileBytes.Span.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(profileDoc.RootElement)))
            throw new InvalidDataException("V4 profile must use compact canonical UTF-8 JSON.");
        Profile profile = JsonSerializer.Deserialize<Profile>(profileBytes.Span, Json) ??
            throw new InvalidDataException("V4 profile is missing.");

        CscClosureProfileV1.Result closureAudit = CscClosureProfileV1.Audit(ownedWorkspace,
            cscClosureProfileBytes, expectedCscClosureProfileSha256,
            baseV2IndexBytes, expectedCoreIndexSha256, expectedCoreClosureSha256);
        if (closureAudit.Status != "CandidateOnly" || closureAudit.Admission != "NotAdmitted" ||
            closureAudit.Execution != "NotEstablished" || closureAudit.Provenance != "NotEstablished")
            throw new InvalidDataException("Csc closure audit did not return a non-admitted candidate.");
        CscClosureProfileV1.Profile cscProfile = JsonSerializer.Deserialize<CscClosureProfileV1.Profile>(
            cscClosureProfileBytes.Span, Json) ?? throw new InvalidDataException("Csc profile is missing.");
        if (cscProfile.HbIndexSha256 != expectedCaptureIndexSha256.ToLowerInvariant() ||
            cscProfile.HbClosureRootSha256 != expectedCaptureRootSha256.ToLowerInvariant())
            throw new InvalidDataException("V4 raw capture pins differ from the independently audited Csc profile.");
        CscClosureProfileV1.Command[] primary = cscProfile.Commands.Where(x => x.ProjectRole == "primary").ToArray();
        if (primary.Length != 1 || primary[0].NodeId != outputImport.PrimaryNodeId ||
            !StringComparer.OrdinalIgnoreCase.Equals(primary[0].ArgvSha256, outputImport.PrimaryArgvSha256))
            throw new InvalidDataException("V4 profile primary command differs from independently audited Csc profile.");

        BridgeCapturedInput pe = ExactlyOne(outputImport.Outputs, "compiler-pe");
        BridgeCapturedInput pdb = ExactlyOne(outputImport.Outputs, "compiler-pdb");
        BridgeCapturedInput refout = ExactlyOne(outputImport.Outputs, "compiler-refout");
        int expectedOutputCount = outputImport.ResourceOutputStatus == "CapturedTaskOutput" ? 4 : 3;
        if (outputImport.ResourceOutputStatus is not ("NotPresent" or "CapturedTaskOutput") ||
            outputImport.Outputs.Count != expectedOutputCount ||
            outputImport.Outputs.Any(x => x.Role is not ("compiler-pe" or "compiler-pdb" or "compiler-refout" or "win32-resource-output")))
            throw new InvalidDataException("Imported V4 output set has unsupported roles or resource cardinality.");

        using JsonDocument orderDoc = JsonDocument.Parse(generatedOrderManifestBytes,
            new JsonDocumentOptions { MaxDepth = 24, CommentHandling = JsonCommentHandling.Disallow,
                AllowTrailingCommas = false });
        if (!generatedOrderManifestBytes.Span.SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(orderDoc.RootElement)))
            throw new InvalidDataException("Generated-source order manifest must use compact canonical UTF-8 JSON.");
        CscGeneratedSourceOrderV1.Manifest order = JsonSerializer.Deserialize<CscGeneratedSourceOrderV1.Manifest>(
            generatedOrderManifestBytes.Span, GeneratedOrderJson) ??
            throw new InvalidDataException("Generated-source order manifest is missing.");
        if (order.Schema != CscGeneratedSourceOrderV1.Schema || order.Disposition != "candidate-only" ||
            order.Execution != "NotEstablished" || order.Provenance != "NotEstablished" ||
            order.Admission != "NotAdmitted" || order.CoreIndexSha256 != expectedCoreIndexSha256.ToLowerInvariant() ||
            order.CoreClosureSha256 != expectedCoreClosureSha256.ToLowerInvariant() ||
            order.CscClosureProfileSha256 != expectedCscClosureProfileSha256.ToLowerInvariant())
            throw new InvalidDataException("Generated-source order is not bound to the audited V2 closure/Csc profile.");
        string root = OwnedFileReader.ValidateWorkspace(ownedWorkspace);
        string pdbPath = OwnedFileReader.Resolve(root, pdb.RelativePath);
        if (pdb.Bytes > 32 * 1024 * 1024)
            throw new InvalidDataException("PDB exceeds the generated-order audit bound.");
        byte[] pdbBytes = File.ReadAllBytes(pdbPath);
        CscGeneratedSourceOrderV1.Result orderAudit = CscGeneratedSourceOrderV1.Audit(
            ownedWorkspace, cscClosureProfileBytes, expectedCscClosureProfileSha256,
            baseV2IndexBytes, expectedCoreIndexSha256, expectedCoreClosureSha256,
            generatedOrderManifestBytes, expectedGeneratedOrderManifestSha256,
            pdbBytes, pdb.Sha256);
        if (orderAudit.Status != "CandidateOnly" || orderAudit.Admission != "NotAdmitted" ||
            orderAudit.Execution != "NotEstablished" || orderAudit.Provenance != "NotEstablished")
            throw new InvalidDataException("Generated-source/PDB order audit did not return a non-admitted candidate.");

        if (profile.Schema != Schema || profile.Disposition != "candidate-only" ||
            profile.Execution != "NotEstablished" || profile.Provenance != "NotEstablished" ||
            profile.Admission != "NotAdmitted" || profile.IndependentReplay != "NotRun" ||
            profile.CscClosureProfileSha256 != expectedCscClosureProfileSha256.ToLowerInvariant() ||
            profile.CoreIndexSha256 != expectedCoreIndexSha256.ToLowerInvariant() ||
            profile.CoreClosureSha256 != expectedCoreClosureSha256.ToLowerInvariant() ||
            profile.GeneratedSourceOrderManifestSha256 != expectedGeneratedOrderManifestSha256.ToLowerInvariant() ||
            profile.OutputIndexSha256 != outputImport.OutputIndexSha256.ToLowerInvariant() ||
            profile.OutputClosureSha256 != outputImport.OutputClosureSha256.ToLowerInvariant() ||
            profile.TaskOutputWitnessSha256 != outputImport.TaskOutputWitnessSha256.ToLowerInvariant() ||
            profile.CaptureIndexSha256 != expectedCaptureIndexSha256.ToLowerInvariant() ||
            profile.CaptureRootSha256 != expectedCaptureRootSha256.ToLowerInvariant() ||
            profile.PrimaryNodeId != primary[0].NodeId || profile.PrimaryArgvSha256 != primary[0].ArgvSha256 ||
            profile.ResourceOutputStatus != outputImport.ResourceOutputStatus ||
            profile.TaskCrosswalkSha256 != outputImport.TaskCrosswalkSha256?.ToLowerInvariant() ||
            profile.DirectBuildComparisonSha256 != outputImport.DirectBuildComparisonSha256?.ToLowerInvariant() ||
            profile.RequiredOutputRoles is not ["compiler-pe", "compiler-pdb", "compiler-refout"])
            throw new InvalidDataException("V4 compiler output profile bindings or fail-closed claims differ.");

        if (profile.OutputRows is null || profile.OutputRows.Length != outputImport.Outputs.Count ||
            profile.OutputRows.Where((row, i) => row is null ||
                row.Role != outputImport.Outputs[i].Role ||
                row.RelativePath != outputImport.Outputs[i].RelativePath ||
                row.Bytes != outputImport.Outputs[i].Bytes ||
                row.Sha256 != outputImport.Outputs[i].Sha256).Any())
            throw new InvalidDataException("V4 profile output rows differ from independently imported output bytes.");

        return new("CandidateOnly", expectedProfileSha256.ToLowerInvariant(),
            closureAudit.ProfileSha256, orderAudit.ManifestSha256,
            outputImport.OutputIndexSha256.ToLowerInvariant(), outputImport.OutputClosureSha256.ToLowerInvariant(),
            closureAudit.Files - closureAudit.GeneratedFiles, orderAudit.GeneratedSources,
            outputImport.Outputs.Count, primary[0].NodeId, primary[0].ArgvSha256,
            "NotRun", "NotEstablished", "NotEstablished", "NotAdmitted");
    }

    private static BridgeCapturedInput ExactlyOne(IReadOnlyList<BridgeCapturedInput> outputs, string role)
    {
        BridgeCapturedInput[] matches = outputs.Where(x => x.Role == role).ToArray();
        if (matches.Length != 1) throw new InvalidDataException("Expected exactly one " + role + " output.");
        return matches[0];
    }

    private static string Hash(ReadOnlySpan<byte> bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    private static void CheckDuplicates(ReadOnlySpan<byte> bytes)
    {
        using JsonDocument document = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions
            { MaxDepth = 24, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false });
        Walk(document.RootElement);
        static void Walk(JsonElement element)
        {
            if (element.ValueKind == JsonValueKind.Object)
            {
                HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
                foreach (JsonProperty property in element.EnumerateObject())
                {
                    if (!names.Add(property.Name)) throw new InvalidDataException("Duplicate JSON property " + property.Name + ".");
                    Walk(property.Value);
                }
            }
            else if (element.ValueKind == JsonValueKind.Array)
                foreach (JsonElement item in element.EnumerateArray()) Walk(item);
        }
    }
}
