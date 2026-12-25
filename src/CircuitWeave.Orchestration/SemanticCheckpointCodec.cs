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
            return new Source(graph.RootBindings[index].Binding.BindingId,
                BindingDigest(graph.RootBindings[index]), RequestDigest(graph.RootBindings[index].Request),
                projection.SymbolDigest, projection.TypedBodyDigest, projection.BehavioralDigest,
                Freeze(projection) with
                {
                    InputArgumentOrdinals = projection.InputArgumentOrdinals.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                        .ToDictionary(StringComparer.Ordinal)
                }, CheckpointDesign.Capture(candidate));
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
        byte[] expected = Encode(reprojected, token);
        token.ThrowIfCancellationRequested();
        if (!bytes.AsSpan().SequenceEqual(expected))
            throw new InvalidDataException("Semantic checkpoint differs from the current source projection.");
        Payload payload = JsonSerializer.Deserialize<Payload>(bytes, Options)
            ?? throw new InvalidDataException("Missing semantic checkpoint payload.");
        if (payload.Schema != Schema || payload.Sources is null || payload.Sources.Length != bindings.Length ||
            !bytes.AsSpan().SequenceEqual(SerializeBounded(payload, token)))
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
                stored.BindingSha256 != BindingDigest(binding) || stored.RequestSha256 != RequestDigest(binding.Request) ||
                stored.Projection is null || stored.Candidate is null ||
                stored.SymbolDigest != stored.Projection.SymbolDigest ||
                stored.TypedBodyDigest != stored.Projection.TypedBodyDigest ||
                stored.BehavioralDigest != stored.Projection.BehavioralDigest)
                throw new InvalidDataException("Semantic checkpoint differs from a current root contract.");
            HwDesign candidate = stored.Candidate.Open();
            // Re-admit stored structure against the current fail-closed HWIR validator.
            HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(candidate, token);
            if (!validation.Accepted || validation.Validated is null ||
                !stored.Candidate.Bytes.AsSpan().SequenceEqual(new CanonicalHwirSerializer().Serialize(validation.Validated)))
                throw new InvalidDataException("Semantic checkpoint candidate failed current HWIR admission.");
            HardwareSchedulingStages.ValidateRoot(stored.Projection, candidate, token);
            BehavioralScheduleProjectionV1 projection = Freeze(stored.Projection);
            results.Add(new BehavioralScheduleProjectionResult(projection, null) { Candidate = candidate });
        }

        token.ThrowIfCancellationRequested();
        HardwareSemanticGraph graph = new HardwareSemanticGraph(inputId, toolchain, bindings, results.MoveToImmutable());
        if (graph.SemanticId != payload.SemanticId || graph.BirId != payload.BirId)
            throw new InvalidDataException("Semantic checkpoint identities differ from recomputed identities.");
        return graph;
    }

    private static byte[] SerializeBounded(Payload payload, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using BoundedOutput output = new(token);
        JsonSerializer.Serialize(output, payload, Options);
        token.ThrowIfCancellationRequested();
        return output.ToArray();
    }

    // Reject oversized writes before expanding the output buffer. This bound
    // does not cover serializer working buffers or the in-memory source graph.
    private sealed class BoundedOutput(CancellationToken token) : Stream
    {
        private readonly MemoryStream buffer = new();

        internal byte[] ToArray() => buffer.ToArray();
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

    private static BehavioralScheduleProjectionV1 Freeze(BehavioralScheduleProjectionV1 projection) =>
        projection with
        {
            InputValueIds = Array.AsReadOnly(projection.InputValueIds.ToArray()),
            Operations = Array.AsReadOnly(projection.Operations.Select(operation => operation with
            {
                OperandValueIds = Array.AsReadOnly(operation.OperandValueIds.ToArray())
            }).ToArray()),
            ReturnValueIds = Array.AsReadOnly(projection.ReturnValueIds.ToArray()),
            InputArgumentOrdinals = projection.InputArgumentOrdinals.ToImmutableDictionary(StringComparer.Ordinal)
        };

    private static string BindingDigest(ScheduleRootSource source) => CompilerStageGraph.Hash("semantic-binding/v1", new
    {
        source.Binding.BindingId, source.Binding.Hardware, source.Binding.Source, source.Binding.Implementation,
        source.Binding.Policy, source.Binding.Status, source.Binding.Evidence, source.Binding.Revision, source.Binding.BlockReason
    });

    private static string RequestDigest(CircuitWeave.Frontend.HardwareSourceRequest request) =>
        CompilerStageGraph.Hash("semantic-request/v2", new
        {
            request.SourceInputsDigest, request.Toolchain,
            request.SourcePaths, request.OwnedBodyReferences, request.MetadataOnlyReferences,
            request.RootSelectors, request.RetainBehavioralBoundary
        });
}
