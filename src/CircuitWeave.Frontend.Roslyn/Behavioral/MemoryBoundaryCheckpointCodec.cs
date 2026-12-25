using System.Collections.Immutable;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Strict, versioned persistence format for the Roslyn-independent behavioral BIR boundary.</summary>
internal static class MemoryBoundaryCheckpointCodec
{
    private const int SchemaVersion = 1;
    private const int MaximumBytes = 16 * 1024 * 1024;
    private const int MaximumCollectionItems = 250_000;
    private static readonly JsonSerializerOptions JsonOptions = CreateOptions();

    internal static byte[] Encode(BehavioralFunctionBoundary boundary, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        token.ThrowIfCancellationRequested();
        BoundaryDto dto = ToDto(boundary, token);
        ValidateCounts(dto, token);
        return SerializeBounded(dto, token);
    }

    internal static BehavioralFunctionBoundary Decode(byte[] bytes, CancellationToken token = default,
        string? expectedSymbol = null, string? expectedSource = null, Action<BehavioralMemoryOrigin>? verifyMemoryOrigin = null,
        Action<BehavioralOrigin>? verifySourceOrigin = null)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        token.ThrowIfCancellationRequested();
        if (bytes.Length == 0 || bytes.Length > MaximumBytes)
            throw new InvalidDataException("Behavioral checkpoint has an invalid encoded size.");
        // The caller may retain a writable array. Parse and compare one owned image.
        bytes = bytes.ToArray();
        token.ThrowIfCancellationRequested();
        BoundaryDto dto;
        try
        {
            ValidateEncodedCounts(bytes, token);
            dto = JsonSerializer.Deserialize<BoundaryDto>(bytes, JsonOptions)
                ?? throw new InvalidDataException("Behavioral checkpoint is empty.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Behavioral checkpoint has an invalid or unsupported schema.", exception);
        }
        if ((expectedSymbol is not null && dto.ExactSymbol != expectedSymbol) ||
            (expectedSource is not null && dto.SemanticTextSha256 != expectedSource))
            throw new InvalidDataException("Memory checkpoint differs from the admitted source or symbol.");
        if (dto.SchemaVersion is not (SchemaVersion or 2 or 3))
            throw new InvalidDataException($"Unsupported behavioral checkpoint schema version {dto.SchemaVersion}.");
        try
        {
            ValidateCounts(dto, token);
            byte[] canonical = SerializeBounded(dto, token);
            token.ThrowIfCancellationRequested();
            if (!bytes.AsSpan().SequenceEqual(canonical))
                throw new InvalidDataException("Behavioral checkpoint is not in canonical form.");
            if (verifyMemoryOrigin is not null)
                foreach (var operation in dto.MemoryOperations)
                {
                    token.ThrowIfCancellationRequested();
                    if (operation.Origin is { } origin)
                        verifyMemoryOrigin(origin.ToModel());
                }
            // Scalar instructions and state reads also carry source locations.
            // Validate them against the pinned compilation before replay can
            // expose those locations as semantic evidence or materialize BIR.
            if (verifySourceOrigin is not null)
            {
                foreach (BodyBlockDto block in dto.Body.Blocks)
                foreach (InstructionDto instruction in block.Instructions)
                {
                    token.ThrowIfCancellationRequested();
                    verifySourceOrigin(instruction.Origin.ToModel());
                }
                foreach (StateEffectsDto commit in dto.StateCommits)
                foreach (ReadStateDto read in commit.Reads)
                {
                    token.ThrowIfCancellationRequested();
                    verifySourceOrigin(read.Origin.ToModel());
                }
            }
            BehavioralFunctionBoundary restored = FromDto(dto, token);
            token.ThrowIfCancellationRequested();
            if (!bytes.AsSpan().SequenceEqual(Encode(restored, token)))
                throw new InvalidDataException("Behavioral checkpoint does not reproduce its canonical typed BIR.");
            token.ThrowIfCancellationRequested();
            return restored;
        }
        catch (Exception exception) when (exception is NullReferenceException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException("Behavioral checkpoint contains an invalid typed field.", exception);
        }
    }

    private static byte[] SerializeBounded(BoundaryDto dto, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        using BoundedOutput output = new(token);
        JsonSerializer.Serialize(output, dto, JsonOptions);
        token.ThrowIfCancellationRequested();
        return output.ToArray();
    }

    // The limit covers encoded output buffering, not serializer working memory
    // or the already materialized typed boundary and DTO.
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
                throw new InvalidDataException("Behavioral checkpoint exceeds the maximum encoded size.");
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

    private static void ValidateEncodedCounts(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        Span<int> arrayCounts = stackalloc int[JsonOptions.MaxDepth + 1];
        arrayCounts.Fill(-1);
        var reader = new Utf8JsonReader(bytes, new JsonReaderOptions { MaxDepth = JsonOptions.MaxDepth });
        int tokens = 0;
        while (reader.Read())
        {
            if ((++tokens & 1023) == 0) token.ThrowIfCancellationRequested();
            int depth = reader.CurrentDepth;
            if (depth != 0 && reader.TokenType is not (JsonTokenType.PropertyName or JsonTokenType.EndArray or JsonTokenType.EndObject) &&
                arrayCounts[depth - 1] >= 0 && ++arrayCounts[depth - 1] > MaximumCollectionItems)
                throw new InvalidDataException("Behavioral checkpoint collection exceeds its bound.");

            if (reader.TokenType is JsonTokenType.StartArray or JsonTokenType.StartObject)
                arrayCounts[depth] = reader.TokenType == JsonTokenType.StartArray ? 0 : -1;
        }
        token.ThrowIfCancellationRequested();
    }

    private static JsonSerializerOptions CreateOptions()
    {
        JsonSerializerOptions options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            MaxDepth = 48,
            PropertyNameCaseInsensitive = false,
            WriteIndented = false
        };
        options.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
        return options;
    }

    private static void ValidateCounts(BoundaryDto dto, CancellationToken token = default)
    {
        static void Bound(int count)
        {
            if (count < 0 || count > MaximumCollectionItems)
                throw new InvalidDataException("Behavioral checkpoint collection exceeds its bound.");
        }
        Bound(dto.Parameters.Length); Bound(dto.Results.Length); Bound(dto.Selectors.Length);
        Bound(dto.Body.Blocks.Length); Bound(dto.Body.BlockArguments.Length); Bound(dto.StateCommits.Length);
        Bound(dto.StateTargets.Length); Bound(dto.MemoryTargets.Length); Bound(dto.MemoryAliasProofs.Length);
        Bound(dto.MemoryPhis.Length); Bound(dto.MemoryOperations.Length); Bound(dto.MemoryBlockVersions.Length);
        Bound(dto.MemoryVersionIdentities.Length);
        foreach (OperationDto operation in dto.MemoryOperations)
        {
            token.ThrowIfCancellationRequested();
            if (operation.Kind is not ("read" or "write"))
                throw new InvalidDataException("Behavioral checkpoint operation type is not whitelisted.");
            if (dto.SchemaVersion == 3 && operation.Origin is null ||
                dto.SchemaVersion != 3 && operation.Origin is not null)
                throw new InvalidDataException("Behavioral memory origin does not match the checkpoint version.");
            if (operation.Origin is { } origin && (string.IsNullOrWhiteSpace(origin.Path) ||
                origin.Start < 0 || origin.Length <= 0 || (long)origin.Start + origin.Length > int.MaxValue ||
                origin.SourceSha256 is not { Length: 64 } ||
                origin.SourceSha256.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))))
                throw new InvalidDataException("Behavioral memory origin is invalid.");
        }
        Defined(dto.Body.EffectStatus);
        foreach (BodyBlockDto block in dto.Body.Blocks)
        {
            token.ThrowIfCancellationRequested();
            Bound(block.Instructions.Length); Bound(block.ReturnValues.Length); Defined(block.TerminatorKind);
            foreach (InstructionDto instruction in block.Instructions)
            {
                token.ThrowIfCancellationRequested();
                Bound(instruction.Operands.Length); Bound(instruction.RomWords.Length);
                Defined(instruction.Opcode);
                if (instruction.ConversionKind.HasValue) Defined(instruction.ConversionKind.Value);
            }
        }
        foreach (MemoryTargetDto target in dto.MemoryTargets)
        {
            token.ThrowIfCancellationRequested();
            Bound(target.InitialElements.Length);
            Defined(target.ReadDuringWrite);
        }
        foreach (AliasProofDto proof in dto.MemoryAliasProofs)
        {
            token.ThrowIfCancellationRequested();
            Defined(proof.Disposition);
        }
        foreach (StateEffectsDto commit in dto.StateCommits)
        {
            token.ThrowIfCancellationRequested();
            Bound(commit.Reads.Length);
            Bound(commit.Write.Incoming.Length);
        }
        foreach (BlockArgumentDto arg in dto.Body.BlockArguments)
        {
            token.ThrowIfCancellationRequested();
            Bound(arg.IncomingByPredecessor.Length);
        }
        foreach (MemoryPhiDto phi in dto.MemoryPhis)
        {
            token.ThrowIfCancellationRequested();
            Bound(phi.IncomingByPredecessor.Length);
        }

        static void Defined<TEnum>(TEnum value) where TEnum : struct, Enum
        {
            if (!Enum.IsDefined(value))
                throw new InvalidDataException("Behavioral checkpoint contains an unsupported enum value.");
        }
    }

    private static BoundaryDto ToDto(BehavioralFunctionBoundary b, CancellationToken token) => new()
    {
        SchemaVersion = b.MemoryOperations.Any(op => op.Origin is not null) ? 3 :
            b.StateTargets.Any(t => t.InitialBits is not null) ? 2 : SchemaVersion,
        ExactSymbol = Required(b.ExactSymbol), SemanticTextSha256 = Required(b.SemanticTextSha256),
        Parameters = b.Parameters.Select(p => new ParameterDto(p.Ordinal, TypeDto.From(p.Type))).ToArray(),
        Results = b.Results.Select(r => new ResultDto(r.Ordinal, Required(r.Name), TypeDto.From(r.Type))).ToArray(),
        Selectors = b.Selectors.Select(SelectorDto.From).ToArray(),
        Body = new BodyDto(Required(b.Body.EntryBlock), b.Body.EffectStatus,
            b.Body.Blocks.Select(block => new BodyBlockDto(Required(block.Id), block.TerminatorKind,
                block.Condition, block.TrueTarget, block.FalseTarget, block.ReturnValues.Select(Required).ToArray(),
                block.Instructions.Select(InstructionDto.From).ToArray())).ToArray(),
            b.Body.BlockArguments.Select(a => new BlockArgumentDto(Required(a.Id), Required(a.BlockId),
                TypeDto.From(a.Type), a.IncomingByPredecessor.OrderBy(p => p.Key, StringComparer.Ordinal)
                    .Select(p => new MapEntryDto(Required(p.Key), Required(p.Value))).ToArray())).ToArray()),
        StateCommits = b.StateCommits.Select(s => new StateEffectsDto(
            s.Reads.Select(r => new ReadStateDto(Required(r.State), r.Version, Required(r.Value),
                TypeDto.From(r.Type), OriginDto.From(r.Origin), r.EffectOrder)).ToArray(),
            new WriteStateDto(Required(s.Write.State), s.Write.Version, TypeDto.From(s.Write.Type),
                s.Write.Incoming.Select(SelectorDto.From).ToArray()), s.Target is null ? null : StateTargetDto.From(s.Target))).ToArray(),
        StateTargets = b.StateTargets.Select(StateTargetDto.From).ToArray(),
        MemoryTargets = b.MemoryTargets.Select(t => new MemoryTargetDto(Required(t.Id), Required(t.BackingRegionId),
            TypeDto.From(t.ElementType), t.ElementCount, t.ElementOffset, t.CurrentVersion,
            FormatInitialElements(t.InitialElements, token),
            t.ReadDuringWrite)).ToArray(),
        MemoryAliasProofs = b.MemoryAliasProofs.Select(p => new AliasProofDto(Required(p.LeftTargetId),
            Required(p.RightTargetId), p.Disposition)).ToArray(),
        MemoryPhis = b.MemoryPhis.Select(p => new MemoryPhiDto(Required(p.BlockId), Required(p.TargetId),
            p.OutputVersion, p.IncomingByPredecessor.OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => new IntMapEntryDto(Required(x.Key), x.Value)).ToArray())).ToArray(),
        MemoryOperations = b.MemoryOperations.Select(OperationDto.From).ToArray(),
        MemoryBlockVersions = b.MemoryBlockVersions.Select(v => new BlockVersionDto(Required(v.BlockId),
            Required(v.TargetId), v.EntryVersion, v.ExitVersion)).ToArray(),
        MemoryVersionIdentities = b.MemoryVersionIdentities.Select(v => new VersionIdentityDto(
            Required(v.TargetId), v.Version, Required(v.SourceVersionId))).ToArray()
    };

    private static BehavioralFunctionBoundary FromDto(BoundaryDto d, CancellationToken token)
    {
        BehavioralFunctionBody body = new BehavioralFunctionBody(d.Body.EntryBlock,
            Array.AsReadOnly(d.Body.Blocks.Select(b => new BehavioralFunctionBodyBlock(b.Id,
                Array.AsReadOnly(b.Instructions.Select(InstructionDto.ToModel).ToArray()), b.TerminatorKind,
                b.Condition, b.TrueTarget, b.FalseTarget, Array.AsReadOnly(b.ReturnValues))).ToArray()),
            Array.AsReadOnly(d.Body.BlockArguments.Select(a => new BehavioralBlockArgument(a.Id, a.BlockId,
                a.Type.ToModel(), new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(
                    UniqueMap(a.IncomingByPredecessor.Select(x => KeyValuePair.Create(x.Key, x.Value)))))).ToArray()),
            d.Body.EffectStatus);
        BehavioralFunctionBoundary result = new BehavioralFunctionBoundary(d.ExactSymbol, d.SemanticTextSha256,
            Array.AsReadOnly(d.Parameters.Select(p => new BehavioralFunctionParameter(p.Ordinal, p.Type.ToModel())).ToArray()),
            Array.AsReadOnly(d.Results.Select(r => new BehavioralFunctionResult(r.Ordinal, r.Name, r.Type.ToModel())).ToArray()),
            Array.AsReadOnly(d.Selectors.Select(SelectorDto.ToModel).ToArray()), body)
        {
            StateCommits = Array.AsReadOnly(d.StateCommits.Select(s => new BehavioralStateEffects(
                Array.AsReadOnly(s.Reads.Select(r => new BehavioralReadState(r.State, r.Version, r.Value,
                    r.Type.ToModel(), r.Origin.ToModel()) { EffectOrder = r.EffectOrder }).ToArray()),
                new BehavioralWriteState(s.Write.State, s.Write.Version, s.Write.Type.ToModel(),
                    Array.AsReadOnly(s.Write.Incoming.Select(SelectorDto.ToModel).ToArray())))
                { Target = s.Target?.ToModel() }).ToArray()),
            StateTargets = Array.AsReadOnly(d.StateTargets.Select(x => x.ToModel()).ToArray()),
            MemoryTargets = Array.AsReadOnly(d.MemoryTargets.Select(t => new BehavioralMemoryRegionTarget(t.Id,
                t.BackingRegionId, t.ElementType.ToModel(), t.ElementCount, t.ElementOffset, t.CurrentVersion)
            {
                InitialElements = ParseInitialElements(t.InitialElements, token), ReadDuringWrite = t.ReadDuringWrite
            }).ToArray()),
            MemoryAliasProofs = Array.AsReadOnly(d.MemoryAliasProofs.Select(p => new BehavioralMemoryAliasProof(
                p.LeftTargetId, p.RightTargetId, p.Disposition)).ToArray()),
            MemoryPhis = Array.AsReadOnly(d.MemoryPhis.Select(p => new BehavioralMemoryPhi(p.BlockId, p.TargetId,
                p.OutputVersion, UniqueMap(p.IncomingByPredecessor.Select(x =>
                    new KeyValuePair<string, int>(x.Key, x.Value)).ToArray()).ToImmutableDictionary(StringComparer.Ordinal))).ToArray()),
            MemoryOperations = Array.AsReadOnly(d.MemoryOperations.Select(OperationDto.ToModel).ToArray()),
            MemoryBlockVersions = Array.AsReadOnly(d.MemoryBlockVersions.Select(v => new BehavioralMemoryBlockVersion(
                v.BlockId, v.TargetId, v.EntryVersion, v.ExitVersion)).ToArray()),
            MemoryVersionIdentities = Array.AsReadOnly(d.MemoryVersionIdentities.Select(v => new BehavioralMemoryVersionIdentity(
                v.TargetId, v.Version, v.SourceVersionId)).ToArray())
        };
        return result;
    }

    private static Dictionary<string, TValue> UniqueMap<TValue>(IEnumerable<KeyValuePair<string, TValue>> items)
    {
        Dictionary<string, TValue> result = new Dictionary<string, TValue>(StringComparer.Ordinal);
        foreach (KeyValuePair<string, TValue> item in items)
            if (string.IsNullOrEmpty(item.Key) || !result.TryAdd(item.Key, item.Value))
                throw new InvalidDataException("Behavioral checkpoint contains an invalid or duplicate map key.");
        return result;
    }

    private static string Required(string? value) => value ?? throw new InvalidDataException("Behavioral checkpoint contains a null required string.");
    private static string[] FormatInitialElements(ImmutableArray<ulong> words, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (words.Length > MaximumCollectionItems)
            throw new InvalidDataException("Behavioral checkpoint collection exceeds its bound.");

        string[] encoded = new string[words.Length];
        for (int i = 0; i < words.Length; i++)
        {
            if ((i & 511) == 0) token.ThrowIfCancellationRequested();
            encoded[i] = words[i].ToString("x16", System.Globalization.CultureInfo.InvariantCulture);
        }
        token.ThrowIfCancellationRequested();
        return encoded;
    }

    private static ImmutableArray<ulong> ParseInitialElements(string[] words, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var result = ImmutableArray.CreateBuilder<ulong>(words.Length);
        for (int i = 0; i < words.Length; i++)
        {
            if ((i & 511) == 0) token.ThrowIfCancellationRequested();
            result.Add(ParseUlong(words[i]));
        }
        token.ThrowIfCancellationRequested();
        return result.MoveToImmutable();
    }

    private static ulong ParseUlong(string value) => value.Length == 16 && ulong.TryParse(value,
        System.Globalization.NumberStyles.AllowHexSpecifier, System.Globalization.CultureInfo.InvariantCulture, out ulong parsed)
        ? parsed : throw new InvalidDataException("Behavioral checkpoint contains an invalid 64-bit memory word.");

    private sealed class BoundaryDto
    {
        public int SchemaVersion { get; set; }
        public required string ExactSymbol { get; set; }
        public required string SemanticTextSha256 { get; set; }
        public required ParameterDto[] Parameters { get; set; }
        public required ResultDto[] Results { get; set; }
        public required SelectorDto[] Selectors { get; set; }
        public required BodyDto Body { get; set; }
        public StateEffectsDto[] StateCommits { get; set; } = [];
        public StateTargetDto[] StateTargets { get; set; } = [];
        public MemoryTargetDto[] MemoryTargets { get; set; } = [];
        public AliasProofDto[] MemoryAliasProofs { get; set; } = [];
        public MemoryPhiDto[] MemoryPhis { get; set; } = [];
        public OperationDto[] MemoryOperations { get; set; } = [];
        public BlockVersionDto[] MemoryBlockVersions { get; set; } = [];
        public VersionIdentityDto[] MemoryVersionIdentities { get; set; } = [];
    }

    private sealed record ParameterDto(int Ordinal, TypeDto Type);
    private sealed record ResultDto(int Ordinal, string Name, TypeDto Type);
    private sealed record SelectorDto(int ResultOrdinal, string? BlockId, string Value, int? EffectOrder)
    {
        public static SelectorDto From(BehavioralFunctionResultSelector x) => new(x.ResultOrdinal, x.BlockId, Required(x.Value), x.EffectOrder);
        public static BehavioralFunctionResultSelector ToModel(SelectorDto x) => new(x.ResultOrdinal, x.BlockId, x.Value) { EffectOrder = x.EffectOrder };
    }
    private sealed record TypeDto(string ClrType, int Width, bool IsSigned, bool IsBoolean)
    {
        public static TypeDto From(BehavioralScalarType x) => new(Required(x.ClrType), x.Width, x.IsSigned, x.IsBoolean);
        public BehavioralScalarType ToModel()
        {
            BehavioralScalarType type = new(ClrType, Width, IsSigned, IsBoolean);
            if (!BehavioralScalarTypeRules.IsCanonical(type))
                throw new InvalidDataException("Behavioral checkpoint contains an invalid scalar type shape.");
            return type;
        }
    }
    private sealed record OriginDto(string Path, int Start, int Length)
    {
        public static OriginDto From(BehavioralOrigin x) => new(Required(x.Path), x.Start, x.Length);
        public BehavioralOrigin ToModel() => new(Path, Start, Length);
    }
    private sealed record InstructionDto(string Result, BehavioralOpcode Opcode, string[] Operands, TypeDto Type,
        string? ConstantBits, OriginDto Origin, int? ArgumentOrdinal, BehavioralConversionKind? ConversionKind,
        string[] RomWords, int? EffectOrder)
    {
        public static InstructionDto From(BehavioralInstruction x) => new(Required(x.Result), x.Opcode,
            x.Operands.Select(Required).ToArray(), TypeDto.From(x.Type), x.ConstantBits?.ToString(System.Globalization.CultureInfo.InvariantCulture),
            OriginDto.From(x.Origin), x.ArgumentOrdinal, x.ConversionKind,
            (x.RomWords.IsDefault ? ImmutableArray<BigInteger>.Empty : x.RomWords)
                .Select(v => v.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray(), x.EffectOrder);
        public static BehavioralInstruction ToModel(InstructionDto x) => new(x.Result, x.Opcode, Array.AsReadOnly(x.Operands),
            x.Type.ToModel(), x.ConstantBits is null ? null : ParseBigInteger(x.ConstantBits), x.Origin.ToModel(),
            x.ArgumentOrdinal, x.ConversionKind)
        { RomWords = x.RomWords.Select(ParseBigInteger).ToImmutableArray(), EffectOrder = x.EffectOrder };
    }
    private sealed record BodyDto(string EntryBlock, BehavioralFunctionEffectStatus EffectStatus, BodyBlockDto[] Blocks, BlockArgumentDto[] BlockArguments);
    private sealed record BodyBlockDto(string Id, BehavioralTerminatorKind TerminatorKind, string? Condition,
        string? TrueTarget, string? FalseTarget, string[] ReturnValues, InstructionDto[] Instructions);
    private sealed record BlockArgumentDto(string Id, string BlockId, TypeDto Type, MapEntryDto[] IncomingByPredecessor);
    private sealed record MapEntryDto(string Key, string Value);
    private sealed record IntMapEntryDto(string Key, int Value);
    private sealed record StateTargetDto(string Id, TypeDto Type, int CurrentVersion)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public ulong? InitialBits { get; init; }
        public static StateTargetDto From(BehavioralStateTarget x) =>
            new(Required(x.Id), TypeDto.From(x.Type), x.CurrentVersion) { InitialBits = x.InitialBits };
        public BehavioralStateTarget ToModel() => new(Id, Type.ToModel(), CurrentVersion) { InitialBits = InitialBits };
    }
    private sealed record ReadStateDto(string State, int Version, string Value, TypeDto Type, OriginDto Origin, int? EffectOrder);
    private sealed record WriteStateDto(string State, int Version, TypeDto Type, SelectorDto[] Incoming);
    private sealed record StateEffectsDto(ReadStateDto[] Reads, WriteStateDto Write, StateTargetDto? Target);
    private sealed record MemoryTargetDto(string Id, string BackingRegionId, TypeDto ElementType, int ElementCount,
        int ElementOffset, int CurrentVersion, string[] InitialElements, CircuitWeave.Contracts.HwReadDuringWrite ReadDuringWrite);
    private sealed record AliasProofDto(string LeftTargetId, string RightTargetId, BehavioralMemoryAliasDisposition Disposition);
    private sealed record MemoryPhiDto(string BlockId, string TargetId, int OutputVersion, IntMapEntryDto[] IncomingByPredecessor);
    private sealed record BlockVersionDto(string BlockId, string TargetId, int EntryVersion, int ExitVersion);
    private sealed record VersionIdentityDto(string TargetId, int Version, string SourceVersionId);

    private sealed record OperationDto(string Kind, int Order, string BlockId, string TargetId, string IndexValueId,
        int InputVersion, string? ResultValueId, int? OutputVersion, string? ValueId, string? GuardValueId, string? HoldValueId)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public MemoryOriginDto? Origin { get; init; }
        public static OperationDto From(BehavioralMemoryOperation x)
        {
            OperationDto dto = x switch
            {
                BehavioralMemoryReadOperation r => new("read", r.Order, Required(r.BlockId), Required(r.TargetId), Required(r.IndexValueId),
                    r.InputVersion, Required(r.ResultValueId), null, null, r.GuardValueId, r.HoldValueId),
                BehavioralMemoryWriteOperation w => new("write", w.Order, Required(w.BlockId), Required(w.TargetId), Required(w.IndexValueId),
                    w.InputVersion, null, w.OutputVersion, Required(w.ValueId), w.GuardValueId, null),
                _ => throw new InvalidDataException("Behavioral checkpoint operation type is not whitelisted.")
            };
            return dto with { Origin = x.Origin is null ? null : new(x.Origin.Path, x.Origin.Start, x.Origin.Length, x.Origin.SourceSha256) };
        }
        public static BehavioralMemoryOperation ToModel(OperationDto x) => x.Kind switch
        {
            "read" when x.ResultValueId is not null && x.OutputVersion is null && x.ValueId is null =>
                new BehavioralMemoryReadOperation(x.Order, x.BlockId, x.TargetId, x.IndexValueId, x.InputVersion, x.ResultValueId)
                { GuardValueId = x.GuardValueId, HoldValueId = x.HoldValueId, Origin = x.Origin?.ToModel() },
            "write" when x.ResultValueId is null && x.OutputVersion.HasValue && x.ValueId is not null && x.HoldValueId is null =>
                new BehavioralMemoryWriteOperation(x.Order, x.BlockId, x.TargetId, x.IndexValueId, x.InputVersion,
                    x.OutputVersion.Value, x.ValueId) { GuardValueId = x.GuardValueId, Origin = x.Origin?.ToModel() },
            _ => throw new InvalidDataException("Behavioral checkpoint operation discriminator or fields are invalid.")
        };
    }

    private sealed record MemoryOriginDto(string Path, int Start, int Length, string SourceSha256)
    {
        public BehavioralMemoryOrigin ToModel() => new(Path, Start, Length, SourceSha256);
    }

    private static BigInteger ParseBigInteger(string value)
    {
        if (value.Length == 0 || value.Length > 8192 || !BigInteger.TryParse(value,
                System.Globalization.NumberStyles.AllowLeadingSign, System.Globalization.CultureInfo.InvariantCulture, out BigInteger parsed) ||
            parsed.ToString(System.Globalization.CultureInfo.InvariantCulture) != value)
            throw new InvalidDataException("Behavioral checkpoint contains an invalid integer encoding.");
        return parsed;
    }
}
