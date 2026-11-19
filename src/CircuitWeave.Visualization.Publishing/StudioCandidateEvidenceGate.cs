using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Backend;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification;
using CircuitWeave.Visualization;

namespace CircuitWeave.Visualization.Publishing;

/// <summary>
/// Producer-only integrity and candidate admission. This is NOT a transformation
/// verifier: lexical RTL existence and file digests never establish equivalence.
/// </summary>
internal static class StudioCandidateEvidenceGate
{
    internal sealed record PublishedRtl(string OriginalPath, string SnapshotName, string Sha256);

    public static StudioPublicationStatus Stages(IReadOnlyList<CompilationStageRecord> stages)
    {
        if (stages is null || stages.Count == 0 || stages.Count > 32)
            throw Refuse("CWSP1301", "Nonempty, bounded compiler stages are required.");
        HashSet<CompilationStage> seen = new HashSet<CompilationStage>();
        foreach (CompilationStageRecord? stage in stages)
        {
            if (stage is null || !Enum.IsDefined(stage.Stage) ||
                !Enum.IsDefined(stage.Status) || !seen.Add(stage.Stage) ||
                stage.Message is null || stage.Message.Length > 4096)
                throw Refuse("CWSP1301", "Duplicate, unknown or malformed compiler stage.");
            if (stage.Stage == CompilationStage.EvidencePromotion &&
                stage.Status == CompilationStageStatus.Completed)
                throw Refuse("CWSP1302", "A publisher without an independent attestation verifier cannot claim promotion.");
            if (stage.Stage == CompilationStage.HardwareIrValidation &&
                stage.Status == CompilationStageStatus.Refused)
                throw Refuse("CWSP1302", "A refused HWIR admission cannot supply validated design.");
        }
        if (stages.Any(s => s.Status == CompilationStageStatus.Refused))
            return StudioPublicationStatus.Refused;
        // An exact ResearchCandidateAsync stage tuple is a candidate, not
        // Blocked merely because the research API does not authorize bindings,
        // run independent verification or promote evidence. The explicit
        // NotRun stage entries are preserved verbatim in studio-build-state.
        CompilationStageStatus[] research =
        [
            CompilationStageStatus.NotRun,
            CompilationStageStatus.Completed,
            CompilationStageStatus.Completed,
            CompilationStageStatus.Completed,
            CompilationStageStatus.Completed,
            CompilationStageStatus.NotRun,
            CompilationStageStatus.NotRun
        ];
        CompilationStage[] order = Enum.GetValues<CompilationStage>();
        if (stages.Count == order.Length &&
            stages.OrderBy(s => (int)s.Stage).Select(s => s.Stage)
                .SequenceEqual(order) &&
            stages.OrderBy(s => (int)s.Stage).Select(s => s.Status)
                .SequenceEqual(research))
            return StudioPublicationStatus.CandidateOnly;
        // A caller with an unqualified or missing HWIR-validation stage cannot
        // advertise a complete candidate pipeline based only on other stages.
        if (!stages.Any(s => s.Stage == CompilationStage.HardwareIrValidation &&
                             s.Status == CompilationStageStatus.Completed))
            return StudioPublicationStatus.Blocked;
        if (stages.Any(s => s.Status == CompilationStageStatus.NotRun))
            return StudioPublicationStatus.Blocked;
        return StudioPublicationStatus.CandidateOnly;
    }

    public static void StructuralIdentity(HwValidatedDesign validated)
    {
        if (validated.Design is null || validated.Design.Modules is null ||
            validated.Design.Modules.Count == 0)
            throw Refuse("CWSP1305", "Missing validated design modules.");
        HashSet<string> moduleIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (HwModule? module in validated.Design.Modules)
        {
            if (module is null || string.IsNullOrWhiteSpace(module.Id) ||
                !moduleIds.Add(module.Id) ||
                module.Nodes is null || module.Instances is null)
                throw Refuse("CWSP1305", "Invalid or duplicate HWIR module identity.");
            HashSet<string> nodeIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (HwNode? node in module.Nodes)
            {
                if (node is null || string.IsNullOrWhiteSpace(node.Id) ||
                    !nodeIds.Add(node.Id))
                    throw Refuse("CWSP1305", "Duplicate or missing HWIR node identity.");
            }
            HashSet<string> instanceIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (HwInstanceNode? instance in module.Instances)
            {
                if (instance is null || string.IsNullOrWhiteSpace(instance.Id) ||
                    !instanceIds.Add(instance.Id))
                    throw Refuse("CWSP1305", "Duplicate or missing HWIR instance identity.");
            }
        }
    }

