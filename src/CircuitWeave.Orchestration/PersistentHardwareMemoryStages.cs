using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Orchestration;

public sealed record RamVariantCheckpoint(string Selection, string BirCheckpointSha256, string BirSha256,
    string ArchitectureCheckpointSha256, string HwirCheckpointSha256, string HwirSha256,
    RamArchitectureMetrics Metrics, int LogicalMaximumEnabledEdges, int PhysicalMaximumEnabledEdges)
{
    public string? RtlSha256 { get; init; }
    [JsonIgnore]
    public string? ScheduleSha256 { get; internal init; }
    [JsonIgnore]
    public CompilationResult<ClockedCompilationOutcome>? Candidate { get; internal init; }
}

public sealed record MemoryBirCheckpointResult(HwValidationResult Validation, CompilerStageGraph Stages,
    string? CheckpointSha256)
{
    /// <summary>Reset state for an executable cyclic BIR, independent of physical implementation.</summary>
    [JsonIgnore]
    public IRamTransactionState? ReferenceState { get; init; }
    public string? BirCheckpointSha256 { get; init; }
    public string? BirSha256 { get; init; }
    public string? ArchitectureCheckpointSha256 { get; init; }
    public RamAllocationPlan? Allocation { get; init; }
    // Computed only when exact emission requests a pin of the replayed artifact.
    [JsonIgnore] internal string? ReplayedHwirSha256 { get; init; }
}

public readonly record struct MemoryStageMetrics(long Extractions, long FreshPlans, long PlanRevalidations,
    long Materializations, long ReplayMaterializations)
{
    public long EnvelopeDecodes { get; init; }
    public long ReusedEnvelopeDecodes { get; init; }
    [JsonIgnore] public long EnvelopeBytesDecoded { get; init; }
    [JsonIgnore] public long BirPayloadBytesHashed { get; init; }
    [JsonIgnore] public long RetainedBirReads { get; init; }
    [JsonIgnore] public long DecodeTicks { get; init; }
    [JsonIgnore] public long BirHashTicks { get; init; }
    [JsonIgnore] public long ReusedSemanticKeys { get; init; }
    [JsonIgnore] public long PreparedTransactions { get; init; }
    [JsonIgnore] public long ReusedTransactions { get; init; }
}

