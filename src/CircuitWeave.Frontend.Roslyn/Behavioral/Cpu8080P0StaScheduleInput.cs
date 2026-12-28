using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.Verification.Scheduling;
using Microsoft.CodeAnalysis;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Local STA effect with source span and memory SSA versions.</summary>
public sealed record Cpu8080P0StaEffect(string OperationId, string BlockId, int EffectOrder,
    string IndexValueId, string DataValueId, string InputVersion, string? OutputVersion,
    string SourcePath, int SourceStart, int SourceLength, string SourceSha256);

/// <summary>Source BIR values contributing to the STA store address.</summary>
public sealed record Cpu8080P0AddressMapping(string LowRead, string HighRead,
    string LowExtension, string HighExtension, string Shift, string Or, string Truncation);

internal sealed record Cpu8080P0SharedAddressMapping(string BirSha256, Cpu8080P0AddressMapping Mapping);

/// <summary>Internal, fail-closed join consumed by the approved reader facade.</summary>
internal sealed record Cpu8080P0ReaderAddressMapping(
    // This digest is the typed boundary digest used by MapSharedAddress.
    // CanonicalBirSha256 is supplied separately through reader pins.
    string BirSha256,
    string RegionId,
    string BackingRegionId,
    string SourceRegionId,
    string ImageSha256,
    ImmutableArray<StepMemoryBirEffect> Effects,
    Cpu8080P0AddressMapping AddressMapping);

/// <summary>STA diagnostic graph keyed by local SSA values, with memory events in the same order domain.</summary>
public sealed record Cpu8080P0StaScheduleInput(string SemanticDigest, string ImageSha256,
    ImmutableArray<(int Order, BehavioralScheduleOperationV1 Operation)> Operations,
    ImmutableArray<Cpu8080P0StaEffect> Effects, string NextPc, string Cycles,
    BehavioralScheduleCatalogBindingResult Resources)
{
    /// <summary>STA-local address mapping, established while inspecting the source boundary.</summary>
    public Cpu8080P0AddressMapping? AddressMapping { get; init; }

    /// <summary>Translate the actual PC update binding to the serial scheduler profile.</summary>
    public ScheduleOperationProfile GetSerialNextPcProfile()
    {
        if (Operations.IsDefaultOrEmpty)
            throw new InvalidDataException("STA PC update requires an admitted operation list.");
        if (Resources is null || !Resources.Accepted || Resources.TimingBindings.IsDefault || Resources.Resources.IsDefault ||
            Resources.TimingBindings.Any(row => row is null || string.IsNullOrWhiteSpace(row.RequiredResourceId) ||
                Resources.Resources.Count(resource => resource is not null && resource.Id == row.RequiredResourceId) != 1 ||
                !Resources.Resources.Any(resource => resource is not null && resource.Id == row.RequiredResourceId &&
                    resource.Capacity > 0 && resource.IssueIntervalCycles is >= 1 and <= 32)))
            throw new InvalidDataException("STA target FU bindings require unique valid capacity rows in the accepted catalog.");
        var matches = Operations.Where(row => row.Operation.ResultValueId == NextPc).Take(2).ToArray();
        if (matches.Length != 1)
            throw new InvalidDataException("STA PC update requires exactly one matching operation.");
        var operation = matches[0].Operation;
        if (operation.Signature != "Add:ushort(ushort,ushort)" || !Resources.Accepted)
            throw new InvalidDataException("STA PC update has no accepted ushort add binding.");
        var bindings = Resources.TimingBindings.Where(row => row.Signature == operation.Signature).Take(2).ToArray();
        if (bindings.Length != 1)
            throw new InvalidDataException("STA PC update requires exactly one matching target FU binding.");
        var binding = bindings[0];
        if (binding.ResultLatencyCycles is not (>= 1 and <= 1_000_000) ||
            binding.CombinationalDelayPicoseconds is null or < 0 ||
            !binding.ResourceModelKnown || binding.RequiredResourceId is null ||
            binding.ResourceOccupancyCycles is < 1 or > 32 ||
            Resources.Resources.Count(row => row is not null && row.Id == binding.RequiredResourceId &&
                row.Capacity > 0 && row.IssueIntervalCycles is >= 1 and <= 32) != 1 ||
            Resources.Resources.Count(row => row is not null && row.Id == binding.RequiredResourceId) != 1)
            throw new InvalidDataException("STA PC update lacks a compatible target FU reservation.");
        return new("step.next-pc", binding.ResultLatencyCycles, binding.CombinationalDelayPicoseconds,
            true, binding.RequiredResourceId, binding.ResourceOccupancyCycles);
    }
}