    /// <summary>
    /// A publisher-local deterministic target identity, not a qualified target lock.
    /// It binds the visible target fields already available in the existing contract.
    /// </summary>
    public static string TargetIdentity(HwTargetDescription target) =>
        Sha(Encoding.UTF8.GetBytes("CircuitWeave/StudioTargetIdentity/v2\n" +
            target.Name + "\n" + target.Family + "\n" + target.Backend + "\n" +
            (target.Technology ?? "") + "\n" + (target.ToolchainDigest ?? "") + "\n"));

    public static byte[] Provenance(
        StudioCompilerPublicationRequest request,
        StudioPublicationStatus status,
        IReadOnlyDictionary<string, byte[]> payloads,
        IReadOnlyList<PublishedRtl> rtl)
    {
        string graphDigest = payloads.TryGetValue("graph.json", out byte[]? graph)
            ? Sha(graph) : throw Refuse("CWSP1303", "Missing generated graph.");
        string hwirBytesDigest = payloads.TryGetValue("hwir-preview.json", out byte[]? hwir)
            ? Sha(hwir) : throw Refuse("CWSP1303", "Missing generated HWIR preview.");
        return StudioVisualizationJson.Serialize(new
        {
            SchemaVersion = StudioPublishingSchemas.ProducerProvenance,
            request.ProjectId,
            request.BuildId,
            Status = JsonNamingPolicy.CamelCase.ConvertName(status.ToString()),
            EvidenceScope = "candidateUnqualified",
            SourceDigest = request.SourceDigest,
            BindingsLockDigest = request.BindingsLockDigest,
            HwirClaimDigest = request.ValidatedDesign.CanonicalDigest,
            HwirPreviewFileSha256 = hwirBytesDigest,
            GraphFileSha256 = graphDigest,
            Target = new
            {
                request.Target.Name,
                request.Target.Family,
                request.Target.Backend,
                request.Target.Technology,
                IdentityDigest = TargetIdentity(request.Target)
            },
            Toolchain = new
            {
                request.ValidatedDesign.Design.Toolchain.BackendId,
                request.Target.ToolchainDigest
            },
            Rtl = rtl.OrderBy(x => x.OriginalPath, StringComparer.Ordinal).ToArray(),
            TransformationMap = request.MappingCandidates is null
                ? "unknown" : "proposedUnqualified",
            Notice = "File digests and lexical RTL tokens are not independently attested source-to-RTL mappings."
        });
    }

    public static byte[] Mapping(StudioCompilerPublicationRequest request,
        StudioGraphSnapshot graph, IReadOnlyList<RtlSourceFile> rtlFiles)
    {
        StudioRtlMappingCandidateSet candidate = request.MappingCandidates ??
            throw Refuse("CWSP1304", "No candidate mapping was supplied.");
        if (request.SourceDigest is null || request.BindingsLockDigest is null ||
            request.Target.ToolchainDigest is not { Length: 64 } ||
            !Digest(request.Target.ToolchainDigest))
            throw Refuse("CWSP1304", "Mapping requires pinned source, lock and target toolchain digests.");
        if (candidate.SchemaVersion != StudioPublishingSchemas.MappingCandidate ||
            candidate.Disposition != "unqualified" || candidate.BuildId != request.BuildId ||
            candidate.Mappings is null || candidate.Mappings.Count == 0)
            throw Refuse("CWSP1302", "Mapping is stale, forged or is attempting promotion.");

        StudioRtlMappingCandidateSet normalized = StudioMappingCandidates.Create(candidate.BuildId, candidate.Mappings);
        if (!candidate.Mappings.SequenceEqual(normalized.Mappings))
            throw Refuse("CWSP1304", "Mapping records must be supplied in canonical order.");

        HashSet<string> nodeIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (StudioGraphNode? node in graph.Nodes)
            if (node is null || !nodeIds.Add(node.Id))
                throw Refuse("CWSP1305", "Graph contains duplicate node IDs.");
        HashSet<string> moduleIds = new HashSet<string>(StringComparer.Ordinal);
        foreach (HwModule module in request.ValidatedDesign.Design.Modules)
        {
            if (!moduleIds.Add(module.Id))
                throw Refuse("CWSP1305", "HWIR contains duplicate module IDs.");
            HashSet<string> instances = new HashSet<string>(StringComparer.Ordinal);
            foreach (HwInstanceNode? instance in module.Instances.Concat(module.Nodes.OfType<HwInstanceNode>()))
                if (!instances.Add(instance.Id))
                    throw Refuse("CWSP1305", "HWIR contains duplicate instance IDs.");
        }

        string targetDigest = TargetIdentity(request.Target);
        foreach (StudioRtlMappingCandidate m in normalized.Mappings)
        {
            if (!nodeIds.Contains(m.GraphNodeId) ||
                m.HwirDigest != request.ValidatedDesign.CanonicalDigest ||
                m.TargetDigest != targetDigest ||
                m.ToolchainDigest != request.Target.ToolchainDigest ||
                m.EvidenceScope != "candidateUnqualified")
                throw Refuse("CWSP1305", "Mapping references unknown HWIR node, target or unqualified evidence.");
            RtlSourceFile[] matched = rtlFiles.Where(f =>
                f.Sha256 == m.RtlDigest &&
                (m.RtlFilePath is null || f.Path == m.RtlFilePath)).ToArray();
            if (matched.Length != 1 ||
                !RtlDeclaredSlice(matched[0].Content, m.RtlModule, m.RtlSignal, m.BitLow, m.BitHigh))
                throw Refuse("CWSP1306", "Mapped RTL file/module/signal is absent or ambiguous.");
        }

        return StudioVisualizationJson.Serialize(new
        {
            candidate.SchemaVersion,
            candidate.BuildId,
            candidate.Disposition,
            EvidenceScope = "candidateUnqualified",
            request.SourceDigest,
            request.BindingsLockDigest,
            HwirDigest = request.ValidatedDesign.CanonicalDigest,
            TargetDigest = targetDigest,
            request.Target.ToolchainDigest,
            Mappings = normalized.Mappings,
            Notice = "Proposal only. Exact transformation provenance and independent attestation are unavailable."
        });
    }

