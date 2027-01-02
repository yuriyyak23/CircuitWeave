using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>Stores admitted semantic projections without treating the stored bytes as admission evidence.</summary>
internal static class SemanticCheckpointCodec
{
    private const string Schema = "circuitweave.semantic-checkpoint/v1";
    private const int MaximumBytes = 64 * 1024 * 1024;

    private sealed record Source(string RootId, string BindingSha256, string RequestSha256,
        string SymbolDigest, string TypedBodyDigest, string BehavioralDigest,
        BehavioralScheduleProjectionV1 Projection, CheckpointDesign Candidate);

    private sealed record Payload(string Schema, string InputsId, HwToolchainIdentity Toolchain,
        string SemanticId, string BirId, Source[] Sources);

    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true,
        AllowDuplicateProperties = false,
        MaxDepth = 48,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
    };

    internal static byte[] Encode(HardwareSemanticGraph graph, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(graph);
        token.ThrowIfCancellationRequested();
        if (graph.Sources.IsDefaultOrEmpty || graph.Sources.Length != graph.RootBindings.Length)
            throw new InvalidDataException("Semantic graph is incomplete.");
        Source[] sources = graph.Sources.Select((source, index) =>
        {
            token.ThrowIfCancellationRequested();
            BehavioralScheduleProjectionV1 projection = source.Projection ?? throw new InvalidDataException("Missing admitted BIR projection.");
            HwDesign candidate = source.Candidate ?? throw new InvalidDataException("Missing admitted semantic candidate.");
            BehavioralScheduleProjectionV1 frozen = FreezeForWire(projection, token);
            return new Source(graph.RootBindings[index].Binding.BindingId,
                BindingDigest(graph.RootBindings[index], token), RequestDigest(graph.RootBindings[index].Request, token),
                frozen.SymbolDigest, frozen.TypedBodyDigest, frozen.BehavioralDigest,
                frozen, CheckpointDesign.Capture(candidate));
        }).ToArray();
        token.ThrowIfCancellationRequested();
        return SerializeBounded(new Payload(Schema, graph.InputsId,
            graph.Toolchain, graph.SemanticId, graph.BirId, sources), token);
    }

    internal static HardwareSemanticGraph Decode(byte[] bytes,
        ImmutableArray<ScheduleRootSource> bindings, HardwareSemanticGraph reprojected, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        token.ThrowIfCancellationRequested();
        if (bytes.Length is < 1 or > MaximumBytes || bindings.IsDefaultOrEmpty || bindings.Length > 16)
            throw new InvalidDataException("Invalid semantic checkpoint size or bindings.");
        // A self-consistent checkpoint is insufficient. Compare against a fresh
        // projection from the current pinned source before opening stored HWIR.
        byte[] retained = SnapshotBytes(bytes, token);
        byte[] expected = Encode(reprojected, token);
        token.ThrowIfCancellationRequested();
        if (!EqualBytes(retained, expected, token))
            throw new InvalidDataException("Semantic checkpoint differs from the current source projection.");
        Payload payload = JsonSerializer.Deserialize<Payload>(retained, Options)
            ?? throw new InvalidDataException("Missing semantic checkpoint payload.");
        if (payload.Schema != Schema || payload.Sources is null || payload.Sources.Length != bindings.Length ||
            !EqualBytes(retained, SerializeBounded(payload, token), token))
            throw new InvalidDataException("Semantic checkpoint is malformed or noncanonical.");

        ImmutableArray<BehavioralScheduleProjectionResult>.Builder results = ImmutableArray.CreateBuilder<BehavioralScheduleProjectionResult>(bindings.Length);
        string? inputId = bindings[0].Request.SourceInputsDigest;
        HwToolchainIdentity toolchain = bindings[0].Request.Toolchain;
        if (inputId is null || payload.InputsId != inputId || payload.Toolchain != toolchain ||
            bindings.Any(b => b.Request.SourceInputsDigest != inputId || b.Request.Toolchain != toolchain))
            throw new InvalidDataException("Semantic checkpoint inputs or toolchain differ from current admission.");

        for (int i = 0; i < bindings.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            Source? stored = payload.Sources[i];
            ScheduleRootSource binding = bindings[i];
            if (stored is null || stored.RootId != binding.Binding.BindingId ||
                stored.BindingSha256 != BindingDigest(binding, token) || stored.RequestSha256 != RequestDigest(binding.Request, token) ||
                stored.Projection is null || stored.Candidate is null ||
                stored.SymbolDigest != stored.Projection.SymbolDigest ||
                stored.TypedBodyDigest != stored.Projection.TypedBodyDigest ||
                stored.BehavioralDigest != stored.Projection.BehavioralDigest)
                throw new InvalidDataException("Semantic checkpoint differs from a current root contract.");
            HwDesign candidate = stored.Candidate.Open();
            // Re-admit stored structure against the current fail-closed HWIR validator.
            HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(candidate, token);
            token.ThrowIfCancellationRequested();
            byte[] canonicalCandidate = validation.Validated is null
                ? [] : new CanonicalHwirSerializer().Serialize(validation.Validated);
            token.ThrowIfCancellationRequested();
            if (!validation.Accepted || validation.Validated is null ||
                !EqualBytes(stored.Candidate.Bytes, canonicalCandidate, token))
                throw new InvalidDataException("Semantic checkpoint candidate failed current HWIR admission.");
            HardwareSchedulingStages.ValidateRoot(stored.Projection, candidate, token);
            // The wire projection has already matched fresh admission byte for byte.
            // Carry forward admission-only evidence from that fresh projection.
            BehavioralScheduleProjectionV1 projection = Freeze(reprojected.Sources[i].Projection!, token);
            results.Add(new BehavioralScheduleProjectionResult(projection, null) { Candidate = candidate });
        }

        token.ThrowIfCancellationRequested();
        HardwareSemanticGraph graph = new HardwareSemanticGraph(inputId, toolchain, bindings, results.MoveToImmutable());
        if (graph.SemanticId != payload.SemanticId || graph.BirId != payload.BirId)
            throw new InvalidDataException("Semantic checkpoint identities differ from recomputed identities.");
        if (!EqualBytes(bytes, retained, token))
            throw new InvalidDataException("Semantic checkpoint changed during admission.");
        return graph;
    }

    // Call only after the codec-specific length check. Validate and parse
    // this same private copy even when the caller can still write its array.
    internal static byte[] SnapshotBytes(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        byte[] retained = new byte[bytes.Length];
        const int ChunkBytes = 64 * 1024;
        for (int offset = 0; offset < bytes.Length;)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min(ChunkBytes, bytes.Length - offset);
            bytes.Slice(offset, count).CopyTo(retained.AsSpan(offset, count));
            offset += count;
        }
        token.ThrowIfCancellationRequested();
        return retained;
    }

    private static bool EqualBytes(ReadOnlySpan<byte> left, ReadOnlySpan<byte> right, CancellationToken token)
    {
        if (left.Length != right.Length) return false;
        const int ChunkBytes = 64 * 1024;
        for (int offset = 0; offset < left.Length;)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min(ChunkBytes, left.Length - offset);
            if (!left.Slice(offset, count).SequenceEqual(right.Slice(offset, count))) return false;
            offset += count;
        }
        token.ThrowIfCancellationRequested();
        return true;
    }

    private static byte[] SerializeBounded(Payload payload, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using BoundedOutput output = new(token);
        JsonSerializer.Serialize(output, payload, Options);
        token.ThrowIfCancellationRequested();
        return output.ToArray(token);
    }

    // Reject oversized writes before expanding the output buffer. This bound
    // does not cover serializer working buffers or the in-memory source graph.
    private sealed class BoundedOutput(CancellationToken token) : Stream
    {
        private readonly MemoryStream buffer = new();

        internal byte[] ToArray(CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            int length = checked((int)buffer.Length);
            byte[] copy = GC.AllocateUninitializedArray<byte>(length);
            if (!buffer.TryGetBuffer(out ArraySegment<byte> source) || source.Array is null)
                throw new InvalidOperationException("Semantic checkpoint output buffer is not accessible.");
            const int ChunkBytes = 64 * 1024;
            for (int offset = 0; offset < length;)
            {
                token.ThrowIfCancellationRequested();
                int count = Math.Min(ChunkBytes, length - offset);
                source.Array.AsSpan(source.Offset + offset, count).CopyTo(copy.AsSpan(offset, count));
                offset += count;
            }
            token.ThrowIfCancellationRequested();
            return copy;
        }
        public override bool CanRead => false;
        public override bool CanSeek => false;
        public override bool CanWrite => true;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }

        public override void Flush() => token.ThrowIfCancellationRequested();
        public override int Read(byte[] data, int offset, int count) => throw new NotSupportedException();
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] data, int offset, int count) => Write(data.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> data)
        {
            token.ThrowIfCancellationRequested();
            long required = buffer.Length + data.Length;
            if (required > MaximumBytes)
                throw new InvalidDataException("Semantic checkpoint exceeds its byte budget.");
            if (required > buffer.Capacity)
                buffer.Capacity = (int)Math.Min(MaximumBytes, Math.Max(required, Math.Max(256L, 2L * buffer.Capacity)));
            buffer.Write(data);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) buffer.Dispose();
            base.Dispose(disposing);
        }
    }

    internal static BehavioralScheduleProjectionV1 FreezeForWire(BehavioralScheduleProjectionV1 projection,
        CancellationToken token)
    {
        BehavioralScheduleProjectionV1 frozen = Freeze(projection, token);
        return frozen with { InputArgumentOrdinals = OrderProjectionOrdinals(frozen.InputArgumentOrdinals, token) };
    }

    private static BehavioralScheduleProjectionV1 Freeze(BehavioralScheduleProjectionV1 projection,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(projection);
        BehavioralScheduleOperationV1[] operations = SnapshotProjectionList(projection.Operations, token);
        for (int i = 0; i < operations.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            BehavioralScheduleOperationV1 operation = operations[i]
                ?? throw new InvalidDataException("Semantic projection contains a null operation.");
            operations[i] = operation with
            {
                OperandValueIds = Array.AsReadOnly(SnapshotProjectionList(operation.OperandValueIds, token))
            };
        }
        return projection with
        {
            InputValueIds = Array.AsReadOnly(SnapshotProjectionList(projection.InputValueIds, token)),
            Operations = Array.AsReadOnly(operations),
            ReturnValueIds = Array.AsReadOnly(SnapshotProjectionList(projection.ReturnValueIds, token)),
            InputArgumentOrdinals = SnapshotProjectionDictionary(projection.InputArgumentOrdinals, token)
        };
    }

    private static T[] SnapshotProjectionList<T>(IReadOnlyList<T>? values, CancellationToken token)
    {
        if (values is null) throw new InvalidDataException("Semantic projection collection is missing.");
        token.ThrowIfCancellationRequested();
        int count = values.Count;
        if (count < 0) throw new InvalidDataException("Semantic projection collection has an invalid count.");
        T[] snapshot = new T[count];
        try
        {
            using IEnumerator<T> enumerator = values.GetEnumerator();
            for (int i = 0; i < count; i++)
            {
                token.ThrowIfCancellationRequested();
                if (!enumerator.MoveNext())
                    throw new InvalidDataException("Semantic projection collection changed during snapshot.");
                snapshot[i] = enumerator.Current;
            }
            if (enumerator.MoveNext())
                throw new InvalidDataException("Semantic projection collection changed during snapshot.");
        }
        catch (Exception exception) when (exception is ArgumentOutOfRangeException or InvalidOperationException)
        {
            throw new InvalidDataException("Semantic projection collection changed during snapshot.", exception);
        }
        if (values.Count != count)
            throw new InvalidDataException("Semantic projection collection changed during snapshot.");
        return snapshot;
    }

    private static ImmutableDictionary<string, int> SnapshotProjectionDictionary(
        IReadOnlyDictionary<string, int>? values, CancellationToken token)
    {
        if (values is null) throw new InvalidDataException("Semantic projection ordinals are missing.");
        token.ThrowIfCancellationRequested();
        int count = values.Count;
        if (count < 0) throw new InvalidDataException("Semantic projection ordinal count is invalid.");
        ImmutableDictionary<string, int>.Builder snapshot = ImmutableDictionary.CreateBuilder<string, int>(StringComparer.Ordinal);
        try
        {
            foreach (KeyValuePair<string, int> pair in values)
            {
                token.ThrowIfCancellationRequested();
                if (snapshot.Count >= count || pair.Key is null || snapshot.ContainsKey(pair.Key))
                    throw new InvalidDataException("Semantic projection ordinals changed during snapshot.");
                snapshot.Add(pair.Key, pair.Value);
            }
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidDataException("Semantic projection ordinals changed during snapshot.", exception);
        }
        if (snapshot.Count != count || values.Count != count)
            throw new InvalidDataException("Semantic projection ordinals changed during snapshot.");
        return snapshot.ToImmutable();
    }

    private static Dictionary<string, int> OrderProjectionOrdinals(
        IReadOnlyDictionary<string, int> values, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        KeyValuePair<string, int>[] ordered = new KeyValuePair<string, int>[values.Count];
        int index = 0;
        foreach (KeyValuePair<string, int> pair in values)
        {
            token.ThrowIfCancellationRequested();
            if (index >= ordered.Length)
                throw new InvalidDataException("Semantic projection ordinal count changed during ordering.");
            ordered[index++] = pair;
        }
        if (index != ordered.Length)
            throw new InvalidDataException("Semantic projection ordinal count changed during ordering.");

        ordered = SortProjectionOrdinals(ordered, token);
        Dictionary<string, int> result = new(ordered.Length, StringComparer.Ordinal);
        foreach (KeyValuePair<string, int> pair in ordered)
        {
            token.ThrowIfCancellationRequested();
            result.Add(pair.Key, pair.Value);
        }
        token.ThrowIfCancellationRequested();
        return result;
    }

    private static KeyValuePair<string, int>[] SortProjectionOrdinals(
        KeyValuePair<string, int>[] values, CancellationToken token)
    {
        KeyValuePair<string, int>[] source = values;
        KeyValuePair<string, int>[] target = new KeyValuePair<string, int>[values.Length];
        for (long runLength = 1; runLength < values.Length; runLength *= 2)
        {
            token.ThrowIfCancellationRequested();
            long runWidth = runLength * 2;
            for (long start = 0; start < values.Length; start += runWidth)
            {
                token.ThrowIfCancellationRequested();
                int left = (int)start;
                int middle = (int)Math.Min(start + runLength, values.Length);
                int end = (int)Math.Min(start + runWidth, values.Length);
                int first = left;
                int second = middle;
                int destination = left;
                while (first < middle && second < end)
                {
                    token.ThrowIfCancellationRequested();
                    if (StringComparer.Ordinal.Compare(source[first].Key, source[second].Key) <= 0)
                        target[destination++] = source[first++];
                    else
                        target[destination++] = source[second++];
                }
                while (first < middle)
                {
                    token.ThrowIfCancellationRequested();
                    target[destination++] = source[first++];
                }
                while (second < end)
                {
                    token.ThrowIfCancellationRequested();
                    target[destination++] = source[second++];
                }
            }
            (source, target) = (target, source);
        }
        token.ThrowIfCancellationRequested();
        return source;
    }

    private static string BindingDigest(ScheduleRootSource source, CancellationToken token) =>
        CompilerStageGraph.Hash("semantic-binding/v1", new
    {
        source.Binding.BindingId, source.Binding.Hardware, source.Binding.Source, source.Binding.Implementation,
        source.Binding.Policy, source.Binding.Status, source.Binding.Evidence, source.Binding.Revision, source.Binding.BlockReason
    }, token);

    private static string RequestDigest(CircuitWeave.Frontend.HardwareSourceRequest request, CancellationToken token) =>
        CompilerStageGraph.Hash("semantic-request/v2", new
        {
            request.SourceInputsDigest, request.Toolchain,
            request.SourcePaths, request.OwnedBodyReferences, request.MetadataOnlyReferences,
            request.RootSelectors, request.RetainBehavioralBoundary
        }, token);
}