public sealed partial class BoundedRoslynHardwareFrontend
{
    internal static Cpu8080P0ReaderAddressMapping CreateReaderAddressMapping(
        BehavioralFunctionBoundary boundary,
        StepMemoryBirProjection projection,
        Cpu8080P0SharedAddressMapping address,
        CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(projection);
        ArgumentNullException.ThrowIfNull(address);
        var region = boundary.MemoryTargets.Single();
        string imageSha = Convert.ToHexStringLower(SHA256.HashData(
            region.InitialElements.Select(value => (byte)value).ToArray()));
        if (projection.RegionId != region.Id || projection.BackingRegionId != region.BackingRegionId ||
            projection.Effects.Length != 4 || boundary.MemoryOperations.Count != 4 ||
            string.IsNullOrWhiteSpace(projection.SourceRegionId) ||
            projection.ImageSha256 != imageSha)
            throw new InvalidDataException("Reader mapping does not match the selected memory boundary.");
        byte[] boundaryBytes = MemoryBoundaryCheckpointCodec.Encode(boundary, token);
        string birSha = Convert.ToHexStringLower(SHA256.HashData(boundaryBytes));
        if (!string.Equals(birSha, address.BirSha256, StringComparison.Ordinal))
            throw new InvalidDataException("Reader mapping boundary digest differs from the address mapping.");
        string[] aliases = ["step.fetch-opcode", "sta.read-low", "sta.read-high", "sta.write-accumulator"];
        for (int i = 0; i < aliases.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            StepMemoryBirEffect effect = projection.Effects[i];
            var birEffect = boundary.MemoryOperations[i];
            string expectedData = birEffect switch
            {
                BehavioralMemoryReadOperation read => read.ResultValueId,
                BehavioralMemoryWriteOperation write => write.ValueId,
                _ => throw new InvalidDataException("Reader mapping contains an unsupported memory operation.")
            };
            if (string.IsNullOrWhiteSpace(effect.SourceEffectId) || effect.SourceEffectId.Contains('\0') ||
                effect.OperationId != aliases[i] || effect.BlockId != boundary.Body.EntryBlock ||
                effect.EffectOrder != birEffect.Order || effect.IndexValueId != birEffect.IndexValueId ||
                effect.DataValueId != expectedData ||
                effect.InputVersion != "mem_v0" ||
                (i == 3 ? effect.OutputVersion != "mem_v1" : effect.OutputVersion is not null))
                throw new InvalidDataException("Reader mapping effect order or memory version chain is unsupported.");
        }
        if (projection.Effects[1].DataValueId != address.Mapping.LowRead ||
            projection.Effects[2].DataValueId != address.Mapping.HighRead ||
            projection.Effects[3].IndexValueId != address.Mapping.Truncation)
            throw new InvalidDataException("Reader mapping SSA IDs differ from the address mapping.");
        if (projection.Effects.Any(effect => effect.SourceSha256 is not { Length: 64 } ||
                effect.SourceSha256.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')) ||
                string.IsNullOrWhiteSpace(effect.SourcePath) || effect.SourcePath.Contains('\0') ||
                effect.SourceStart < 0 || effect.SourceLength <= 0))
            throw new InvalidDataException("Reader mapping source provenance is inconsistent.");
        return new(birSha, projection.RegionId, projection.BackingRegionId,
            projection.SourceRegionId, imageSha, projection.Effects, address.Mapping);
    }

