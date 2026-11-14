using System.Security.Cryptography;
using System.Text.Json;
using System.Text;
using CircuitWeave.Verification;
using CircuitWeave.Visualization;

namespace CircuitWeave.Visualization.Publishing;

/// <summary>
/// Deterministic JSONL trace transport. Records caller-supplied Golden/RTL observations;
/// it does not run a CPU, simulator or equivalence comparison.
/// </summary>
public static class StudioTraceExportCodec
{
    public const string RetireSchema = "cwstudio.retire-trace/v1";
    public const string CycleSchema = "cwstudio.cycle-trace/v1";
    private const int MaxStudioRetireEvents = 100_000;
    private const int MaxStudioRetireLineBytes = 32_768;
    private const int MaxStudioRetireBytes = 16 * 1024 * 1024;
    // JSONL requires precisely one physical line per record. The shared Studio
    // serializer is WriteIndented=true and must never be used for JSONL.
    private static readonly JsonSerializerOptions CompactOptions = new(StudioVisualizationJson.Options)
    {
        WriteIndented = false
    };

    public static StudioSupplementArtifact Retire(
        string id, string fileName, string sourceKind,
        IReadOnlyList<RetireTraceEvent> events, string? evidenceDigest = null)
    {
        if (sourceKind is not ("golden" or "rtl"))
            throw new StudioVisualizationException("Trace source must be explicitly golden or rtl.");
        ValidateCommon(events?.Count ?? -1, evidenceDigest);
        if (events!.Count > MaxStudioRetireEvents)
            throw new StudioVisualizationException("Retire trace exceeds the Studio v1 100,000 event limit.");
        List<string> lines = new List<string>(events!.Count + 1)
        {
            JsonSerializer.Serialize(new
            {
                SchemaVersion = RetireSchema,
                SourceKind = sourceKind,
                EvidenceDigest = evidenceDigest,
                Disposition = "candidateUnqualified"
            }, CompactOptions)
        };
        long previous = -1;
        foreach (RetireTraceEvent? ev in events)
        {
            if (ev is null || ev.Sequence < 0 || ev.Sequence <= previous ||
                ev.ContextId < 0 || ev.ContextId > 1023 ||
                ev.Lane is < 0 ||
                ev.SlotClass is null || ev.RegisterWrite is null ||
                ev.MemoryEffects is null || ev.Trap is null)
                throw new StudioVisualizationException("Invalid or unordered retire trace event.");
            previous = ev.Sequence;
            // Studio v1 has a strict nine-field event schema. Keep its trace
            // readable while carrying the newer architectural fields losslessly
            // inside the existing string columns until the consumer schema can
            // be upgraded. The comparator still consumes the typed fields before
            // this presentation projection is serialized.
            string registerWrite = ev.RegisterWrite;
            if (ev.Lane is not null || ev.Destination is not null)
                registerWrite += " | cwstudio.retire-extended/v1 " +
                    JsonSerializer.Serialize(new { lane = ev.Lane, destination = ev.Destination }, CompactOptions);
            string memoryEffects = ev.MemoryEffects;
            if (ev.OrderedMemoryEffects is not null)
                memoryEffects += " | cwstudio.ordered-memory-effects/v1 " +
                    JsonSerializer.Serialize(ev.OrderedMemoryEffects, CompactOptions);
            if (!StudioText(registerWrite) || !StudioText(memoryEffects) ||
                !StudioText(ev.SlotClass) || !StudioText(ev.Trap))
                throw new StudioVisualizationException("Retire trace display text exceeds the Studio v1 bounds.");
            lines.Add(JsonSerializer.Serialize(new
            {
                sequence = ev.Sequence,
                contextId = ev.ContextId,
                pc = ev.Pc,
                instruction = ev.Instruction,
                slotClass = ev.SlotClass,
                registerWrite,
                memoryEffects,
                trap = ev.Trap
            }, CompactOptions));
        }
        return Build(id, fileName, StudioArtifactKind.RetireTrace, lines,
            MaxStudioRetireBytes, MaxStudioRetireLineBytes);
    }

