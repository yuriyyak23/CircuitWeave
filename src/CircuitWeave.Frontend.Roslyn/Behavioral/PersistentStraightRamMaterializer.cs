using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

/// <summary>Materializes a previously captured straight RAM boundary without Roslyn access.</summary>
internal static class PersistentStraightRamMaterializer
{
    private readonly record struct AddressShape(int Ordinal, bool HasOffset,
        System.Numerics.BigInteger OffsetBits, int Mask, int? InnerMask);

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
        // The physical read enable holds the output register. Its prior value is
        // the one omitted BIR argument, and the sole result must come from this read.
        if (!definitions.TryGetValue(read.HoldValueId, out var hold) ||
            hold is not { Opcode: BehavioralOpcode.Argument, ArgumentOrdinal: int holdOrdinal } ||
            (uint)holdOrdinal >= (uint)orderedInputPorts.Count || orderedInputPorts[holdOrdinal] != "" ||
            boundary.Results is not [{ Ordinal: 0 } result] || result.Name != readDataPort || result.Type != target.ElementType ||
            boundary.Selectors is not [{ ResultOrdinal: 0 } selector] || selector.BlockId != read.BlockId ||
            selector.Value != read.ResultValueId || boundary.StateCommits.Count != 0 || boundary.StateTargets.Count != 0 ||
            boundary.Body.BlockArguments.Count != 0 || definitions.Values.Any(item => item.Opcode is not
                (BehavioralOpcode.Argument or BehavioralOpcode.Constant or BehavioralOpcode.BitwiseAnd or BehavioralOpcode.Add)))
            return Refuse("RAM BIR must return the guarded read and bind its hold to the prior output.");

        BehavioralFunctionBodyBlock entry = boundary.Body.Blocks.Single(block => block.Id == boundary.Body.EntryBlock);
        BehavioralFunctionBodyBlock exit = boundary.Body.Blocks.Single(block => block.Id == read.BlockId);
        if (exit.TerminatorKind != BehavioralTerminatorKind.Return ||
            exit.ReturnValues is not [var returned] || returned != read.ResultValueId ||
            write.InputVersion != 0)
            return Refuse("RAM BIR must retire the guarded read and write from the initial memory version.");

        if (boundary.Body.Blocks.Count == 1)
        {
            int expectedReadVersion = target.ReadDuringWrite == HwReadDuringWrite.NewData ? write.OutputVersion : 0;
            if (write.BlockId != entry.Id || boundary.MemoryPhis.Count != 0 || read.InputVersion != expectedReadVersion)
                return Refuse("Straight RAM BIR does not preserve the read/write memory version.");
        }
        else
        {
            BehavioralFunctionBodyBlock store = boundary.Body.Blocks.Single(block => block.Id == write.BlockId);
            if (boundary.Body.Blocks.Count != 3 || target.ReadDuringWrite != HwReadDuringWrite.NewData ||
                entry.TerminatorKind != BehavioralTerminatorKind.ConditionalBranch || entry.Condition != write.GuardValueId ||
                entry.TrueTarget != store.Id || entry.FalseTarget != exit.Id ||
                store.TerminatorKind != BehavioralTerminatorKind.Branch || store.TrueTarget != exit.Id ||
                boundary.MemoryPhis is not [var phi] || phi.BlockId != exit.Id || phi.TargetId != target.Id ||
                phi.OutputVersion != read.InputVersion || phi.IncomingByPredecessor.Count != 2 ||
                !phi.IncomingByPredecessor.TryGetValue(entry.Id, out int bypass) || bypass != write.InputVersion ||
                !phi.IncomingByPredecessor.TryGetValue(store.Id, out int updated) || updated != write.OutputVersion)
                return Refuse("RAM BIR store branch and bypass must match the physical write enable and memory versions.");
        }

        int InputOrdinal(string valueId)
        {
            if (!definitions.TryGetValue(valueId, out BehavioralInstruction? instruction) ||
                instruction.Opcode != BehavioralOpcode.Argument || instruction.ArgumentOrdinal is not int ordinal ||
                (uint)ordinal >= (uint)orderedInputPorts.Count || string.IsNullOrWhiteSpace(orderedInputPorts[ordinal]))
                return -1;
            return ordinal;
        }

