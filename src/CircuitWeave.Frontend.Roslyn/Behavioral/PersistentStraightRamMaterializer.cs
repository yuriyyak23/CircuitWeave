using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Materializes a previously captured straight RAM boundary without Roslyn access.</summary>
internal static class PersistentStraightRamMaterializer
{
    internal static HwValidationResult Materialize(BehavioralFunctionBoundary boundary,
        IReadOnlyList<string> orderedInputPorts, string moduleName, string semanticId,
        string clockPort, string readDataPort, HwToolchainIdentity toolchain,
        HwSourceOrigin origin, CancellationToken cancellationToken)
    {
        static HwValidationResult Refuse(string message) => new(false, null,
            [new("CW-RAM-BIR-001", HwDiagnosticSeverity.Error, message)]);
        ArgumentNullException.ThrowIfNull(boundary);
        ArgumentNullException.ThrowIfNull(orderedInputPorts);
        ArgumentNullException.ThrowIfNull(toolchain);
        ArgumentNullException.ThrowIfNull(origin);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrWhiteSpace(moduleName) || string.IsNullOrWhiteSpace(semanticId) ||
            string.IsNullOrWhiteSpace(clockPort) || string.IsNullOrWhiteSpace(readDataPort) ||
            string.Equals(clockPort, readDataPort, StringComparison.Ordinal))
            return Refuse("RAM BIR materialization requires distinct module, clock, and output identities.");

        BehavioralStateTransitionProjectionResult projected = BehavioralStateTransitionEventProjector.Project(boundary);
        if (!projected.Accepted || boundary.MemoryTargets is not [var target] ||
            boundary.MemoryOperations.Count != 2 || boundary.MemoryPhis.Count > 1 ||
            target.ElementType != new BehavioralScalarType("byte", 8, false, false) ||
            target.ElementCount is < 2 or > 4096 || (target.ElementCount & (target.ElementCount - 1)) != 0 ||
            target.InitialElements.Length != target.ElementCount || target.InitialElements.Any(value => value > byte.MaxValue) ||
            boundary.Parameters.Count != orderedInputPorts.Count ||
            orderedInputPorts.Count(string.IsNullOrWhiteSpace) != 1 ||
            orderedInputPorts.Distinct(StringComparer.Ordinal).Count() != orderedInputPorts.Count)
            return Refuse(projected.Refusal ?? "RAM boundary is not one bounded byte-array read/write transition.");

        BehavioralMemoryOperation[] operations = projected.Blocks.SelectMany(block => projected.MemoryEffects(block.BlockId)).ToArray();
        if (operations.Length != 2 || operations.OfType<BehavioralMemoryReadOperation>().ToArray() is not [var read] ||
            operations.OfType<BehavioralMemoryWriteOperation>().ToArray() is not [var write] ||
            read.TargetId != target.Id || write.TargetId != target.Id ||
            read.GuardValueId is null || write.GuardValueId is null || read.HoldValueId is null ||
            read.InputVersion < 0 || write.InputVersion < 0 ||
            write.OutputVersion != write.InputVersion + 1)
            return Refuse("RAM BIR effects must contain one guarded read and one guarded write with valid SSA versions.");

        Dictionary<string, BehavioralInstruction> definitions = boundary.Body.Blocks.SelectMany(block => block.Instructions)
            .ToDictionary(item => item.Result, StringComparer.Ordinal);
        string Port(string valueId)
        {
            if (!definitions.TryGetValue(valueId, out BehavioralInstruction? instruction) ||
                instruction.Opcode != BehavioralOpcode.Argument || instruction.ArgumentOrdinal is not int ordinal ||
                (uint)ordinal >= (uint)orderedInputPorts.Count || string.IsNullOrWhiteSpace(orderedInputPorts[ordinal]))
                throw new InvalidDataException("RAM BIR input must bind an exact ordered argument ordinal.");
            return orderedInputPorts[ordinal];
        }

        int readMask = AddressMask(read.IndexValueId);
        int writeMask = AddressMask(write.IndexValueId);
        if (readMask < 0 || readMask >= target.ElementCount || writeMask < 0 || writeMask >= target.ElementCount ||
            (operations[0] is BehavioralMemoryReadOperation) !=
                (target.ReadDuringWrite == HwReadDuringWrite.OldData))
            return Refuse("RAM BIR mask ranges or read/write collision ordering do not match its validated memory contract.");