    public static StudioSupplementArtifact Cycles(
        string id, string fileName, string sourceKind,
        IReadOnlyList<CycleTraceEvent> events, string? evidenceDigest = null)
    {
        if (sourceKind is not ("golden" or "rtl"))
            throw new StudioVisualizationException("Cycle source must be golden or rtl.");
        ValidateCommon(events?.Count ?? -1, evidenceDigest);
        List<string> lines = new List<string>(events!.Count + 1)
        {
            JsonSerializer.Serialize(new
            {
                SchemaVersion = CycleSchema,
                SourceKind = sourceKind,
                EvidenceDigest = evidenceDigest,
                Disposition = "candidateUnqualified"
            }, CompactOptions)
        };
        long previous = -1;
        string? previousDomain = null;
        foreach (CycleTraceEvent? ev in events)
        {
            if (ev is null || ev.Cycle < 0 || ev.Cycle < previous ||
                string.IsNullOrWhiteSpace(ev.Domain) || ev.Signals is null ||
                ev.Signals.Count > 10_000 ||
                (ev.Cycle == previous &&
                    string.CompareOrdinal(ev.Domain, previousDomain) <= 0))
                throw new StudioVisualizationException(
                    "CWSP1308: Cycle trace records must be sorted by cycle and domain.");
            if (ev.Domain.Length > 128 || ev.Domain.Any(char.IsControl))
                throw new StudioVisualizationException("CWSP1308: Invalid trace clock domain.");
            SortedDictionary<string, string> signals = new SortedDictionary<string, string>(StringComparer.Ordinal);
            foreach ((string? name, string? value) in ev.Signals)
            {
                if (name is null || name.Length is < 1 or > 128 || name.Any(char.IsControl) ||
                    value is null || value.Length > 4096 || value.Any(char.IsControl))
                    throw new StudioVisualizationException("CWSP1308: Invalid or oversized trace signal.");
                signals.Add(name, value);
            }
            previous = ev.Cycle;
            previousDomain = ev.Domain;
            lines.Add(JsonSerializer.Serialize(
                new CycleTraceEvent(ev.Cycle, ev.Domain, signals), CompactOptions));
        }
        // Cycle traces are not a recognized standalone kind in Studio v1.
        // Reuse RetireTrace as an opaque, explicitly tagged JSONL transport until
        // both repositories negotiate a new enum/schema. No retire equivalence is claimed.
        return Build(id, fileName, StudioArtifactKind.RetireTrace, lines);
    }

    private static void ValidateCommon(int count, string? evidenceDigest)
    {
        if (count < 0 || count > 1_000_000)
            throw new StudioVisualizationException("Trace event count exceeds bounded limits.");
        if (evidenceDigest is not null &&
            (evidenceDigest.Length != 64 || evidenceDigest.Any(c =>
                c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))))
            throw new StudioVisualizationException("Evidence digest must be canonical SHA-256.");
    }

    private static bool StudioText(string? value) =>
        value is { Length: <= 4096 } && !value.Any(char.IsControl);

    private static StudioSupplementArtifact Build(
        string id, string name, StudioArtifactKind kind, IReadOnlyList<string> lines,
        int maxTraceBytes = 32 * 1024 * 1024, int maxLineBytes = int.MaxValue)
    {
        long size = 0;
        foreach (string line in lines)
        {
            int lineBytes = Encoding.UTF8.GetByteCount(line);
            if (lineBytes > maxLineBytes)
                throw new StudioVisualizationException($"CWSP1308: Trace line exceeds {maxLineBytes:N0} UTF-8 bytes.");
            size += lineBytes + 1L;
            if (size > maxTraceBytes)
                throw new StudioVisualizationException($"CWSP1308: Trace exceeds {maxTraceBytes / (1024 * 1024)} MiB.");
        }
        byte[] bytes = Encoding.UTF8.GetBytes(string.Join("\n", lines) + "\n");
        return new(id, kind, name, bytes,
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant());
    }
}
