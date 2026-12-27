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
        var operation = Operations.Single(row => row.Operation.ResultValueId == NextPc).Operation;
        if (operation.Signature != "Add:ushort(ushort,ushort)" || !Resources.Accepted)
            throw new InvalidDataException("STA PC update has no accepted ushort add binding.");
        var binding = Resources.TimingBindings.Single(row => row.Signature == operation.Signature);
        if (binding.ResultLatencyCycles is not (>= 1 and <= 1_000_000) ||
            binding.CombinationalDelayPicoseconds is null or < 0 ||
            !binding.ResourceModelKnown || binding.RequiredResourceId is null ||
            binding.ResourceOccupancyCycles is < 1 or > 32 ||
            !Resources.Resources.Any(row => row.Id == binding.RequiredResourceId))
            throw new InvalidDataException("STA PC update lacks a compatible target FU reservation.");
        return new("step.next-pc", binding.ResultLatencyCycles, binding.CombinationalDelayPicoseconds,
            true, binding.RequiredResourceId, binding.ResourceOccupancyCycles);
    }
}

public sealed partial class BoundedRoslynHardwareFrontend
{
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
        var mapping = new Cpu8080P0AddressMapping("read_lo", "read_hi", "lo_i32", "hi_i32",
            "hi_shift", "word_i32", storeEffect.IndexValueId);
        return new(boundary.SemanticTextSha256, Convert.ToHexStringLower(SHA256.HashData(image)),
            operations, effects.ToImmutable(), block.ReturnValues[1], block.ReturnValues[0], resources)
        { AddressMapping = mapping };
    }
}