    // The producer must supply the very boundary used for execution and scheduling.
    internal static Cpu8080P0SharedAddressMapping MapSharedAddress(
        BehavioralFunctionBoundary boundary, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(boundary);
        token.ThrowIfCancellationRequested();
        if (boundary.Body.Blocks.Count != 1 ||
            boundary.MemoryOperations is not [BehavioralMemoryReadOperation fetch,
                BehavioralMemoryReadOperation low, BehavioralMemoryReadOperation high,
                BehavioralMemoryWriteOperation write])
            throw new InvalidDataException("Shared BIR must contain fetch, two reads and one store.");
        var block = boundary.Body.Blocks[0];
        var region = boundary.MemoryTargets.Single();
        if (block.Id != boundary.Body.EntryBlock ||
            region.Id != region.BackingRegionId || region.ElementCount != 65_536 ||
            region.ElementType != new BehavioralScalarType("byte", 8, false, false) ||
            region.CurrentVersion != 0 ||
            fetch.TargetId != region.Id || low.TargetId != region.Id || high.TargetId != region.Id ||
            write.TargetId != region.Id || fetch.InputVersion != 0 || low.InputVersion != 0 ||
            high.InputVersion != 0 || write.InputVersion != 0 || write.OutputVersion != 1 ||
            fetch.BlockId != block.Id || low.BlockId != block.Id || high.BlockId != block.Id ||
            write.BlockId != block.Id || string.IsNullOrWhiteSpace(fetch.ResultValueId) ||
            string.IsNullOrWhiteSpace(low.ResultValueId) || string.IsNullOrWhiteSpace(high.ResultValueId) ||
            fetch.GuardValueId is not null || low.GuardValueId is not null ||
            high.GuardValueId is not null || write.GuardValueId is not null ||
            fetch.HoldValueId is not null || low.HoldValueId is not null || high.HoldValueId is not null ||
            new[] { fetch.ResultValueId, low.ResultValueId, high.ResultValueId }.Distinct(StringComparer.Ordinal).Count() != 3 ||
            fetch.Order >= low.Order || low.Order >= high.Order || high.Order >= write.Order)
            throw new InvalidDataException("Shared BIR memory identity, versions or ordering are unsupported.");
        var nodes = block.Instructions.ToDictionary(i => i.Result, StringComparer.Ordinal);
        if (nodes.ContainsKey(fetch.ResultValueId) || nodes.ContainsKey(low.ResultValueId) ||
            nodes.ContainsKey(high.ResultValueId) ||
            boundary.MemoryVersionIdentities.Count(v => v.TargetId == region.Id) != 2 ||
            boundary.MemoryVersionIdentities.Count(v => v.TargetId == region.Id && v.Version == 0 &&
                v.SourceVersionId == "mem_v0") != 1 ||
            boundary.MemoryVersionIdentities.Count(v => v.TargetId == region.Id && v.Version == 1 &&
                v.SourceVersionId == "mem_v1") != 1)
            throw new InvalidDataException("Shared BIR SSA identities or memory version identities are invalid.");
        var int32 = new BehavioralScalarType("int", 32, true, false);
        var uint16 = new BehavioralScalarType("ushort", 16, false, false);
        void Check(string id, BehavioralOpcode opcode, BehavioralScalarType type,
            BehavioralConversionKind? conversion, params string[] operands)
        {
            if (!nodes.TryGetValue(id, out var node) || node.Opcode != opcode || node.Type != type ||
                node.ConversionKind != conversion || !node.Operands.SequenceEqual(operands))
                throw new InvalidDataException("Shared BIR address computation is unsupported.");
        }
        Check("hi_i32", BehavioralOpcode.Convert, int32, BehavioralConversionKind.ZeroExtend, high.ResultValueId);
        Check("lo_i32", BehavioralOpcode.Convert, int32, BehavioralConversionKind.ZeroExtend, low.ResultValueId);
        Check("hi_shift", BehavioralOpcode.ShiftLeft, int32, null, "hi_i32", "shift_8");
        Check("word_i32", BehavioralOpcode.BitwiseOr, int32, null, "hi_shift", "lo_i32");
        Check(write.IndexValueId, BehavioralOpcode.Convert, uint16, BehavioralConversionKind.Truncate, "word_i32");
        Check("shift_8", BehavioralOpcode.Constant, int32, null);
        if (nodes["shift_8"].ConstantBits != 8)
            throw new InvalidDataException("Shared BIR shift constant must be eight.");
        if (nodes["hi_i32"].EffectOrder is not int hiOrder || hiOrder <= high.Order ||
            nodes["lo_i32"].EffectOrder is not int loOrder || loOrder <= low.Order ||
            nodes["hi_shift"].EffectOrder is not int shiftOrder || shiftOrder <= hiOrder ||
            nodes["word_i32"].EffectOrder is not int orOrder || orOrder <= shiftOrder || orOrder <= loOrder ||
            nodes[write.IndexValueId].EffectOrder is not int truncateOrder ||
            truncateOrder <= orOrder || truncateOrder >= write.Order)
            throw new InvalidDataException("Shared BIR address computation order is unsupported.");
        byte[] bytes = MemoryBoundaryCheckpointCodec.Encode(boundary, token);
        return new(Convert.ToHexStringLower(SHA256.HashData(bytes)),
            new(low.ResultValueId, high.ResultValueId, "lo_i32", "hi_i32", "hi_shift",
                "word_i32", write.IndexValueId));
    }