    // Deliberately a conservative declaration/width absence guard for simple
    // Verilog-2005 / SystemVerilog scalar ports/nets. This is NOT a parser or
    // CIRCT transformation witness; success remains candidateUnqualified.
    private static bool RtlDeclaredSlice(string rtl, string module, string signal,
        int? bitLow, int? bitHigh)
    {
        if (string.IsNullOrEmpty(rtl) || rtl.Length > 32 * 1024 * 1024 ||
            !Identifier(module) || !Identifier(signal)) return false;
        try
        {
            return RtlDeclaredSliceCore(rtl, module, signal, bitLow, bitHigh);
        }
        catch (RegexMatchTimeoutException)
        {
            throw Refuse("CWSP1306", "Bounded RTL declaration scan timed out.");
        }
    }

    private static bool RtlDeclaredSliceCore(string rtl, string module, string signal,
        int? bitLow, int? bitHigh)
    {
        string clean = StripCommentsAndStrings(rtl);
        MatchCollection matches = Regex.Matches(clean,
            @"\bmodule\s+" + Regex.Escape(module) + @"\b(?<body>[\s\S]*?)\bendmodule\b",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
        if (matches.Count != 1) return false;

        MatchCollection declarations = Regex.Matches(matches[0].Groups["body"].Value,
            @"\b(?:input|output|inout|wire|logic|reg|bit)\b(?<section>[\s\S]*?)(?=\b(?:input|output|inout|wire|logic|reg|bit)\b|[;)])",
            RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
        foreach (Match declaration in declarations)
        {
            string section = declaration.Groups["section"].Value;
            // Do not misidentify RHS operands in initialized declarations.
            int equals = section.IndexOf('=');
            if (equals >= 0) section = section[..equals];
            Match range = Regex.Match(section,
                @"^\s*(?:(?:signed|unsigned)\s+)*(?:\[\s*(?<msb>\d+)\s*:\s*(?<lsb>\d+)\s*\]\s*)?",
                RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200));
            if (!range.Success) continue;
            string declaredNames = section[range.Length..];
            if (!Regex.IsMatch(declaredNames,
                @"(?<![A-Za-z0-9_$])" + Regex.Escape(signal) +
                @"(?=\s*(?:,|$|\[))",
                RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(200)))
                continue;
            if (!bitLow.HasValue && !bitHigh.HasValue) return true;
            int min = 0;
            int max = 0;
            if (range.Groups["msb"].Success)
            {
                if (!int.TryParse(range.Groups["msb"].Value, out int msb) ||
                    !int.TryParse(range.Groups["lsb"].Value, out int lsb))
                    return false;
                min = Math.Min(msb, lsb);
                max = Math.Max(msb, lsb);
            }
            return bitLow >= min && bitHigh <= max;
        }
        return false;
    }

    private static string StripCommentsAndStrings(string input)
    {
        StringBuilder output = new StringBuilder(input.Length);
        for (int i = 0; i < input.Length; i++)
        {
            if (i + 1 < input.Length && input[i] == '/' && input[i + 1] == '/')
            {
                output.Append("  "); i += 2;
                while (i < input.Length && input[i] != '\n') { output.Append(' '); i++; }
                if (i < input.Length) output.Append('\n');
                continue;
            }
            if (i + 1 < input.Length && input[i] == '/' && input[i + 1] == '*')
            {
                output.Append("  "); i += 2;
                while (i + 1 < input.Length &&
                    !(input[i] == '*' && input[i + 1] == '/'))
                {
                    output.Append(input[i] == '\n' ? '\n' : ' '); i++;
                }
                if (i + 1 == input.Length) return output.ToString();
                output.Append("  "); i++; continue;
            }
            if (input[i] == '"')
            {
                output.Append(' '); i++;
                while (i < input.Length && input[i] != '"')
                {
                    if (input[i] == '\\' && i + 1 < input.Length) { output.Append("  "); i += 2; }
                    else { output.Append(input[i] == '\n' ? '\n' : ' '); i++; }
                }
                output.Append(' '); continue;
            }
            output.Append(input[i]);
        }
        return output.ToString();
    }

    private static bool Identifier(string? name) =>
        name is { Length: >= 1 and <= 128 } &&
        (char.IsAsciiLetter(name[0]) || name[0] == '_') &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '$');