        List<HwPortContract> ports = new List<HwPortContract>
        {
            new(clockPort, HwPortDirection.Input, new(1), HwSignalKind.Clock, clockPort)
        };
        for (int ordinal = 0; ordinal < boundary.Parameters.Count; ordinal++)
        {
            if (string.IsNullOrWhiteSpace(orderedInputPorts[ordinal])) continue;
            BehavioralScalarType type = boundary.Parameters[ordinal].Type;
            bool addressInput = IsArgumentFor(read.IndexValueId, ordinal) || IsArgumentFor(write.IndexValueId, ordinal);
            bool needsMask = addressInput &&
                ((IsArgumentFor(read.IndexValueId, ordinal) && readMask != target.ElementCount - 1) ||
                 (IsArgumentFor(write.IndexValueId, ordinal) && writeMask != target.ElementCount - 1));
            HwBitVectorType wireType = addressInput
                ? needsMask ? new(32, HwSignedness.Signed) : new(System.Numerics.BitOperations.Log2((uint)target.ElementCount))
                : type.ClrType switch
            {
                "int" when type.Width == 32 && type.IsSigned => new(32, HwSignedness.Signed),
                "byte" when type.Width == 8 && !type.IsSigned => new(8),
                "bool" when type.Width == 1 => new(1),
                _ => throw new InvalidDataException("RAM BIR has an unsupported input scalar type.")
            };
            if (string.Equals(orderedInputPorts[ordinal], clockPort, StringComparison.Ordinal) ||
                string.Equals(orderedInputPorts[ordinal], readDataPort, StringComparison.Ordinal))
                return Refuse("RAM BIR input names collide with clock or read-data ports.");
            ports.Add(new(orderedInputPorts[ordinal], HwPortDirection.Input, wireType, HwSignalKind.Data, clockPort));
        }
        ports.Add(new(readDataPort, HwPortDirection.Output, new(8), HwSignalKind.Data, clockPort));

        List<HwNode> nodes = new List<HwNode>();
        HashSet<string> reserved = orderedInputPorts.Append(clockPort).Append(readDataPort).ToHashSet(StringComparer.Ordinal);
        string Fresh(string basis)
        {
            string candidate = basis;
            while (!reserved.Add(candidate)) candidate += "_";
            return candidate;
        }
        int AddressMask(string valueId)
        {
            if (!definitions.TryGetValue(valueId, out BehavioralInstruction? operation) || operation.Opcode != BehavioralOpcode.BitwiseAnd ||
                operation.Operands.Count != 2 || !definitions.TryGetValue(operation.Operands[1], out BehavioralInstruction? constant) ||
                constant.Opcode != BehavioralOpcode.Constant || constant.ConstantBits is not { } bits ||
                bits < 0 || bits > int.MaxValue)
                return -1;
            int mask = checked((int)bits);
            return definitions.TryGetValue(operation.Operands[0], out BehavioralInstruction? argument) &&
                argument.Opcode == BehavioralOpcode.Argument && argument.ArgumentOrdinal is int ordinal &&
                (uint)ordinal < (uint)orderedInputPorts.Count ? mask : -1;
        }
        bool IsArgumentFor(string valueId, int ordinal)
        {
            if (!definitions.TryGetValue(valueId, out BehavioralInstruction? operation) || operation.Opcode != BehavioralOpcode.BitwiseAnd ||
                operation.Operands.Count != 2 || !definitions.TryGetValue(operation.Operands[0], out BehavioralInstruction? argument))
                return false;
            return argument.Opcode == BehavioralOpcode.Argument && argument.ArgumentOrdinal == ordinal;
        }
        string Address(string valueId, int mask, string role)
        {
            BehavioralInstruction operation = definitions[valueId];
            int ordinal = definitions[operation.Operands[0]].ArgumentOrdinal!.Value;
            string port = orderedInputPorts[ordinal];
            if (mask == target.ElementCount - 1) return port;
            string constantId = Fresh(role + "_mask_constant");
            string operationId = Fresh(role + "_masked_address");
            nodes.Add(new HwConstantNode(constantId, new(32, HwSignedness.Signed),
                Convert.ToString(mask, 2).PadLeft(32, '0'), origin));
            nodes.Add(new HwOperationNode(operationId, "and", [port, constantId],
                new(32, HwSignedness.Signed), Origin: origin));
            return operationId;
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            string readAddress = Address(read.IndexValueId, readMask, "ram_read");
            string writeAddress = Address(write.IndexValueId, writeMask, "ram_write");
            if (readAddress == writeAddress) return Refuse("RAM BIR requires distinct read and write address inputs.");
            HwMemoryContract memoryContract = new HwMemoryContract(target.ElementCount, target.ElementType.Width,
                1, 1, 1, target.ReadDuringWrite, clockPort, false);
            HwRam1R1WNode ram = new HwRam1R1WNode(Fresh("ram_state"), memoryContract, clockPort,
                readAddress, Port(read.GuardValueId), writeAddress, Port(write.ValueId),
                Port(write.GuardValueId), target.InitialElements.Select(value => (byte)value).ToImmutableArray(), origin);
            nodes.Add(ram);
            nodes.Add(new HwOutputDriveNode(Fresh("ram_read_output"), readDataPort, ram.Id, origin));
            HwHardwareContract contract = new HwHardwareContract(semanticId, HwModuleKind.Memory, ports,
                new(1, 1, clockPort), Memory: memoryContract);
            HwModule module = new HwModule(moduleName, moduleName, ports, nodes, [], contract, origin,
                ClockDomains: [new(clockPort, HwClockEdge.Rising, null)]);
            HwDesign design = new HwDesign("hwir/v0.1", module.Id, [module], toolchain, []);
            return new FailClosedHardwareIrValidator().Validate(design, cancellationToken);
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidDataException or
            InvalidOperationException or OverflowException)
        {
            return Refuse(exception.Message);
        }
    }
}