    /// <summary>Inspect the pinned STA body before opcode fetch composition.</summary>
    public Cpu8080P0StaScheduleInput InspectStaScheduleInput(HardwareBindingSource source,
        ReadOnlyMemory<byte> memory, string variant, ImmutableDictionary<string, Cpu8080P0ResourceTiming> target,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (memory.Length != 65_536)
            throw new InvalidDataException("STA requires a 65536-byte image.");
        byte[] image = memory.ToArray();
        var owner = inputs.CompileSourceNodes(token).SingleOrDefault(node =>
            node.Compilation.AssemblyName == source.Assembly && node.PinnedTrees.ContainsKey(source.Path));
        if (owner is null || owner.Compilation.GetDiagnostics(token).Any(d => d.Severity == DiagnosticSeverity.Error))
            throw new InvalidDataException("STA requires a single compilable pinned owner.");
        var method = new RoslynHardwareSymbolResolver().ResolveExactMethod(owner.Compilation, source);
        var boundary = BuildSta(owner.Compilation, method, inputs.SourcePins(),
            image.Select(value => (ulong)value).ToImmutableArray(), token);
        var block = boundary.Body.Blocks.Single();
        var types = block.Instructions.ToDictionary(i => i.Result, i => i.Type, StringComparer.Ordinal);
        var effects = ImmutableArray.CreateBuilder<Cpu8080P0StaEffect>();
        foreach (var effect in boundary.MemoryOperations)
        {
            var origin = effect.Origin ?? throw new InvalidDataException("Missing STA memory origin.");
            var data = effect switch
            {
                BehavioralMemoryReadOperation read => read.ResultValueId,
                BehavioralMemoryWriteOperation write => write.ValueId,
                _ => throw new InvalidDataException("Unexpected STA memory effect.")
            };
            if (effect is BehavioralMemoryReadOperation)
                types.Add(data, boundary.MemoryTargets.Single().ElementType);
            string Version(int version) => boundary.MemoryVersionIdentities.Single(row =>
                row.TargetId == effect.TargetId && row.Version == version).SourceVersionId;
            string operationId = data switch
            {
                "read_lo" => "sta.read-low",
                "read_hi" => "sta.read-high",
                "sta.a" => "sta.write-accumulator",
                _ => throw new InvalidDataException("Unknown STA memory value.")
            };
            effects.Add(new(operationId, effect.BlockId, effect.Order, effect.IndexValueId, data,
                Version(effect.InputVersion), effect is BehavioralMemoryWriteOperation store ? Version(store.OutputVersion) : null,
                origin.Path, origin.Start, origin.Length, origin.SourceSha256));
        }

        var operations = block.Instructions
            .Where(i => i.Opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant))
            .Select(i => (Order: i.EffectOrder ?? throw new InvalidDataException("Missing STA operation order."),
                Operation: new BehavioralScheduleOperationV1(i.Result,
                    BehavioralScheduleOperationSignature.Create(i, types), i.Result, [.. i.Operands])))
            .ToImmutableArray();
        var resources = Cpu8080P0FunctionalUnitCatalog.BindTarget(
            operations.Select(row => row.Operation).ToArray(), variant, target);
        if (!resources.Accepted)
            throw new InvalidDataException(resources.Refusal);

