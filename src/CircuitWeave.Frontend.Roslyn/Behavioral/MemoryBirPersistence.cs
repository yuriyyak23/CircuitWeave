using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend : IPersistentHardwareMemoryFrontend
{
    private const string MemoryBirSchema = "circuitweave.memory-materialization-input/v1";
    private const int MemoryBirMaximumBytes = 8 * 1024 * 1024;
    private sealed record MemoryBirEnvelope(string Schema, byte[] Boundary, HwSourceOrigin Origin,
        string[] OrderedInputPorts, int? MaximumEnabledEdges, string CanonicalHwirDigest);

    private static readonly JsonSerializerOptions MemoryBirWire = new()
    {
        MaxDepth = 16,
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    HardwareMemoryBirResult IPersistentHardwareMemoryFrontend.ExtractMemoryBir(HardwareMemoryBirRequest request,
        CancellationToken token)
    {
        var validation = ExtractBoundedRam(request.Source, request.ModuleName, request.SemanticId,
            request.ClockPort, request.ReadDataPort, request.InitialBytes, request.AdditionalImages,
            request.MemoryAliasing, request.Toolchain, out var boundary, token);
        if (!validation.Accepted || validation.Validated is not { } validated)
            return new(validation, null);
        var module = validated.Design.Modules.Single();
        bool cyclic = validated.Design.Toolchain.HardwareLanguageProfile == HwClockedProfiles.TransactionFsm;
        var ports = module.Ports.Where(port => port.Direction == HwPortDirection.Input &&
                port.Kind == HwSignalKind.Data && (!cyclic || port.Name != validated.TransactionFsm?.EnablePort))
            .Select(port => port.Name).ToArray();
        if (!cyclic && boundary is not null)
        {
            int hold = HoldOrdinal(boundary);
            if (hold < 0 || hold > ports.Length)
                throw new InvalidDataException("RAM hold operand does not identify an omitted port.");
            var ordered = ports.ToList();
            ordered.Insert(hold, "");
            ports = ordered.ToArray();
        }
        if (boundary is null || module.Origin is null || cyclic != (validated.TransactionFsm is not null) ||
            ports.Length != boundary.Parameters.Count)
            throw new InvalidDataException("Validated RAM omitted its typed boundary or interface.");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new MemoryBirEnvelope(MemoryBirSchema,
            MemoryBoundaryCheckpointCodec.Encode(boundary), module.Origin, ports,
            validated.TransactionFsm?.MaximumEnabledEdges, validated.CanonicalDigest), MemoryBirWire);
        if (bytes.Length > MemoryBirMaximumBytes)
            throw new InvalidDataException("Memory materialization checkpoint exceeds its byte budget.");
        return new(validation, bytes);
    }

    HwValidationResult IPersistentHardwareMemoryFrontend.MaterializeMemoryBir(HardwareMemoryBirRequest request,
        ReadOnlyMemory<byte> payload, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (payload.Length is < 1 or > MemoryBirMaximumBytes)
            throw new InvalidDataException("Memory materialization checkpoint exceeds its byte budget.");
        var entry = JsonSerializer.Deserialize<MemoryBirEnvelope>(payload.Span, MemoryBirWire)
            ?? throw new InvalidDataException("Missing memory checkpoint envelope.");
        if (entry.Schema != MemoryBirSchema || entry.Boundary is not { Length: > 0 } ||
            entry.Origin is not { Role: HwSourceRole.Primary } origin ||
            origin.Repository != request.Source.Repository || origin.Commit != request.Source.Commit ||
            origin.Path != request.Source.Path.Replace('\\', '/') || origin.IdentityDigest != request.Source.SymbolDigest ||
            origin.Assembly != (request.Source.Assembly ?? inputs.AssemblyName) ||
            entry.CanonicalHwirDigest is not { Length: 64 } || !entry.CanonicalHwirDigest.All(char.IsAsciiHexDigitLower) ||
            entry.OrderedInputPorts is not { Length: <= 128 } ||
            entry.OrderedInputPorts.Distinct(StringComparer.Ordinal).Count() != entry.OrderedInputPorts.Length)
            throw new InvalidDataException("Memory materialization checkpoint differs from the pinned source.");
        var boundary = MemoryBoundaryCheckpointCodec.Decode(entry.Boundary);
        int holdOrdinal = entry.MaximumEnabledEdges is null ? HoldOrdinal(boundary) : -1;
        if (boundary.Parameters.Count != entry.OrderedInputPorts.Length ||
            entry.OrderedInputPorts.Where((port, index) => string.IsNullOrWhiteSpace(port) != (index == holdOrdinal)).Any() ||
            entry.MaximumEnabledEdges is null && (holdOrdinal < 0 || holdOrdinal >= entry.OrderedInputPorts.Length))
            throw new InvalidDataException("Memory materialization checkpoint has incompatible ports.");
        var images = new[] { request.InitialBytes }.Concat(request.AdditionalImages.OrderBy(item => item.Key)
            .Select(item => item.Value)).ToArray();
        if (boundary.MemoryTargets.Count != images.Length ||
            boundary.MemoryTargets.Where((target, ordinal) =>
                !target.InitialElements.SequenceEqual(images[ordinal].ToArray().Select(value => (ulong)value))).Any())
            throw new InvalidDataException("Memory materialization checkpoint differs from the admitted initial images.");

        HwValidationResult result;
        if (entry.MaximumEnabledEdges is not { } maximum)
            result = PersistentStraightRamMaterializer.Materialize(boundary, entry.OrderedInputPorts,
                request.ModuleName, request.SemanticId, request.ClockPort, request.ReadDataPort,
                request.Toolchain, origin, token);
        else
        {
            var design = TransactionFsmMaterializer.Build(boundary, entry.OrderedInputPorts, maximum,
                request.ModuleName, request.SemanticId, request.ClockPort, request.ReadDataPort,
                request.Toolchain, origin, token);
            result = new FailClosedHardwareIrValidator().Validate(design, token);
        }
        if (result.Accepted && result.Validated?.CanonicalDigest != entry.CanonicalHwirDigest)
            throw new InvalidDataException("Reopened memory BIR produced a different canonical HWIR.");
        return result;
    }

    private static int HoldOrdinal(BehavioralFunctionBoundary boundary)
    {
        if (boundary.MemoryOperations.OfType<BehavioralMemoryReadOperation>().ToArray() is not [{ HoldValueId: { } hold }])
            return -1;
        var definition = boundary.Body.Blocks.SelectMany(block => block.Instructions)
            .SingleOrDefault(instruction => instruction.Result == hold);
        return definition is { Opcode: BehavioralOpcode.Argument, ArgumentOrdinal: { } ordinal } ? ordinal : -1;
    }
}