        if (!TryAddress(read.IndexValueId, out AddressShape readAddressShape) ||
            !TryAddress(write.IndexValueId, out AddressShape writeAddressShape) ||
            (operations[0] is BehavioralMemoryReadOperation) !=
                (target.ReadDuringWrite == HwReadDuringWrite.OldData))
            return Refuse("RAM BIR mask ranges or read/write collision ordering do not match its validated memory contract.");

        int readEnable = InputOrdinal(read.GuardValueId);
        int writeEnable = InputOrdinal(write.GuardValueId);
        int writeData = InputOrdinal(write.ValueId);
        int[] roles = [readAddressShape.Ordinal, writeAddressShape.Ordinal, readEnable, writeEnable, writeData, holdOrdinal];
        if (boundary.Parameters.Count != roles.Length || roles.Any(ordinal => ordinal < 0) ||
            roles.Distinct().Count() != roles.Length)
            return Refuse("RAM BIR requires distinct exact formals for both addresses, both enables, write data and prior output.");

        int readMask = readAddressShape.Mask;
        int writeMask = writeAddressShape.Mask;

        List<HwPortContract> ports = new List<HwPortContract>
        {
            new(clockPort, HwPortDirection.Input, new(1), HwSignalKind.Clock, clockPort)
        };
        for (int ordinal = 0; ordinal < boundary.Parameters.Count; ordinal++)
        {
            if (string.IsNullOrWhiteSpace(orderedInputPorts[ordinal])) continue;
            BehavioralScalarType type = boundary.Parameters[ordinal].Type;
            bool readUses = readAddressShape.Ordinal == ordinal;
            bool writeUses = writeAddressShape.Ordinal == ordinal;
            bool addressInput = readUses || writeUses;
            bool needsS32 = addressInput &&
                (readUses && (readAddressShape.HasOffset || readMask != target.ElementCount - 1) ||
                 writeUses && (writeAddressShape.HasOffset || writeMask != target.ElementCount - 1));
            HwBitVectorType wireType = addressInput
                ? needsS32 ? new(32, HwSignedness.Signed) : new(System.Numerics.BitOperations.Log2((uint)target.ElementCount))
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
        bool TryAddress(string valueId, out AddressShape shape)
        {
            shape = default;
            if (!definitions.TryGetValue(valueId, out BehavioralInstruction? operation) ||
                operation.Opcode != BehavioralOpcode.BitwiseAnd || operation.Operands.Count != 2 ||
                operation.Type != new BehavioralScalarType("int", 32, true, false) ||
                !definitions.TryGetValue(operation.Operands[1], out BehavioralInstruction? maskConstant) ||
                maskConstant.Opcode != BehavioralOpcode.Constant ||
                maskConstant.Type != new BehavioralScalarType("int", 32, true, false) ||
                maskConstant.ConstantBits is not { } maskBits || maskBits < 0 ||
                maskBits > uint.MaxValue || maskBits >= target.ElementCount ||
                !definitions.TryGetValue(operation.Operands[0], out BehavioralInstruction? addressValue))
                return false;

            bool hasOffset = addressValue.Opcode == BehavioralOpcode.Add;
            System.Numerics.BigInteger offsetBits = default;
            BehavioralInstruction? argument = addressValue;
            int? innerMask = null;
            if (hasOffset)
            {
                if (addressValue.Operands.Count != 2 ||
                    addressValue.Type != new BehavioralScalarType("int", 32, true, false) ||
                    !definitions.TryGetValue(addressValue.Operands[0], out argument) ||
                    !definitions.TryGetValue(addressValue.Operands[1], out BehavioralInstruction? offsetConstant) ||
                    offsetConstant.Opcode != BehavioralOpcode.Constant ||
                    offsetConstant.Type != new BehavioralScalarType("int", 32, true, false) ||
                    offsetConstant.ConstantBits is not { } bits || bits < 0 || bits > uint.MaxValue)
                    return false;
                offsetBits = bits;
                if (argument.Opcode == BehavioralOpcode.BitwiseAnd)
                {
                    if (argument.Type != new BehavioralScalarType("int", 32, true, false) ||
                        argument.Operands.Count != 2 ||
                        !definitions.TryGetValue(argument.Operands[1], out BehavioralInstruction? innerConstant) ||
                        innerConstant.Opcode != BehavioralOpcode.Constant ||
                        innerConstant.Type != new BehavioralScalarType("int", 32, true, false) ||
                        innerConstant.ConstantBits is not { } innerBits || innerBits < 0 ||
                        innerBits >= target.ElementCount ||
                        !definitions.TryGetValue(argument.Operands[0], out BehavioralInstruction? maskedAddress))
                        return false;
                    argument = maskedAddress;
                    int delta = unchecked((int)(uint)offsetBits);
                    if (delta == 0 || (long)delta + (int)innerBits > int.MaxValue)
                        return false;
                    innerMask = (int)innerBits;
                }
            }
            if (argument is null || argument.Opcode != BehavioralOpcode.Argument ||
                argument.Type != new BehavioralScalarType("int", 32, true, false) ||
                argument.ArgumentOrdinal is not int ordinal || (uint)ordinal >= (uint)orderedInputPorts.Count)
                return false;
            shape = new AddressShape(ordinal, hasOffset, offsetBits, (int)maskBits, innerMask);
            return true;

        }
        string Address(AddressShape shape, string role)
        {
            string port = orderedInputPorts[shape.Ordinal];
            bool sourceNeedsS32 =
                (readAddressShape.Ordinal == shape.Ordinal &&
                    (readAddressShape.HasOffset || readAddressShape.Mask != target.ElementCount - 1)) ||
                (writeAddressShape.Ordinal == shape.Ordinal &&
                    (writeAddressShape.HasOffset || writeAddressShape.Mask != target.ElementCount - 1));
            if (!shape.HasOffset && shape.Mask == target.ElementCount - 1 && !sourceNeedsS32) return port;
            string addressSource = port;
            if (shape.InnerMask is int innerMask)
            {
                string innerConstant = Fresh(role + "_inner_mask_constant");
                string innerAddress = Fresh(role + "_inner_masked_address");
                nodes.Add(new HwConstantNode(innerConstant, new(32, HwSignedness.Signed),
                    Convert.ToString(innerMask, 2).PadLeft(32, '0'), origin));
                nodes.Add(new HwOperationNode(innerAddress, "and", [addressSource, innerConstant],
                    new(32, HwSignedness.Signed), Origin: origin));
                addressSource = innerAddress;
            }
            if (shape.HasOffset)
            {
                string offsetId = Fresh(role + "_offset_constant");
                string addId = Fresh(role + "_offset_address");
                nodes.Add(new HwConstantNode(offsetId, new(32, HwSignedness.Signed),
                    Convert.ToString((uint)shape.OffsetBits, 2).PadLeft(32, '0'), origin));
                nodes.Add(new HwOperationNode(addId, "add", [addressSource, offsetId],
                    new(32, HwSignedness.Signed), HwOverflowMode.Wrap, HwFaultSemantics.None, origin));
                addressSource = addId;
            }
            string constantId = Fresh(role + "_mask_constant");
            string operationId = Fresh(role + "_masked_address");
            nodes.Add(new HwConstantNode(constantId, new(32, HwSignedness.Signed),
                Convert.ToString(shape.Mask, 2).PadLeft(32, '0'), origin));
            nodes.Add(new HwOperationNode(operationId, "and", [addressSource, constantId],
                new(32, HwSignedness.Signed), Origin: origin));
            return operationId;
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            string readAddress = Address(readAddressShape, "ram_read");
            string writeAddress = Address(writeAddressShape, "ram_write");
            HwMemoryContract memoryContract = new HwMemoryContract(target.ElementCount, target.ElementType.Width,
                1, 1, 1, target.ReadDuringWrite, clockPort, false);
            HwRam1R1WNode ram = new HwRam1R1WNode(Fresh("ram_state"), memoryContract, clockPort,
                readAddress, orderedInputPorts[readEnable], writeAddress, orderedInputPorts[writeData],
                orderedInputPorts[writeEnable], target.InitialElements.Select(value => (byte)value).ToImmutableArray(), origin);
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