    /// <summary>
    /// A trace is a candidate diagnostic artifact, not an attestation. Require an
    /// exact canonical replay through the versioned producer codecs; arbitrary
    /// caller JSONL cannot inject hidden status fields or reorder signals.
    /// </summary>
    public static bool TraceSupplement(StudioSupplementArtifact item)
    {
        if (item.Kind != StudioArtifactKind.RetireTrace) return false;
        if (item.Bytes is null || item.Bytes.Length is < 2 or > 32 * 1024 * 1024)
            throw Refuse("CWSP1308", "Trace is empty or exceeds the 32 MiB limit.");

        string text;
        try { text = new UTF8Encoding(false, true).GetString(item.Bytes); }
        catch (DecoderFallbackException)
        {
            throw Refuse("CWSP1308", "Trace must be strict UTF-8 JSONL.");
        }
        if (!text.EndsWith("\n", StringComparison.Ordinal))
            throw Refuse("CWSP1308", "Trace must end in a newline.");

        string[] lines = text.Split('\n');
        if (lines.Length is < 2 or > 1_000_002 || lines[^1].Length != 0 ||
            lines[..^1].Any(string.IsNullOrWhiteSpace))
            throw Refuse("CWSP1308", "Invalid trace record count or blank JSONL line.");

        try
        {
            using JsonDocument header = JsonDocument.Parse(lines[0]);
            JsonElement root = header.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
                throw Refuse("CWSP1308", "Trace header must be an object.");
            string? schema = root.GetProperty("schemaVersion").GetString();
            string? source = root.GetProperty("sourceKind").GetString();
            string? disposition = root.GetProperty("disposition").GetString();
            if (schema is not (StudioTraceExportCodec.RetireSchema or StudioTraceExportCodec.CycleSchema) ||
                source is not ("golden" or "rtl") ||
                disposition != "candidateUnqualified")
                throw Refuse("CWSP1302", "Trace tries to claim an unsupported status or schema.");

            string? evidenceDigest = root.TryGetProperty("evidenceDigest", out JsonElement digest)
                ? digest.GetString() : null;
            StudioSupplementArtifact canonical;
            if (schema == StudioTraceExportCodec.RetireSchema)
            {
                List<RetireTraceEvent> events = new List<RetireTraceEvent>(lines.Length - 2);
                for (int i = 1; i < lines.Length - 1; i++)
                {
                    RetireTraceEvent? ev = JsonSerializer.Deserialize<RetireTraceEvent>(
                        lines[i], StudioVisualizationJson.Options);
                    if (ev is null)
                        throw Refuse("CWSP1308", "Null retire event.");
                    events.Add(ev);
                }
                canonical = StudioTraceExportCodec.Retire(item.Id, item.FileName,
                    source!, events, evidenceDigest);
            }
            else
            {
                List<CycleTraceEvent> events = new List<CycleTraceEvent>(lines.Length - 2);
                for (int i = 1; i < lines.Length - 1; i++)
                {
                    CycleTraceEvent? ev = JsonSerializer.Deserialize<CycleTraceEvent>(
                        lines[i], StudioVisualizationJson.Options);
                    if (ev is null)
                        throw Refuse("CWSP1308", "Null cycle event.");
                    events.Add(ev);
                }
                canonical = StudioTraceExportCodec.Cycles(item.Id, item.FileName,
                    source!, events, evidenceDigest);
            }
            if (!item.Bytes.AsSpan().SequenceEqual(canonical.Bytes))
                throw Refuse("CWSP1308",
                    "Trace JSONL must match canonical versioned serialization exactly.");
            return schema == StudioTraceExportCodec.CycleSchema;
        }
        catch (JsonException)
        {
            throw Refuse("CWSP1308", "Malformed or unsupported trace JSONL fields.");
        }
        catch (KeyNotFoundException)
        {
            throw Refuse("CWSP1308", "Missing mandatory trace header field.");
        }
    }

    private static bool Digest(string? s) =>
        s is { Length: 64 } && s.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static string Sha(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
    private static StudioVisualizationException Refuse(string code, string message) =>
        new(code + ": " + message);
}