public sealed class PersistentHardwareMemoryStages(IPersistentHardwareMemoryFrontend frontend,
    IManagedWorkScheduler work)
{
    private long extractions, plans, revalidations, materializations, replays, decodes, reusedDecodes;
    private long decodeTicks, birHashTicks, reusedSemanticKeys;
    private long decodedBytes, hashedBytes, retainedBirReads, preparations, reusedTransactions;
    public MemoryStageMetrics Metrics => new(Interlocked.Read(ref extractions), Interlocked.Read(ref plans),
        Interlocked.Read(ref revalidations), Interlocked.Read(ref materializations), Interlocked.Read(ref replays))
        {
            DecodeTicks = Interlocked.Read(ref decodeTicks), BirHashTicks = Interlocked.Read(ref birHashTicks),
            EnvelopeDecodes = Interlocked.Read(ref decodes), ReusedEnvelopeDecodes = Interlocked.Read(ref reusedDecodes),
            EnvelopeBytesDecoded = Interlocked.Read(ref decodedBytes), BirPayloadBytesHashed = Interlocked.Read(ref hashedBytes),
            RetainedBirReads = Interlocked.Read(ref retainedBirReads), PreparedTransactions = Interlocked.Read(ref preparations),
            ReusedTransactions = Interlocked.Read(ref reusedTransactions),
            ReusedSemanticKeys = Interlocked.Read(ref reusedSemanticKeys)
        };

    // Invocation-local reverse links only. A match selects a checkpoint for the normal
    // validation path. It never certifies an allocation or substitutes for HWIR replay.
    internal sealed class VariantIndex
    {
        // A new Open, even of the same address, always requires a fresh decode.
        internal Dictionary<byte[], object> Decoded { get; } = new(ReferenceEqualityComparer.Instance);
        internal (string Snapshot, string Request, CompilerStageGraph Graph)? Semantic { get; set; }
        internal HardwareMemoryBirRequest? Frozen { get; set; }
        internal HardwareRamFsmPlan? Transaction { get; set; }
        internal Dictionary<string, (CompilerStageGraph Graph, byte[] Payload)> Opened { get; } = new(StringComparer.Ordinal);
        private readonly Dictionary<(string Bir, string? Unit), HashSet<string>> architectures = [];
        private readonly Dictionary<string, HashSet<string>> designs = new(StringComparer.Ordinal);

        internal void AddPlan(string bir, string? unit, string pin)
        {
            if (!architectures.TryGetValue((bir, unit), out HashSet<string>? pins))
                architectures.Add((bir, unit), pins = new(StringComparer.Ordinal));
            pins.Add(pin);
        }

        internal void AddDesign(string parent, string pin)
        {
            if (!designs.TryGetValue(parent, out HashSet<string>? pins))
                designs.Add(parent, pins = new(StringComparer.Ordinal));
            pins.Add(pin);
        }

        internal string Select(string bir, string? unit)
        {
            static string Single(HashSet<string> pins) => pins.Count == 1 ? pins.Single() :
                throw new InvalidDataException("Ambiguous retained RAM variant for the same BIR and allocation intent.");
            if (!architectures.TryGetValue((bir, unit), out HashSet<string>? plans)) return bir;
            string architecture = Single(plans);
            return designs.TryGetValue(architecture, out HashSet<string>? matches) ? Single(matches) : architecture;
        }
    }

    private string? Discover(CompilerStageStore store, CompilerStageGraph semantic, CompilerStep terminal,
        string? unit, VariantIndex? index, CancellationToken token, out Dictionary<string, (CompilerStageGraph Graph, byte[] Payload)> opened,
        Dictionary<byte[], object> decoded, string? pinnedBir = null,
        (string Address, CompilerStageGraph Graph, byte[] Payload)? verified = null)
    {
        opened = index?.Opened ?? new(StringComparer.Ordinal);
        int remaining = 32 * 1024 * 1024;
        string? bir = null, architecture = null;
        List<(string Pin, string Parent)> physical = new List<(string Pin, string Parent)>();
        static void Unique(ref string? selected, string address)
        {
            if (selected is not null && selected != address)
                throw new InvalidDataException("Ambiguous retained stages for the same RAM inputs and intent.");
            selected = address;
        }
        foreach ((string? pin, CompilerStageGraph? graph, byte[]? payload) in store.Discover(semantic, index is null ? terminal : CompilerStep.Hwir, token, verified))
        {
            // The manifest address is a hash of the envelope, not a graph key.
            // Bound invocation-local retention, falling back to a fresh Open on cache misses.
            bool cached = payload.Length <= remaining && opened.TryAdd(pin, (graph, payload));
            if (cached) remaining -= payload.Length;
            void Remember(object entry)
            {
                // Charge decoded entries against the same invocation-local byte budget.
                if (!cached || payload.Length > remaining / 3) return;
                remaining -= 3 * payload.Length;
                (index?.Decoded ?? decoded).TryAdd(payload, entry);
            }
            switch (graph.Keys[^1].Step)
            {
                case CompilerStep.Bir:
                    if (pinnedBir is null || pin == pinnedBir) Unique(ref bir, pin);
                    break;
                case CompilerStep.Architecture:
                    ArchitectureEntry plan = Decode<ArchitectureEntry>(payload);
                    Remember(plan);
                    if (index is not null)
                    {
                        if (plan.Schema == CyclicArchitectureSchema && (pinnedBir is null || plan.Bir == pinnedBir))
                        {
                            if (string.IsNullOrEmpty(plan.Bir)) throw new InvalidDataException("Missing RAM variant BIR parent.");
                            index.AddPlan(plan.Bir, plan.TemporalUnit, pin);
                            Unique(ref bir, plan.Bir);
                        }
                        break;
                    }
                    if (plan.Schema is not (CyclicArchitectureSchema or ArchitectureSchema) || plan.TemporalUnit != unit)
                        continue;
                    Unique(ref architecture, pin);
                    Unique(ref bir, plan.Bir);
                    break;
                case CompilerStep.Hwir:
                    HwirEntry design = Decode<HwirEntry>(payload);
                    Remember(design);
                    if (design.Schema != HwirSchema) break;
                    if (string.IsNullOrEmpty(design.Architecture)) throw new InvalidDataException("Missing RAM architecture parent.");
                    if (index is not null) index.AddDesign(design.Architecture, pin);
                    else physical.Add((pin, design.Architecture));
                    break;
            }
        }
        if (architecture is null) return bir;
        string? hwir = null;
        foreach ((string Pin, string Parent) item in physical)
            if (item.Parent == architecture) Unique(ref hwir, item.Pin);
        // The ordinary resume path reopens all parents, rederives keys and checks the physical design.
        return hwir ?? architecture;
    }

    public Task<MemoryBirCheckpointResult> CompileAsync(HardwareMemoryBirRequest request,
        string snapshotSha256, string requestSha256, CompilerStageStore store, string? resumeSha256,
        CancellationToken token = default, CompilerStep stopAfter = CompilerStep.Hwir, string? temporalUnit = null,
        bool selectCompatibleBir = false) =>
        CompileCoreAsync(request, snapshotSha256, requestSha256, store, resumeSha256, null,
            token, stopAfter, temporalUnit, selectCompatibleBir);

    internal Task<MemoryBirCheckpointResult> ResumePhysicalAsync(HardwareMemoryBirRequest request,
        string snapshotSha256, string requestSha256, CompilerStageStore store, string checkpoint,
        string? opcode, CancellationToken token, bool requireHwir = false)
    {
        if (!HardwareBuildSession.IsSha256(checkpoint))
            throw new InvalidDataException("Expected a pinned physical RAM checkpoint.");
        return CompileCoreAsync(request, snapshotSha256, requestSha256, store, checkpoint, null,
            token, CompilerStep.Hwir, opcode, requirePhysical: true, requireHwir: requireHwir);
    }

    // A batch owns the validated bytes just for this invocation. Never cache the handle
    // across requests or expose mutable payloads through a public result.
    internal sealed record BatchBir(string Address, CompilerStageGraph Graph, byte[] Payload,
        RamPhysicalBudget? Budget, VariantIndex? Index, IRamTransactionState Reference, bool AllowMissingBase = false,
        RamArchitectureIntent? Intent = null);

    internal Task<MemoryBirCheckpointResult> DiscoverBatchAsync(HardwareMemoryBirRequest input,
        string snapshot, string requestPin, CompilerStageStore store, VariantIndex index, CancellationToken token, string? pinnedBir = null) =>
        CompileCoreAsync(input, snapshot, requestPin, store, pinnedBir, null, token, CompilerStep.Bir, index: index);

    internal Task<MemoryBirCheckpointResult> CompileBatchVariantAsync(HardwareMemoryBirRequest request,
        string snapshot, string requestPin, CompilerStageStore store, BatchBir batch, string? unit, CancellationToken token) =>
        CompileCoreAsync(request, snapshot, requestPin, store,
            batch.Index?.Select(batch.Address, unit) ?? batch.Address, batch, token, CompilerStep.Hwir, unit);

    private Task<MemoryBirCheckpointResult> CompileCoreAsync(HardwareMemoryBirRequest request,
        string snapshotSha256, string requestSha256, CompilerStageStore store, string? resumeSha256, BatchBir? batch,
        CancellationToken token = default, CompilerStep stopAfter = CompilerStep.Hwir, string? temporalUnit = null,
        bool selectCompatibleBir = false, VariantIndex? index = null, bool requirePhysical = false,
        bool requireHwir = false)
    {
        token.ThrowIfCancellationRequested();
        if (stopAfter is not (CompilerStep.Bir or CompilerStep.Architecture or CompilerStep.Hwir))
            throw new ArgumentOutOfRangeException(nameof(stopAfter));
        static bool Digest(string value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        if (request is null || !request.HasValidMemoryBackings() ||
            !Digest(snapshotSha256) || !Digest(requestSha256) || !Digest(request.Source.SymbolDigest!) ||
            !Digest(request.Source.SourceDigest!) || request.AdditionalImages.Count > 3 ||
            request.InitialBytes.Length is < 2 or > 4096 ||
            request.AdditionalImages.Any(row => row.Key < 0 || row.Value.Length is < 2 or > 4096))
            throw new InvalidDataException("Expected independently pinned bounded memory inputs.");
        if (request.SemanticSnapshotSha256 is { } semanticSnapshot &&
            (!Digest(semanticSnapshot) || !string.Equals(semanticSnapshot, snapshotSha256, StringComparison.Ordinal)))
            throw Incompatible("Bound memory BIR snapshot differs from the orchestration snapshot pin.");
        HardwareMemoryBirRequest? batchFrozen = batch?.Index?.Frozen;
        if (batchFrozen is not null)
        {
            if (batch?.Index?.Semantic is not { } batchSemantic || batchSemantic.Snapshot != snapshotSha256 ||
                batchSemantic.Request != requestSha256 || batchFrozen.SemanticSnapshotSha256 != request.SemanticSnapshotSha256 ||
                batchFrozen.RequireFrontendInputPin != request.RequireFrontendInputPin)
                throw Incompatible("Prepared memory BIR belongs to another request or snapshot contract.");
            HardwareMemoryBirRequest normalized = FreezeRequest(request);
            if (CompilerStageGraph.Hash("memory-batch-request/v1", normalized) !=
                CompilerStageGraph.Hash("memory-batch-request/v1", batchFrozen))
                throw Incompatible("Prepared memory BIR request content changed after batch admission.");
            request = batchFrozen;
        }
        if (!request.Receivers.IsDefault && (request.Receivers.Length is < 1 or > 16 ||
            request.Receivers.Any(r => r is null || r.Fields is not { Count: > 0 and <= 16 } ||
                r.StorageId is not { Length: > 0 and <= 64 } || r.StorageId.Any(c => !char.IsAsciiLetterOrDigit(c) && c != '_') ||
                (uint)r.ParameterOrdinal >= request.Source.ParameterTypes.Count) ||
            request.Receivers.Select(r => r.ParameterOrdinal).Distinct().Count() != request.Receivers.Length))
            throw new InvalidDataException("Invalid receiver image binding.");
        request = batchFrozen ?? FreezeRequest(request);
        HardwareMemoryBirRequest frozen = request;
        if (index is not null) index.Frozen = frozen;
        if (temporalUnit is not null && !RamAllocationPlan.SupportsTemporalUnit(temporalUnit))
            throw new InvalidDataException("Invalid temporal RAM unit opcode.");
        CompilerStageGraph semantic;
        if (batch?.Index?.Semantic is { } cached && ReferenceEquals(batch.Index.Frozen, frozen) &&
            cached.Snapshot == snapshotSha256 && cached.Request == requestSha256)
        {
            semantic = cached.Graph;
            Interlocked.Increment(ref reusedSemanticKeys);
        }
        else
        {
            semantic = new CompilerStageGraph([]).Add(CompilerStep.Semantic, new
            {
                Contract = "circuitweave.memory-bir-checkpoint/v1",
                // Slice is normalized to the same validated offset and length as a range.
                // No change to existing v5 guarded loads or the persisted instruction set.
                SemanticRevision = frozen.RequireFrontendInputPin ? 7 : frozen.SemanticSnapshotSha256 is null ? 5 : 6,
                snapshotSha256, requestSha256, frozen
            });
            if (index is not null) index.Semantic = (snapshotSha256, requestSha256, semantic);
        }
        CompilerStageGraph Graph(byte[] payload)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            string digest = Convert.ToHexStringLower(SHA256.HashData(payload));
            Interlocked.Add(ref birHashTicks, System.Diagnostics.Stopwatch.GetTimestamp() - start);
            Interlocked.Add(ref hashedBytes, payload.Length);
            return semantic.Add(CompilerStep.Bir,
                new { Profile = "bounded-ram-or-transaction-fsm/v1", Sha256 = digest }, CompilerStep.Semantic);
        }

        return work.RunCpuBoundAsync<MemoryBirCheckpointResult>(ct =>
        {
            Dictionary<string, (CompilerStageGraph Graph, byte[] Payload)> discovered = batch?.Index?.Opened ?? new(StringComparer.Ordinal);
            (string Address, CompilerStageGraph Graph, byte[] Payload)? verified = null;
            Dictionary<byte[], object> decoded = new Dictionary<byte[], object>(ReferenceEqualityComparer.Instance);
            if (resumeSha256 is null)
                resumeSha256 = Discover(store, semantic, stopAfter, temporalUnit, index, ct, out discovered, decoded);
            else if (index is not null)
            {
                CompilerStageGraph prefix = semantic;
                if (store.HasPrefixIndex)
                {
                    (CompilerStageGraph Graph, byte[] Payload) pinned = store.Open(resumeSha256, ct);
                    prefix = Graph(pinned.Payload);
                    RequireGraph(pinned.Graph, prefix);
                    verified = (resumeSha256, pinned.Graph, pinned.Payload);
                }
                Discover(store, prefix, stopAfter, temporalUnit, index, ct, out discovered, decoded, resumeSha256, verified);
            }

            // The cache owns decoded bytes for this invocation. Workspace
            // ownership must still be established at each checkpoint use.
            (CompilerStageGraph Graph, byte[] Payload) Reuse(string address,
                (CompilerStageGraph Graph, byte[] Payload) entry)
            {
                ct.ThrowIfCancellationRequested();
                if (store.RequireRetainedOwnership) store.RecheckAddress(address, ct);
                ct.ThrowIfCancellationRequested();
                return entry;
            }
            (CompilerStageGraph Graph, byte[] Payload) OpenSelected(string address) =>
                discovered.TryGetValue(address, out (CompilerStageGraph Graph, byte[] Payload) entry) ? Reuse(address, entry) : store.Open(address, ct);

            (CompilerStageGraph Graph, byte[] Payload)? retained = resumeSha256 is null ? null :
                batch is not null && resumeSha256 == batch.Address ? Reuse(resumeSha256, (batch.Graph, batch.Payload)) :
                verified is { } explicitBir ? Reuse(resumeSha256, (explicitBir.Graph, explicitBir.Payload)) : OpenSelected(resumeSha256);
            CompilerStep? last = retained?.Graph.Keys[^1].Step;
            if (requireHwir && last != CompilerStep.Hwir)
                throw Incompatible("Exact HWIR replay requires a retained HWIR checkpoint.");
            if (requirePhysical && last is not (CompilerStep.Architecture or CompilerStep.Hwir))
                throw Incompatible("Exact physical resume requires an Architecture or HWIR checkpoint.");
            if (last is not (null or CompilerStep.Bir or CompilerStep.Architecture or CompilerStep.Hwir) ||
                !selectCompatibleBir && last is { } step && step > stopAfter)
                throw new InvalidDataException("Unsupported memory checkpoint stage or stop before resumed stage.");

            HwirEntry? savedHwir = last == CompilerStep.Hwir ? Decode<HwirEntry>(retained!.Value.Payload, batch?.Index, decoded) : null;
            if (savedHwir is not null && !Digest(savedHwir.Architecture))
                throw new InvalidDataException("Memory HWIR has no pinned Architecture parent.");
            string? architectureAddress = savedHwir?.Architecture ?? (last == CompilerStep.Architecture ? resumeSha256 : null);
            (CompilerStageGraph Graph, byte[] Payload) savedArchitecture = last == CompilerStep.Architecture ? retained!.Value : architectureAddress is not null
                ? OpenSelected(architectureAddress) : default;
            ArchitectureEntry? architectureEntry = architectureAddress is not null ? Decode<ArchitectureEntry>(savedArchitecture.Payload, batch?.Index, decoded) : null;
            if (requirePhysical && (architectureEntry is null || architectureAddress is null ||
                last == CompilerStep.Hwir && savedHwir?.Architecture != architectureAddress))
                throw Incompatible("Exact physical resume requires the pinned Architecture ancestor.");
            if (architectureEntry is not null && (architectureEntry.Schema is not (ArchitectureSchema or CyclicArchitectureSchema) || !Digest(architectureEntry.Bir)))
                throw new InvalidDataException("Invalid memory architecture checkpoint.");
            bool switchVariant = architectureEntry is not null && architectureEntry.TemporalUnit != temporalUnit;
            if (switchVariant && (!selectCompatibleBir || architectureEntry!.Schema != CyclicArchitectureSchema))
                throw Incompatible("Memory temporal unit differs from the admitted architecture checkpoint.");
            if (!switchVariant && last is { } resumed && resumed > stopAfter)
                throw new InvalidDataException("Cannot stop before the resumed memory stage.");
            string? birAddress = architectureEntry?.Bir ?? (last == CompilerStep.Bir ? resumeSha256 : null);
            if (batch is not null && birAddress != batch.Address)
                throw new InvalidDataException("Retained physical variant belongs to another BIR checkpoint.");
            (CompilerStageGraph Graph, byte[] Payload) birEntry = last == CompilerStep.Bir ? retained!.Value :
                batch is not null ? Reuse(batch.Address, (batch.Graph, batch.Payload)) :
                birAddress is not null ? OpenSelected(birAddress) : default;
            byte[] bir;
            CompilerStageGraph graph;

            if (birAddress is not null)
            {
                if (batch is null) Interlocked.Increment(ref retainedBirReads);
                bir = birEntry.Payload;
                // Explicit indexed discovery already reconstructed this graph from
                // the same private byte array and checked the whole prefix.
                if (batch?.Index?.Transaction is not null && batch.Address == birAddress &&
                    ReferenceEquals(batch.Index.Frozen, frozen) && ReferenceEquals(batch.Payload, bir) &&
                    batch.Graph.Keys is [{ Step: CompilerStep.Semantic } admitted, { Step: CompilerStep.Bir }] &&
                    admitted.Digest == semantic.Keys[0].Digest)
                {
                    // Prepared variants consume the immutable transaction. No payload
                    // bytes cross into decoding, planning or lowering in this branch.
                    graph = batch.Graph;
                }
                else if (verified is { } checkedBir && checkedBir.Address == birAddress &&
                    ReferenceEquals(checkedBir.Payload, bir))
                    graph = checkedBir.Graph;
                else
                {
                    graph = Graph(bir);
                    RequireGraph(birEntry.Graph, graph);
                }
            }
            else
            {
                Interlocked.Increment(ref extractions);
                HardwareMemoryBirResult extracted = frontend.ExtractMemoryBir(frozen, ct);
                if (!extracted.Validation.Accepted)
                    return new(extracted.Validation, semantic, null);
                bir = extracted.Bir ?? throw new InvalidDataException("Memory frontend omitted typed BIR.");
                if (extracted.Validation.Validated is not null)
                    throw new InvalidDataException("Memory BIR extraction returned a materialized design.");
                graph = Graph(bir);
            }

            // Only an invocation-local index can supply the prepared transaction.
            // Retained physical stages still go through allocation and HWIR replay.
            HardwareRamFsmPlan? transaction = batch?.Index?.Transaction;
            if (transaction is not null) Interlocked.Increment(ref reusedTransactions);
            else if (batch is null)
            {
                transaction = frontend.OpenTransactionPlan(frozen, bir, ct);
                if (transaction is not null) Interlocked.Increment(ref preparations);
                if (index is not null) index.Transaction = transaction;
            }
            string? birSha256 = batch?.Reference.BirSha256 ?? transaction?.BirSha256 ??
                frontend.GetMemoryBirSha256(frozen, bir, ct);
            IRamTransactionState? reference = batch?.Reference ?? transaction?.ReferenceState ??
                (birSha256 is null ? null : frontend.OpenTransaction(frozen, bir, birSha256, ct));
            if (transaction is not null && (transaction.BirSha256 != birSha256 ||
                !ReferenceEquals(transaction.ReferenceState, reference)))
                throw new InvalidDataException("Batch transaction differs from its admitted reference.");
            if (reference is not null && (reference.BirSha256 != birSha256 || reference.NextBlock is not null ||
                reference.EnabledEdges != 0 || reference.OutValid || reference.MaximumEnabledEdges is < 2 or > RamLoopBound.LogicalEdgeLimit))
                throw new InvalidDataException("Memory reference state differs from the admitted BIR or reset phase.");
            birAddress ??= store.Retain(graph, bir, ct);
            void ValidateTransaction(HwValidatedDesign candidate, RamAllocationPlan physical)
            {
                ct.ThrowIfCancellationRequested();
                if (reference is null || candidate.TransactionFsm is not { } control)
                    throw new InvalidDataException("Missing transaction reference or control contract.");
                RamControlBinding.ValidatePhysical(reference.LoopBound, candidate,
                    TransactionFsmTiming.From(control), physical);
                RamExecutionState.RequireResetImage(physical, reference, candidate.Design.Modules.Single());
            }
            if (switchVariant)
            {
                // Validate the supplied descendant against its own selection before discarding
                // physical stages. Only the common, independently admitted BIR crosses variants.
                ArchitectureEntry source = architectureEntry!;
                if (reference is null || source.Implementation != "transaction-fsm/v1" ||
                    source.Allocation is not { } oldPlan || oldPlan.BirSha256 != birSha256 ||
                    oldPlan.Opcode != source.TemporalUnit ||
                    transaction is null && frontend.SelectMemoryArchitecture(frozen, bir, ct) != source.Implementation)
                    throw new InvalidDataException("Incompatible cyclic architecture ancestor.");
                Interlocked.Increment(ref revalidations);
                RamAllocationPlan checkedPlan = transaction?.Allocate(source.TemporalUnit, oldPlan, false, ct) ??
                    frontend.PlanTransaction(frozen, bir, source.TemporalUnit, oldPlan, ct);
                ArchitectureEntry checkedEntry = source with { Allocation = checkedPlan };
                if (!JsonSerializer.SerializeToUtf8Bytes(checkedEntry, Wire).AsSpan().SequenceEqual(savedArchitecture.Payload))
                    throw new InvalidDataException("Retained allocation differs from its BIR.");
                CompilerStageGraph oldGraph = graph.Add(CompilerStep.Architecture, checkedEntry, CompilerStep.Bir);
                RequireGraph(savedArchitecture.Graph, oldGraph);
                if (savedHwir is not null)
                {
                    HwValidatedDesign previous = OpenHwir(savedHwir, ct).Validated!;
                    Interlocked.Increment(ref replays);
                    HwValidationResult replay = transaction?.MaterializeAllocation(checkedPlan, ct) ??
                        frontend.MaterializeTransaction(frozen, bir, checkedPlan, ct);
                    RequireReplay(replay, previous, savedHwir);
                    ValidateTransaction(previous, checkedPlan);
                    RequireGraph(retained!.Value.Graph, oldGraph.Add(CompilerStep.Hwir,
                        new { Schema = HwirSchema, previous.CanonicalDigest, savedHwir.Ports, savedHwir.Nodes },
                        CompilerStep.Architecture));
                }
                ct.ThrowIfCancellationRequested();
                architectureEntry = null;
                architectureAddress = null;
                savedHwir = null;
            }
            HwValidationResult partial = new HwValidationResult(true, null, []);
            if (stopAfter == CompilerStep.Bir)
            {
                // The batch must keep this exact admitted envelope even on a fresh
                // extraction or when the optional discovery cache was full.
                if (index is not null) index.Opened[birAddress] = (graph, bir);
                return new(partial, graph, birAddress) { BirCheckpointSha256 = birAddress, BirSha256 = birSha256, ReferenceState = reference };
            }

            string implementation = transaction is not null ? "transaction-fsm/v1" :
                frontend.SelectMemoryArchitecture(frozen, bir, ct);
            if (implementation is not ("bounded-ram-1r1w/v1" or "transaction-fsm/v1"))
                throw new InvalidDataException("Unsupported memory architecture strategy.");
            if (temporalUnit is not null && implementation != "transaction-fsm/v1")
                throw new InvalidDataException("Temporal RAM variants require a transaction FSM.");
            bool cyclic = implementation == "transaction-fsm/v1";
            string schema = cyclic ? CyclicArchitectureSchema : ArchitectureSchema;
            if (architectureEntry is not null && (architectureEntry.Schema != schema ||
                architectureEntry.Implementation != implementation || (architectureEntry.Allocation is not null) != cyclic))
                throw new InvalidDataException("Architecture checkpoint has no matching resource plan. Resume from Bir.");
            if (cyclic && reference is null)
                throw new InvalidDataException("Cyclic architecture requires a reference state from a v2 BIR.");
            if (cyclic)
            {
                if (architectureEntry is null) Interlocked.Increment(ref plans);
                else Interlocked.Increment(ref revalidations);
            }
            bool exploring = (batch?.Budget is not null || batch?.AllowMissingBase == true) && architectureEntry is null;
            // Exact publication must always enter the retained-plan validation branch.
            // Passing null to Allocate/PlanTransaction would invoke a fresh search.
            if (requirePhysical && (!cyclic || architectureEntry?.Allocation is null))
                throw Incompatible("Exact physical resume requires the retained allocation.");
            RamAllocationPlan? allocation = !cyclic ? null : transaction is not null
                ? transaction.Allocate(temporalUnit, architectureEntry?.Allocation, exploring, ct)
                : exploring ? frontend.PlanExploration(frozen, bir, temporalUnit, ct)
                : frontend.PlanTransaction(frozen, bir, temporalUnit, architectureEntry?.Allocation, ct);
            if (cyclic && (allocation is null || allocation.BirSha256 != birSha256 || allocation.Opcode != temporalUnit))
                throw new InvalidDataException("Allocation differs from the admitted BIR or requested opcode.");
            ArchitectureEntry plan = new ArchitectureEntry(schema, birAddress, implementation, temporalUnit, allocation);
            graph = graph.Add(CompilerStep.Architecture, plan, CompilerStep.Bir);
            if (architectureEntry is not null)
            {
                if (!JsonSerializer.SerializeToUtf8Bytes(plan, Wire).AsSpan().SequenceEqual(savedArchitecture.Payload))
                    throw new InvalidDataException("Memory architecture differs from its admitted BIR.");
                RequireGraph(savedArchitecture.Graph, graph);
            }
            // Retained HWIR must pass replay and lineage checks before budget classification.
            if (savedHwir is null && batch?.Budget is { } budget && allocation?.MinimumOperators is { } demand)
            {
                RamPhysicalBudget minimum = new RamPhysicalBudget(demand.Add, demand.Mul);
                if (!budget.Allows(minimum)) throw new RamOperatorLimitException(minimum);
            }
            // Never retain an architecture whose expanded read/execute/commit
            // schedule cannot be encoded by the transaction HWIR timing contract.
            if (allocation is not null && reference is not null &&
                !allocation.TryMaximumEnabledEdges(reference.MaximumEnabledEdges, out int physicalEdges))
            {
                string reason = $"Scheduled RAM requires {physicalEdges} enabled edges, exceeding the transaction limit.";
                if (exploring) throw new RamCapacityUnavailableException(reason, searchExhausted: true);
                throw new InvalidDataException(reason);
            }
            // Single-flight FSM admission uses the same conservative bound as
            // the materializer. Never bypass replay of a retained HWIR or the
            // measured operator-budget rejection that takes precedence.
            if (savedHwir is null && batch is { Budget: null, Intent: { } constraints } &&
                allocation is not null && reference is not null &&
                (constraints.MaximumEnabledEdges.HasValue || constraints.MaximumInitiationInterval.HasValue))
            {
                ct.ThrowIfCancellationRequested();
                int edges = allocation.MaximumEnabledEdges(reference.MaximumEnabledEdges);
                if (edges > constraints.MaximumEnabledEdges || edges > constraints.MaximumInitiationInterval)
                    throw new RamTimingLimitException(new(edges, edges));
            }
            architectureAddress ??= store.Retain(graph, JsonSerializer.SerializeToUtf8Bytes(plan, Wire), ct);
            if (stopAfter == CompilerStep.Architecture)
                return new(partial, graph, architectureAddress)
                    { BirCheckpointSha256 = birAddress, ArchitectureCheckpointSha256 = architectureAddress, BirSha256 = birSha256, ReferenceState = reference, Allocation = allocation };

            if (savedHwir is null) Interlocked.Increment(ref materializations);
            HwValidationResult Materialize() => allocation is null
                ? frontend.MaterializeMemoryBir(frozen, bir, ct, temporalUnit)
                : transaction?.MaterializeAllocation(allocation, ct) ?? frontend.MaterializeTransaction(frozen, bir, allocation, ct);
            HwValidationResult validation = savedHwir is not null ? OpenHwir(savedHwir, ct) : Materialize();
            if (!validation.Accepted || validation.Validated is not { } design)
                return new(validation, graph, architectureAddress)
                    { BirCheckpointSha256 = birAddress, ArchitectureCheckpointSha256 = architectureAddress, BirSha256 = birSha256, ReferenceState = reference, Allocation = allocation };
            if (design.Design.Toolchain.HardwareLanguageProfile != (implementation == "transaction-fsm/v1"
                    ? HwClockedProfiles.TransactionFsm : HwClockedProfiles.BoundedRam1R1W))
                throw new InvalidDataException("Memory HWIR differs from the selected architecture.");
            // Replay the admitted BIR and plan to verify every data, guard and commit edge.
            if (savedHwir is not null)
            {
                Interlocked.Increment(ref replays);
                HwValidationResult replay = Materialize();
                RequireReplay(replay, design, savedHwir);
            }
            if (allocation is not null) ValidateTransaction(design, allocation);
            HwModule module = design.Design.Modules.Single();
            HwirEntry hwir = savedHwir ?? new HwirEntry(HwirSchema, architectureAddress, new CanonicalHwirSerializer().Serialize(design),
                module.Ports.Select(p => p.Name).ToArray(), module.Nodes.Select(n => n.Id).ToArray());
            graph = graph.Add(CompilerStep.Hwir, new { Schema = HwirSchema, design.CanonicalDigest, hwir.Ports, hwir.Nodes },
                CompilerStep.Architecture);
            if (savedHwir is not null)
                RequireGraph(retained!.Value.Graph, graph);
            string hwirAddress = savedHwir is not null ? resumeSha256! :
                store.Retain(graph, JsonSerializer.SerializeToUtf8Bytes(hwir, Wire), ct);
            return new(validation, graph, hwirAddress)
            {
                BirCheckpointSha256 = birAddress, ArchitectureCheckpointSha256 = architectureAddress,
                BirSha256 = birSha256, ReferenceState = reference, Allocation = allocation,
                ReplayedHwirSha256 = requirePhysical && savedHwir is not null
                    ? Convert.ToHexStringLower(SHA256.HashData(savedHwir.Bytes)) : null
            };
        }, token);
    }

    private static HardwareMemoryBirRequest FreezeRequest(HardwareMemoryBirRequest request) => request with
    {
        Receivers = request.Receivers.IsDefault ? default : [.. request.Receivers.OrderBy(r => r.ParameterOrdinal)
            .Select(r => r with { Fields = r.Fields.WithComparers(StringComparer.Ordinal) })],
        Source = request.Source with { ParameterTypes = [.. request.Source.ParameterTypes] },
        InitialBytes = request.InitialBytes.ToArray(),
        AdditionalImages = request.AdditionalImages.OrderBy(row => row.Key)
            .ToImmutableSortedDictionary(row => row.Key, row => (ReadOnlyMemory<byte>)row.Value.ToArray())
    };

    // Earlier FSM entries described intent only. Their common semantic BIR remains reusable.
    private const string CyclicArchitectureSchema = "circuitweave.memory-architecture-checkpoint/v3";
    private const string ArchitectureSchema = "circuitweave.memory-architecture-checkpoint/v1";
    private const string HwirSchema = "circuitweave.memory-hwir-checkpoint/v1";
    private sealed record ArchitectureEntry(string Schema, string Bir, string Implementation,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? TemporalUnit = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RamAllocationPlan? Allocation = null);
    private sealed record HwirEntry(string Schema, string Architecture, byte[] Bytes, string[] Ports, string[] Nodes);

    private static readonly JsonSerializerOptions Wire = new()
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 16
    };

    private T Decode<T>(byte[] bytes, VariantIndex? index = null, Dictionary<byte[], object>? decodedCache = null) where T : class
    {
        Dictionary<byte[], object>? cache = index?.Decoded ?? decodedCache;
        if (cache is not null && cache.TryGetValue(bytes, out object? entry) && entry is T decoded)
        {
            Interlocked.Increment(ref reusedDecodes);
            return decoded;
        }
        Interlocked.Increment(ref decodes);
        Interlocked.Add(ref decodedBytes, bytes.Length);
        long start = System.Diagnostics.Stopwatch.GetTimestamp();
        try { return JsonSerializer.Deserialize<T>(bytes, Wire) ?? throw new InvalidDataException("Missing memory stage payload."); }
        catch (JsonException error)
        {
            throw new InvalidDataException("Invalid memory stage payload schema or fields.", error);
        }
        finally { Interlocked.Add(ref decodeTicks, System.Diagnostics.Stopwatch.GetTimestamp() - start); }
    }

    public const string IncompatibleCheckpoint = "incompatibleMemoryCheckpoint";

    private static InvalidDataException Incompatible(string message) =>
        new(message) { Data = { ["reasonCode"] = IncompatibleCheckpoint } };

    private static void RequireGraph(CompilerStageGraph retained, CompilerStageGraph current)
    {
        if (retained.Keys.Length != current.Keys.Length || retained.Keys.Zip(current.Keys).Any(pair =>
            pair.First.Step != pair.Second.Step || pair.First.Digest != pair.Second.Digest ||
            !pair.First.Dependencies.SequenceEqual(pair.Second.Dependencies)))
            throw Incompatible("Memory checkpoint differs from the admitted inputs, semantic revision or stage dependencies. Run fresh without a resume pin.");
    }

    private static void RequireReplay(HwValidationResult replay, HwValidatedDesign reopened, HwirEntry entry)
    {
        // Canonicalization sorts declarations. Positional interface and node order
        // are retained separately and must match the admitted materialization too.
        if (!replay.Accepted || replay.Validated is not { } expected ||
            expected.CanonicalDigest != reopened.CanonicalDigest || expected.Design.Modules is not [var module] ||
            !module.Ports.Select(p => p.Name).SequenceEqual(entry.Ports, StringComparer.Ordinal) ||
            !module.Nodes.Select(n => n.Id).SequenceEqual(entry.Nodes, StringComparer.Ordinal))
            throw new InvalidDataException("Retained memory wiring or declaration order differs from its admitted BIR and architecture.");
    }

    private static HwValidationResult OpenHwir(HwirEntry entry, CancellationToken token)
    {
        if (entry.Schema != HwirSchema || entry.Bytes is not { Length: > 0 } || entry.Ports is null || entry.Nodes is null)
            throw new InvalidDataException("Incomplete memory HWIR checkpoint.");
        CanonicalHwirSerializer codec = new CanonicalHwirSerializer();
        HwDesign design = codec.Deserialize(entry.Bytes);
        if (design.Modules is not [var module] || module.Contract is null)
            throw new InvalidDataException("Memory HWIR checkpoint requires a standalone module.");
        HwPortContract[] ports = Order(entry.Ports, module.Ports, port => port.Name);
        HwNode[] nodes = Order(entry.Nodes, module.Nodes, node => node.Id);
        design = design with { Modules = [module with
        {
            Ports = ports, Nodes = nodes, Contract = module.Contract with { Ports = ports }
        }] };
        HwValidationResult result = new FailClosedHardwareIrValidator().Validate(design, token);
        if (!result.Accepted || result.Validated is not { } validated || !entry.Bytes.AsSpan().SequenceEqual(codec.Serialize(validated)))
            throw new InvalidDataException("Reopened memory HWIR failed validation or canonical replay.");
        return result;

        static T[] Order<T>(string[] order, IReadOnlyList<T> rows, Func<T, string> id)
        {
            global::System.Collections.Generic.Dictionary<string, T> byId = rows.ToDictionary(id, StringComparer.Ordinal);
            if (order.Length != byId.Count || order.Distinct(StringComparer.Ordinal).Count() != byId.Count ||
                order.Any(key => key is null || !byId.ContainsKey(key)))
                throw new InvalidDataException("Invalid declaration order in memory HWIR checkpoint.");
            return order.Select(key => byId[key]).ToArray();
        }
    }
}