        // Verify the exact dataflow and constant before describing the aggregate.
        // Operation names are local SSA identities, not scheduler or physical-unit IDs.
        var definitions = block.Instructions.ToDictionary(i => i.Result, StringComparer.Ordinal);
        var storeEffect = boundary.MemoryOperations.OfType<BehavioralMemoryWriteOperation>().Single();
        BehavioralInstruction Node(string value, BehavioralOpcode opcode, BehavioralConversionKind? conversion,
            params string[] operands)
        {
            if (!definitions.TryGetValue(value, out var instruction) || instruction.Opcode != opcode ||
                instruction.ConversionKind != conversion || !instruction.Operands.SequenceEqual(operands))
                throw new InvalidDataException("STA address assembly does not match the pinned BIR dataflow.");
            return instruction;
        }
        Node(storeEffect.IndexValueId, BehavioralOpcode.Convert, BehavioralConversionKind.Truncate, "word_i32");
        Node("word_i32", BehavioralOpcode.BitwiseOr, null, "hi_shift", "lo_i32");
        Node("hi_shift", BehavioralOpcode.ShiftLeft, null, "hi_i32", "shift_8");
        Node("hi_i32", BehavioralOpcode.Convert, BehavioralConversionKind.ZeroExtend, "read_hi");
        Node("lo_i32", BehavioralOpcode.Convert, BehavioralConversionKind.ZeroExtend, "read_lo");
        var shiftAmount = Node("shift_8", BehavioralOpcode.Constant, null);
        if (shiftAmount.ConstantBits != 8 || shiftAmount.Type.ClrType != "int")
            throw new InvalidDataException("STA address shift amount is not the pinned Int32 constant eight.");
        var int32 = new BehavioralScalarType("int", 32, true, false);
        var uint16 = new BehavioralScalarType("ushort", 16, false, false);
        var byteType = new BehavioralScalarType("byte", 8, false, false);
        if (types["read_lo"] != byteType || types["read_hi"] != byteType ||
            types["lo_i32"] != int32 || types["hi_i32"] != int32 ||
            types["hi_shift"] != int32 || types["word_i32"] != int32 ||
            types[storeEffect.IndexValueId] != uint16 || shiftAmount.Type != int32)
            throw new InvalidDataException("STA address assembly has unsupported widths or signedness.");
        if (boundary.MemoryOperations is not [BehavioralMemoryReadOperation low,
                BehavioralMemoryReadOperation high, BehavioralMemoryWriteOperation finalWrite] ||
            low.ResultValueId != "read_lo" || high.ResultValueId != "read_hi" ||
            finalWrite.IndexValueId != storeEffect.IndexValueId ||
            low.TargetId != high.TargetId || low.TargetId != finalWrite.TargetId ||
            low.InputVersion != high.InputVersion || low.InputVersion != finalWrite.InputVersion ||
            low.Order >= high.Order || high.Order >= finalWrite.Order)
            throw new InvalidDataException("STA address assembly requires ordered reads and a store on one memory version.");
        var mapping = new Cpu8080P0AddressMapping("read_lo", "read_hi", "lo_i32", "hi_i32",
            "hi_shift", "word_i32", storeEffect.IndexValueId);
        return new(boundary.SemanticTextSha256, Convert.ToHexStringLower(SHA256.HashData(image)),
            operations, effects.ToImmutable(), block.ReturnValues[1], block.ReturnValues[0], resources)
        { AddressMapping = mapping };
    }
}
