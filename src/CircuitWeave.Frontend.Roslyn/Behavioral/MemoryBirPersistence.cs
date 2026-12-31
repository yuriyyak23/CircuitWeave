using System.Text.Json;
using System.Text.Json.Serialization;
using System.Security.Cryptography;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend : IPersistentHardwareMemoryFrontend
{
    private const string MemoryBirSchema = "circuitweave.memory-materialization-input/v1";
    private const string SemanticMemoryBirSchema = "circuitweave.memory-semantic-input/v1";
    private const string MemoryBirSchemaV2 = "circuitweave.memory-materialization-input/v2";
    private const string SharedMemoryBirSchema = "circuitweave.memory-materialization-input/shared-root/v1";
    private const string GroupSchema = "circuitweave.memory-materialization-input/grouped-roots/v1";
    private const string SnapshotSchema = "circuitweave.memory-bir-snapshot/v1";
    private const string SnapshotSchemaV2 = "circuitweave.memory-bir-snapshot/v2";
    private sealed record GroupedEnvelope(string Schema, KeyValuePair<int, int>[] Backings, MemoryBirEnvelope Input);
    private sealed record SnapshotEnvelope(string Schema, string SemanticSnapshotSha256, JsonElement Input,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FrontendInputsSha256 = null);
    private sealed record SnapshotWriteEnvelope(string Schema, string SemanticSnapshotSha256, object Input,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? FrontendInputsSha256);
    private const int MemoryBirMaximumBytes = 8 * 1024 * 1024;
    private sealed record MemoryBirEnvelope(string Schema, byte[] Boundary, HwSourceOrigin Origin,
        string[] OrderedInputPorts, int? MaximumEnabledEdges, string? CanonicalHwirDigest);

    private static readonly JsonSerializerOptions MemoryBirWire = new()
    {
        MaxDepth = 16,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        RespectNullableAnnotations = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    HardwareMemoryBirResult IPersistentHardwareMemoryFrontend.ExtractMemoryBir(HardwareMemoryBirRequest request,
        CancellationToken token)
    {
        request = SnapshotMemoryRequest(request, token);
        if (!request.HasValidMemoryBackings() || request.RequireFrontendInputPin && request.SemanticSnapshotSha256 is null)
            throw new InvalidDataException("Mixed alias groups require a canonical backing and one image per group.");
        if (request.SemanticSnapshotSha256 is { } snapshot && !IsSnapshotPin(snapshot))
            throw new InvalidDataException("A bound memory BIR requires a canonical semantic snapshot digest.");
        HwValidationResult validation = ExtractBoundedRamCore(request.Source, request.ModuleName, request.SemanticId,
            request.ClockPort, request.ReadDataPort, request.InitialBytes, request.AdditionalImages,
            request.MemoryAliasing, request.Toolchain, out BehavioralFunctionBoundary? boundary, out _, out CyclicRamBirCapture? cyclicCapture,
            deferFsm: false, deferMaterialization: true, cancellationToken: token, receiverImages: request.Receivers,
            memoryBackings: request.MemoryBackings, bindFrontendInputs: request.RequireFrontendInputPin);
        if (!validation.Accepted || cyclicCapture is not { } captured)
            return new(validation, null);
        if (boundary is null || !ReferenceEquals(boundary, captured.Boundary) ||
            captured.OrderedInputPorts.Length != boundary.Parameters.Count)
            throw new InvalidDataException("Admitted RAM omitted its typed boundary or interface.");
        byte[] encodedBoundary = MemoryBoundaryCheckpointCodec.Encode(captured.Boundary, token);
        token.ThrowIfCancellationRequested();
        byte[] bytes = EncodeMemoryBir(new MemoryBirEnvelope(
            request.MemoryAliasing == HardwareMemoryAliasing.AllSameStorage ? SharedMemoryBirSchema : MemoryBirSchemaV2,
            encodedBoundary, captured.Origin,
            captured.OrderedInputPorts, captured.MaximumEnabledEdges, null), request, token);
        return new(new(true, null, validation.Diagnostics), bytes)
            { BirSha256 = HashBoundary(encodedBoundary, token) };
    }

    private static HardwareMemoryBirRequest SnapshotMemoryRequest(HardwareMemoryBirRequest request, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(request);
        token.ThrowIfCancellationRequested();
        if (request.Source?.ParameterTypes is null || request.AdditionalImages is null ||
            request.InitialBytes.Length > 4096 ||
            request.AdditionalImages.Count > 3)
            throw new InvalidDataException("RAM input images exceed their existing bounds.");

        byte[] initial = request.InitialBytes.ToArray();
        token.ThrowIfCancellationRequested();

        Dictionary<int, ReadOnlyMemory<byte>> additional = new(3);
        try
        {
            foreach (KeyValuePair<int, ReadOnlyMemory<byte>> entry in request.AdditionalImages)
            {
                token.ThrowIfCancellationRequested();
                if (additional.Count >= 3 || entry.Value.Length > RamAllocationPlan.MaximumBankElements ||
                    !additional.TryAdd(entry.Key, entry.Value.ToArray()))
                    throw new InvalidDataException("RAM input images exceed their existing bounds.");
            }
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidDataException("RAM input image dictionary changed during snapshot.", exception);
        }

        string[] parameterTypes;
        try
        {
            parameterTypes = request.Source.ParameterTypes.ToArray();
        }
        catch (InvalidOperationException exception)
        {
            throw new InvalidDataException("RAM source parameter list changed during snapshot.", exception);
        }
        token.ThrowIfCancellationRequested();
        var source = request.Source with
        {
            ParameterTypes = Array.AsReadOnly(parameterTypes)
        };
        return request with
        {
            Source = source,
            InitialBytes = initial,
            AdditionalImages = additional
        };
    }

    string IPersistentHardwareMemoryFrontend.SelectMemoryArchitecture(HardwareMemoryBirRequest request,
        ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        MemoryBirEnvelope entry = ReadMemoryBirEnvelope(request, payload, token, out _);
        return entry.MaximumEnabledEdges is null ? "bounded-ram-1r1w/v1" : "transaction-fsm/v1";
    }

    string? IPersistentHardwareMemoryFrontend.GetMemoryBirSha256(HardwareMemoryBirRequest request,
        ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        MemoryBirEnvelope entry = ReadMemoryBirEnvelope(request, payload, token, out _);
        return HashBoundary(entry.Boundary, token);
    }

    HardwareRamFsmPlan? IPersistentHardwareMemoryFrontend.OpenTransactionPlan(HardwareMemoryBirRequest request,
        ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        MemoryBirEnvelope entry = ReadMemoryBirEnvelope(request, payload, token, out BehavioralFunctionBoundary? boundary);
        if (entry.Schema is not (MemoryBirSchemaV2 or SharedMemoryBirSchema) || entry.MaximumEnabledEdges is not int maximum) return null;
        return BindTransaction(boundary, HashBoundary(entry.Boundary, token),
            entry.OrderedInputPorts, maximum, request.ModuleName, request.SemanticId, request.ClockPort,
            request.ReadDataPort, request.Toolchain, entry.Origin, token);
    }

    private static HardwareRamFsmPlan BindTransaction(BehavioralFunctionBoundary boundary, string pin,
        string[] ports, int maximum, string module, string semantic, string clock, string output,
        HwToolchainIdentity toolchain, HwSourceOrigin origin, CancellationToken token)
    {
        BehavioralStateSnapshotTransitionInterpreter.TransactionProgram program = BehavioralStateSnapshotTransitionInterpreter.PrepareTransaction(boundary, pin, maximum, token);
        IRamTransactionState reference = program.Reset();
        return new HardwareRamFsmPlan(pin, reference,
            (opcode, retained, exploring, ct) => RamAllocationPlanner.Prepare(boundary, pin, opcode, retained, ct, exploring, program),
            (plan, ct) =>
            {
                HwDesign design = TransactionFsmMaterializer.Build(boundary, ports, maximum, module, semantic,
                    clock, output, toolchain, origin, ct, plan, program);
                return new FailClosedHardwareIrValidator().Validate(design, ct);
            });
    }

    IRamTransactionState? IPersistentHardwareMemoryFrontend.OpenTransaction(HardwareMemoryBirRequest request,
        ReadOnlyMemory<byte> payload, string expectedBirSha256, CancellationToken token)
    {
        if (!IsSnapshotPin(expectedBirSha256)) throw new InvalidDataException("A canonical BIR pin is required.");
        MemoryBirEnvelope entry = ReadMemoryBirEnvelope(request, payload, token, out BehavioralFunctionBoundary? boundary, expectedBirSha256);
        if (entry.Schema is not (MemoryBirSchemaV2 or SharedMemoryBirSchema) || entry.MaximumEnabledEdges is not int maximum) return null;
        string pin = HashBoundary(entry.Boundary, token);
        if (maximum < 2 || pin != expectedBirSha256)
            throw new InvalidDataException("Replay requires the pinned semantic BIR.");
        return BehavioralStateSnapshotTransitionInterpreter.StartTransaction(boundary, pin,
            maximum, token);
    }

    private byte[] EncodeMemoryBir(MemoryBirEnvelope envelope, HardwareMemoryBirRequest request, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        object input = request.MemoryBackings is { } groups
            ? new GroupedEnvelope(GroupSchema, [.. groups], envelope) : envelope;
        object payload = request.SemanticSnapshotSha256 is { } snapshot
            ? new SnapshotWriteEnvelope(request.RequireFrontendInputPin ? SnapshotSchemaV2 : SnapshotSchema,
                snapshot, input, request.RequireFrontendInputPin ? inputs.ComputeInputsDigest(request.Toolchain) : null)
            : input;
        token.ThrowIfCancellationRequested();
        using MemoryBirOutput output = new(token);
        JsonSerializer.Serialize(output, payload, MemoryBirWire);
        token.ThrowIfCancellationRequested();
        return output.ToArray();
    }

    // Bound the encoded envelope before growing its output buffer. Serializer
    // working memory and the existing typed boundary are outside this bound.
    private sealed class MemoryBirOutput(CancellationToken token) : Stream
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
            if (required > MemoryBirMaximumBytes)
                throw new InvalidDataException("Memory materialization checkpoint exceeds its byte budget.");
            if (required > buffer.Capacity)
                buffer.Capacity = (int)Math.Min(MemoryBirMaximumBytes,
                    Math.Max(required, Math.Max(256L, 2L * buffer.Capacity)));
            buffer.Write(data);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) buffer.Dispose();
            base.Dispose(disposing);
        }
    }

    private static bool IsSnapshotPin(string? digest) =>
        digest is { Length: 64 } && digest.All(char.IsAsciiHexDigitLower);

    HwValidationResult IPersistentHardwareMemoryFrontend.MaterializeMemoryBir(HardwareMemoryBirRequest request,
        ReadOnlyMemory<byte> payload, CancellationToken token)
        => ((IPersistentHardwareMemoryFrontend)this).MaterializeMemoryBir(request, payload, token, null);

    HwValidationResult IPersistentHardwareMemoryFrontend.MaterializeMemoryBir(HardwareMemoryBirRequest request,
        ReadOnlyMemory<byte> payload, CancellationToken token, string? temporalUnit) =>
        LowerMemory(request, payload, token, temporalUnit, null);

    RamAllocationPlan IPersistentHardwareMemoryFrontend.PlanTransaction(HardwareMemoryBirRequest request,
        ReadOnlyMemory<byte> payload, string? opcode, RamAllocationPlan? retained, CancellationToken token) =>
        PlanMemoryVariant(request, payload, opcode, retained, token, exploring: false);

    RamAllocationPlan IPersistentHardwareMemoryFrontend.PlanExploration(HardwareMemoryBirRequest request,
        ReadOnlyMemory<byte> payload, string? opcode, CancellationToken token) =>
        PlanMemoryVariant(request, payload, opcode, null, token, exploring: true);

    private RamAllocationPlan PlanMemoryVariant(HardwareMemoryBirRequest request,
        ReadOnlyMemory<byte> payload, string? opcode, RamAllocationPlan? retained, CancellationToken token, bool exploring)
    {
        if (retained is not null && !IsSnapshotPin(retained.BirSha256))
            throw new InvalidDataException("A retained allocation requires a canonical BIR pin.");
        MemoryBirEnvelope entry = ReadMemoryBirEnvelope(request, payload, token,
            out BehavioralFunctionBoundary? boundary, retained?.BirSha256);
        if (entry.MaximumEnabledEdges is null || entry.Schema is not (MemoryBirSchemaV2 or SharedMemoryBirSchema))
            throw new InvalidDataException("Cyclic architecture planning requires a semantic v2 BIR.");
        return RamAllocationPlanner.Prepare(boundary, HashBoundary(entry.Boundary, token),
            opcode, retained, token, exploring);
    }

    HwValidationResult IPersistentHardwareMemoryFrontend.MaterializeTransaction(HardwareMemoryBirRequest request,
        ReadOnlyMemory<byte> payload, RamAllocationPlan plan, CancellationToken token) =>
        LowerMemory(request, payload, token, plan.Opcode, plan);

    private HwValidationResult LowerMemory(HardwareMemoryBirRequest request, ReadOnlyMemory<byte> payload,
        CancellationToken token, string? temporalUnit, RamAllocationPlan? retained)
    {
        if (retained is not null && !IsSnapshotPin(retained.BirSha256))
            throw new InvalidDataException("A retained allocation requires a canonical BIR pin.");
        MemoryBirEnvelope entry = ReadMemoryBirEnvelope(request, payload, token,
            out BehavioralFunctionBoundary boundary, retained?.BirSha256);
        bool legacyV1 = entry.Schema == MemoryBirSchema;
        if ((temporalUnit is not null || retained is not null) && (legacyV1 || entry.MaximumEnabledEdges is null))
            throw new InvalidDataException("Temporal sharing requires a semantic transaction FSM checkpoint.");
        HwSourceOrigin origin = entry.Origin;

        HwValidationResult result;
        if (entry.MaximumEnabledEdges is not { } maximum)
            result = PersistentStraightRamMaterializer.Materialize(boundary, entry.OrderedInputPorts,
                request.ModuleName, request.SemanticId, request.ClockPort, request.ReadDataPort,
                request.Toolchain, origin, token);
        else
        {
            if (temporalUnit is not null && !IsSupportedTemporalUnit(temporalUnit))
                throw new InvalidDataException("Unsupported temporal RAM unit opcode.");
            RamAllocationPlan? plan = legacyV1 ? null : RamAllocationPlanner.Prepare(boundary, HashBoundary(entry.Boundary, token),
                temporalUnit, retained, token);
            HwDesign design = TransactionFsmMaterializer.Build(boundary, entry.OrderedInputPorts, maximum,
                request.ModuleName, request.SemanticId, request.ClockPort, request.ReadDataPort,
                request.Toolchain, origin, token, plan);
            result = new FailClosedHardwareIrValidator().Validate(design, token);
        }
        if (legacyV1 && result.Accepted && result.Validated?.CanonicalDigest != entry.CanonicalHwirDigest)
            throw new InvalidDataException("Reopened memory BIR produced a different canonical HWIR.");
        return result;
    }

    private static bool IsSupportedTemporalUnit(string opcode) => RamAllocationPlan.SupportsTemporalUnit(opcode);

    private static T? ReadCheckpointJson<T>(ReadOnlyMemory<byte> payload, JsonElement? nested, CancellationToken token)
        where T : class
    {
        token.ThrowIfCancellationRequested();
        try
        {
            T? result = nested is { } input ? input.Deserialize<T>(MemoryBirWire) :
                JsonSerializer.Deserialize<T>(payload.Span, MemoryBirWire);
            token.ThrowIfCancellationRequested();
            return result;
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("Invalid memory checkpoint envelope or fields.", error);
        }
    }

    private MemoryBirEnvelope ReadMemoryBirEnvelope(HardwareMemoryBirRequest request,
        ReadOnlyMemory<byte> payload, CancellationToken token, out BehavioralFunctionBoundary boundary, string? expectedBirSha256 = null)
    {
        token.ThrowIfCancellationRequested();
        if (payload.Length is < 1 or > MemoryBirMaximumBytes)
            throw new InvalidDataException("Memory materialization checkpoint exceeds its byte budget.");
        // Reject an invalid alias contract before allocating copies of the
        // checkpoint and its banks. Check it again against the owned images.
        if (request is null || !request.HasValidMemoryBackings() ||
            request.RequireFrontendInputPin && request.SemanticSnapshotSha256 is null)
            throw new InvalidDataException("Invalid memory alias contract.");
        // The caller can supply memory backed by a writable array. Snapshot it
        // once before reading the outer lineage and nested typed BIR so both
        // validations and materialization operate on the same bytes.
        payload = CopyPayload(payload, token);
        // Replay uses the same owned RAM and source identity inputs as fresh extraction.
        // This is a bounded copy, not an atomic snapshot against concurrent writers.
        request = SnapshotMemoryRequest(request, token);
        if (!request.HasValidMemoryBackings() || request.RequireFrontendInputPin && request.SemanticSnapshotSha256 is null)
            throw new InvalidDataException("Invalid memory alias contract.");
        JsonElement? boundInput = null;
        if (request.SemanticSnapshotSha256 is { } expectedSnapshot)
        {
            if (!IsSnapshotPin(expectedSnapshot))
                throw new InvalidDataException("A bound replay requires a canonical semantic snapshot digest.");
            SnapshotEnvelope? snapshot = ReadCheckpointJson<SnapshotEnvelope>(payload, null, token);
            if (snapshot is not { Schema: SnapshotSchema or SnapshotSchemaV2, Input.ValueKind: JsonValueKind.Object } ||
                snapshot.SemanticSnapshotSha256 != expectedSnapshot ||
                (snapshot.Schema == SnapshotSchemaV2) != request.RequireFrontendInputPin)
                throw new InvalidDataException("Memory checkpoint belongs to a different semantic snapshot.");
            if (snapshot.Schema == SnapshotSchemaV2
                ? !IsSnapshotPin(snapshot.FrontendInputsSha256) ||
                  snapshot.FrontendInputsSha256 != inputs.ComputeInputsDigest(request.Toolchain)
                : snapshot.FrontendInputsSha256 is not null)
                throw new InvalidDataException("Memory checkpoint belongs to different ordered frontend inputs.");
            boundInput = snapshot.Input;
        }
        MemoryBirEnvelope entry;
        if (request.MemoryBackings is { } groups)
        {
            GroupedEnvelope? grouped = ReadCheckpointJson<GroupedEnvelope>(payload, boundInput, token);
            if (grouped is not { Schema: GroupSchema, Backings.Length: >= 3 and <= 4,
                    Input: { Schema: MemoryBirSchemaV2, MaximumEnabledEdges: not null } } ||
                !grouped.Backings.SequenceEqual(groups))
                throw new InvalidDataException("RAM backing identities differ from the admitted alias groups.");
            entry = grouped.Input;
        }
        else
            entry = ReadCheckpointJson<MemoryBirEnvelope>(payload, boundInput, token)
                ?? throw new InvalidDataException("Missing memory checkpoint envelope.");
        bool legacyV1 = entry.Schema == MemoryBirSchema;
        bool legacySemantic = entry.Schema == SemanticMemoryBirSchema;
        bool shared = entry.Schema == SharedMemoryBirSchema;
        if (shared != (request.MemoryAliasing == HardwareMemoryAliasing.AllSameStorage) ||
            shared && (entry.MaximumEnabledEdges is null || request.AdditionalImages.Count != 0) ||
            entry.Schema is not (MemoryBirSchema or SemanticMemoryBirSchema or MemoryBirSchemaV2 or SharedMemoryBirSchema) ||
            boundInput is not null && entry.Schema is not (MemoryBirSchemaV2 or SharedMemoryBirSchema) ||
            legacySemantic && (entry.MaximumEnabledEdges is null || entry.CanonicalHwirDigest is not null) ||
            entry.Boundary is not { Length: > 0 } ||
            entry.Origin is not { Role: HwSourceRole.Primary } origin ||
            origin.Repository != request.Source.Repository || origin.Commit != request.Source.Commit ||
            origin.Path != request.Source.Path.Replace('\\', '/') || origin.IdentityDigest != request.Source.SymbolDigest ||
            origin.Assembly != (request.Source.Assembly ?? inputs.AssemblyName) ||
            legacyV1 && (entry.CanonicalHwirDigest is not { Length: 64 } || !entry.CanonicalHwirDigest.All(char.IsAsciiHexDigitLower)) ||
            !legacyV1 && entry.CanonicalHwirDigest is not null ||
            entry.MaximumEnabledEdges is < 1 or > RamLoopBound.LogicalEdgeLimit ||
            entry.OrderedInputPorts is not { Length: <= 128 } ||
            entry.OrderedInputPorts.Distinct(StringComparer.Ordinal).Count() != entry.OrderedInputPorts.Length)
            throw new InvalidDataException("Memory materialization checkpoint differs from the pinned source.");
        if (expectedBirSha256 is not null &&
            (!IsSnapshotPin(expectedBirSha256) || HashBoundary(entry.Boundary, token) != expectedBirSha256))
            throw new InvalidDataException("Replay requires the pinned semantic BIR.");
        // Snapshot v2 binds the frontend inputs. Re-project the admitted source
        // closure independently of the checkpoint, then compare the complete
        // canonical boundary and interface before interpreting checkpoint IR.
        // ExtractBoundedRamCore with deferMaterialization captures directly
        // from Roslyn and never opens a persisted checkpoint.
        if (request.RequireFrontendInputPin)
        {
            HwValidationResult reprojection = ExtractBoundedRamCore(request.Source, request.ModuleName,
                request.SemanticId, request.ClockPort, request.ReadDataPort, request.InitialBytes,
                request.AdditionalImages, request.MemoryAliasing, request.Toolchain,
                out _, out _, out CyclicRamBirCapture? expected, deferFsm: false,
                deferMaterialization: true, cancellationToken: token, receiverImages: request.Receivers,
                memoryBackings: request.MemoryBackings, bindFrontendInputs: true);
            if (!reprojection.Accepted || expected is null ||
                expected.MaximumEnabledEdges != entry.MaximumEnabledEdges || expected.Origin != entry.Origin ||
                !expected.OrderedInputPorts.SequenceEqual(entry.OrderedInputPorts, StringComparer.Ordinal))
                throw new InvalidDataException("Memory checkpoint interface differs from its pinned source projection.");
            byte[] canonicalBoundary = MemoryBoundaryCheckpointCodec.Encode(expected.Boundary, token);
            token.ThrowIfCancellationRequested();
            if (!canonicalBoundary.AsSpan().SequenceEqual(entry.Boundary))
                throw new InvalidDataException("Memory checkpoint differs from its pinned source projection.");
        }
        bool boundCyclic = boundInput is not null && entry.MaximumEnabledEdges is not null;
        bool boundStraightLine = boundInput is not null && !boundCyclic;
        string? expectedSymbol = boundStraightLine ? request.Source.SymbolDigest : null;
        RoslynProjectCompilationNode ResolveOwner()
        {
            RoslynProjectCompilationNode[] owners = inputs.CompileSourceNodes(token).Where(node =>
                node.Compilation.AssemblyName == origin.Assembly && node.PinnedTrees.ContainsKey(origin.Path)).Take(2).ToArray();
            if (owners is not [var owner])
                throw new InvalidDataException("Memory checkpoint source requires exactly one pinned Roslyn owner.");
            return owner;
        }
        RoslynProjectCompilationNode? sourceOwner = boundInput is not null ? ResolveOwner() : null;
        if (boundCyclic)
        {
            ExactRoslynMethodResolution resolved;
            try
            {
                resolved = new RoslynHardwareSymbolResolver().ResolveWithEvidence(sourceOwner!.Compilation, request.Source);
            }
            catch (RoslynHardwareResolutionException exception)
            {
                throw new InvalidDataException("Snapshot-bound cyclic BIR source or symbol pins do not resolve.", exception);
            }
            expectedSymbol = resolved.Method.ToDisplayString(Microsoft.CodeAnalysis.SymbolDisplayFormat.FullyQualifiedFormat);
        }
        (string Sha256, int Length) ReadPinnedSource(string path)
        {
            RoslynProjectCompilationNode owner = sourceOwner ??= ResolveOwner();
            token.ThrowIfCancellationRequested();
            Microsoft.CodeAnalysis.SyntaxTree[] trees = owner.Compilation.SyntaxTrees.Where(candidate =>
                candidate.FilePath.Replace('\\', '/') == path).Take(2).ToArray();
            if (trees is not [var tree] || !owner.PinnedTrees.TryGetValue(path, out string? pin) ||
                RoslynHardwareSymbolFingerprint.ComputeSourceDigest(tree) != pin)
                throw new InvalidDataException("Memory checkpoint refers to an unpinned source file.");
            return (pin, tree.GetText(token).Length);
        }

        Dictionary<string, (string Sha256, int Length)>? files = null;
        void VerifyPrimarySource()
        {
            var primary = ReadPinnedSource(origin.Path);
            if (primary.Sha256 != request.Source.SourceDigest)
                throw new InvalidDataException("Memory checkpoint primary source differs from the admitted request.");
            files = new(StringComparer.Ordinal) { [origin.Path] = primary };
        }

        if (boundInput is not null)
            VerifyPrimarySource();

        void VerifySourceSpan(BehavioralMemoryOrigin span)
        {
            if (files is null)
                VerifyPrimarySource();
            if (!files!.TryGetValue(span.Path, out var file))
            {
                file = ReadPinnedSource(span.Path);
                files.Add(span.Path, file);
            }
            if (span.SourceSha256 != file.Sha256 || span.Start < 0 || span.Length <= 0 ||
                (long)span.Start + span.Length > file.Length)
                throw new InvalidDataException("Memory source span differs from the pinned file.");
        }

        void VerifySourceOrigin(BehavioralOrigin span)
        {
            if (string.IsNullOrWhiteSpace(span.Path) || span.Start < 0 || span.Length <= 0 ||
                (long)span.Start + span.Length > int.MaxValue)
                throw new InvalidDataException("Behavioral source span is invalid.");
            if (files is null)
                VerifyPrimarySource();
            string path = span.Path.Replace('\\', '/');
            if (!files!.TryGetValue(path, out var file))
            {
                file = ReadPinnedSource(path);
                files.Add(path, file);
            }
            if ((long)span.Start + span.Length > file.Length)
                throw new InvalidDataException("Behavioral source span differs from the pinned file.");
        }
        boundary = MemoryBoundaryCheckpointCodec.Decode(entry.Boundary, token, expectedSymbol,
            boundStraightLine ? request.Source.SourceDigest : null, VerifySourceSpan, VerifySourceOrigin);
        int holdOrdinal = entry.MaximumEnabledEdges is null ? HoldOrdinal(boundary) : -1;
        if (boundary.Parameters.Count != entry.OrderedInputPorts.Length ||
            entry.OrderedInputPorts.Where((port, index) => index == holdOrdinal ? port != "" :
                string.IsNullOrWhiteSpace(port) || port == request.ClockPort || port == request.ReadDataPort).Any() ||
            entry.MaximumEnabledEdges is null && (holdOrdinal < 0 || holdOrdinal >= entry.OrderedInputPorts.Length))
            throw new InvalidDataException("Memory materialization checkpoint has incompatible ports.");
        Dictionary<string, ulong> expectedFields = new Dictionary<string, ulong>(StringComparer.Ordinal);
        if (!request.Receivers.IsDefault)
        foreach (RamReceiverImage receiver in request.Receivers)
        foreach ((string? name, int value) in receiver.Fields)
        {
            string id = $"object:{receiver.StorageId}.{name}";
            if (!expectedFields.TryAdd(id, unchecked((uint)value)) && expectedFields[id] != unchecked((uint)value))
                throw new InvalidDataException("Conflicting state images for one receiver.");
        }
        if (expectedFields.Count != boundary.StateTargets.Count ||
            boundary.StateTargets.Any(t => !expectedFields.Remove(t.Id, out ulong bits) || bits != t.InitialBits))
            throw new InvalidDataException("Receiver images differ from the pinned BIR.");
        token.ThrowIfCancellationRequested();
        ReadOnlyMemory<byte>[] images = new[] { request.InitialBytes }.Concat(request.AdditionalImages.OrderBy(item => item.Key)
            .Select(item => item.Value)).ToArray();
        if (!shared && request.MemoryBackings is null && request.MemoryAliasing != (images.Length == 1 ? HardwareMemoryAliasing.Unspecified : HardwareMemoryAliasing.Disjoint) ||
            boundary.MemoryTargets.Count != images.Length)
            throw new InvalidDataException("Memory materialization checkpoint differs from the admitted initial images.");
        for (int ordinal = 0; ordinal < images.Length; ordinal++)
        {
            token.ThrowIfCancellationRequested();
            System.Collections.Immutable.ImmutableArray<ulong> elements = boundary.MemoryTargets[ordinal].InitialElements;
            ReadOnlySpan<byte> bytes = images[ordinal].Span;
            if (elements.IsDefault || elements.Length != bytes.Length)
                throw new InvalidDataException("Memory image length differs from the admitted bank.");
            for (int i = 0; i < bytes.Length; i++)
            {
                if ((i & 4095) == 0)
                    token.ThrowIfCancellationRequested();
                if (elements[i] != bytes[i])
                    throw new InvalidDataException("Memory image differs from the admitted bank.");
            }
        }
        token.ThrowIfCancellationRequested();
        return entry;
    }

    private static byte[] CopyPayload(ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        byte[] copy = GC.AllocateUninitializedArray<byte>(payload.Length);
        const int ChunkBytes = 64 * 1024;
        for (int offset = 0; offset < copy.Length;)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min(ChunkBytes, copy.Length - offset);
            payload.Span.Slice(offset, count).CopyTo(copy.AsSpan(offset, count));
            offset += count;
        }
        token.ThrowIfCancellationRequested();
        return copy;
    }

    private static string HashBoundary(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (!bytes.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            int length = Math.Min(bytes.Length, 128 * 1024);
            hash.AppendData(bytes[..length]);
            bytes = bytes[length..];
        }
        token.ThrowIfCancellationRequested();
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static int HoldOrdinal(BehavioralFunctionBoundary boundary)
    {
        if (boundary.MemoryOperations.OfType<BehavioralMemoryReadOperation>().ToArray() is not [{ HoldValueId: { } hold }])
            return -1;
        BehavioralInstruction? definition = boundary.Body.Blocks.SelectMany(block => block.Instructions)
            .SingleOrDefault(instruction => instruction.Result == hold);
        return definition is { Opcode: BehavioralOpcode.Argument, ArgumentOrdinal: { } ordinal } ? ordinal : -1;
    }
}
