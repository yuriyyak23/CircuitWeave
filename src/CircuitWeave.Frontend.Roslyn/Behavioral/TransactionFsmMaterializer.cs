using System.Numerics;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static class TransactionFsmMaterializer
{
    internal static HwDesign Build(TransactionFsmBir bir, IMethodSymbol method,
        string moduleName, string semanticId, string clock, string output,
        HwToolchainIdentity toolchain, HwSourceOrigin origin, CancellationToken token)
    {
        const string resetSignal = "reset", enable = "enable";
        var bit = new HwBitVectorType(1);
        var octet = new HwBitVectorType(8);
        var int32 = new HwBitVectorType(32, HwSignedness.Signed);
        var reset = new HwResetContract(resetSignal, HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "");
        if (bir.Regions.Length is < 1 or > 4 || bir.Blocks.Length is < 2 or > 32 ||
            bir.Regions.Any(r => r.InitialBytes.Length is < 2 or > 16))
            throw new InvalidDataException("Transaction FSM exceeds its memory or CFG budget.");
        var banks = bir.Regions.OrderBy(r => r.Parameter.Ordinal)
            .Select(region => new MemoryBank(region, bir.Regions.Length == 1)).ToArray();
        var memoryParameters = new HashSet<IParameterSymbol>(
            banks.Select(bank => bank.Region.Parameter), SymbolEqualityComparer.Default);
        var parameters = method.Parameters.Where(p => !memoryParameters.Contains(p)).ToArray();
        var ports = new List<HwPortContract>
        {
            new(clock, HwPortDirection.Input, bit, HwSignalKind.Clock),
            new(resetSignal, HwPortDirection.Input, bit, HwSignalKind.Reset),
            new(enable, HwPortDirection.Input, bit),
            new(output, HwPortDirection.Output, octet, ClockDomain: clock),
            new(HwClockedProfiles.ValidOutput, HwPortDirection.Output, bit, ClockDomain: clock)
        };
        ports.AddRange(parameters.Select(p => new HwPortContract(p.Name, HwPortDirection.Input, Type(Scalar(p.Type)))));
        var reserved = ports.Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        if (reserved.Count != ports.Count || reserved.Any(p => p.StartsWith("cw_", StringComparison.Ordinal)))
            throw new InvalidDataException("Transaction FSM ports overlap control or reserved signal names.");
        var nodes = new List<HwNode>();
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        var types = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        var meanings = new Dictionary<string, BehavioralHwirOperationMeaning>(StringComparer.Ordinal);
        var options = new BehavioralFunctionHwirMaterializationOptions(moduleName, moduleName, semanticId,
            [], [], new(0, 1), HwOverflowMode.Wrap, HwFaultSemantics.None, meanings, origin, toolchain, []);
        int nextId = 0;
        string Fresh()
        {
            if (nodes.Count >= 3500) throw new InvalidDataException("Transaction FSM exceeds its HWIR node budget.");
            string id = $"cw_v_{nextId++}";
            reserved.Add(id);
            return id;
        }
        string Value(string signal, BehavioralScalarType type)
        {
            values.TryAdd(signal, signal);
            types.TryAdd(signal, type);
            return signal;
        }
        string Const(int value, HwBitVectorType type)
        {
            string id = Fresh();
            nodes.Add(new HwConstantNode(id, type, Bits(value, type.Width)));
            return id;
        }
        string Op(string opcode, HwBitVectorType type, params string[] operands)
        {
            string id = Fresh();
            nodes.Add(new HwOperationNode(id, opcode, operands, type));
            return id;
        }
        string Mux(string condition, string yes, string no, HwBitVectorType type)
        {
            if (yes == no) return yes;
            string id = Fresh();
            nodes.Add(new HwMuxNode(id, condition, yes, no, type));
            return id;
        }
        void Register(string id, HwBitVectorType type, string next, string bits) =>
            nodes.Add(new HwRegisterNode(id, type, clock, next, enable, reset with { Value = bits },
                EnablePolicy: HwRegisterEnablePolicy.ResetDominatesHold));
        static string Bits(int v, int width) => Convert.ToString((long)v, 2).PadLeft(width, '0');
        static string Pc(int n) => $"cw_pc_{n}";
        string zero = Const(0, bit), one = Const(1, bit);
        var slots = bir.Blocks.Select((b, i) => (b.Ordinal, Phase: i + 1))
            .ToDictionary(entry => entry.Ordinal, entry => entry.Phase);
        var edges = Enumerable.Range(0, slots.Count + 1).Select(_ => new List<string>()).ToArray();
        void Edge(int from, int to, string predicate)
        {
            string id = $"cw_edge_{from}_{to}";
            nodes.Add(new HwMuxNode(id, Pc(from), predicate, zero, bit));
            edges[to].Add(id);
        }
        Edge(0, slots[bir.Entry], one);
        var arguments = new Dictionary<IParameterSymbol, string>(SymbolEqualityComparer.Default);
        foreach (var parameter in parameters)
        {
            var type = Scalar(parameter.Type);
            string id = $"cw_arg_{parameter.Ordinal}";
            Register(id, Type(type), Mux(Pc(0), parameter.Name, id, Type(type)), Bits(0, type.Width));
            arguments.Add(parameter, Value(id, type));
        }
        var localRegisters = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
        string Local(ILocalSymbol local)
        {
            if (!localRegisters.TryGetValue(local, out var id))
                localRegisters.Add(local, id = Value($"cw_local_{localRegisters.Count}", Scalar(local.Type)));
            return id;
        }
        var localNext = new Dictionary<ILocalSymbol, string>(SymbolEqualityComparer.Default);
        string? resultNext = null;
        string[] addresses = Enumerable.Range(0, banks.Max(bank => bank.Registers.Length))
            .Select(i => Const(i, int32)).ToArray();

        foreach (var block in bir.Blocks)
        {
            token.ThrowIfCancellationRequested();
            int phase = slots[block.Ordinal];
            var locals = new Dictionary<ILocalSymbol, string>(localRegisters, SymbolEqualityComparer.Default);
            foreach (var op in block.Operations.Concat(block.BranchValue is { } branch ? [branch] : Array.Empty<IOperation>()))
                foreach (var child in op.DescendantsAndSelf())
                    if (child is ILocalReferenceOperation reference && !locals.ContainsKey(reference.Local))
                        locals.Add(reference.Local, Local(reference.Local));

            var assigned = new HashSet<ILocalSymbol>(SymbolEqualityComparer.Default);
            var captures = new Dictionary<CaptureId, (string Value, BehavioralScalarType Type)>();
            var memories = new Dictionary<IParameterSymbol, BlockMemory>(SymbolEqualityComparer.Default);
            foreach (var bank in banks)
                memories.Add(bank.Region.Parameter, new BlockMemory(bank, block.Ordinal, bir.Entry));

            BlockMemory Memory(IArrayElementReferenceOperation element) =>
                element.ArrayReference is IParameterReferenceOperation p && memories.TryGetValue(p.Parameter, out var bound)
                    ? bound : throw new InvalidDataException("Array access has no exact transaction memory binding.");

            string Emit(BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
                IOperation operation, BigInteger? constant, int? ordinal, BehavioralConversionKind? conversion)
            {
                if (opcode == BehavioralOpcode.Argument)
                    throw new InvalidDataException("Transaction expression refers to an uncaptured argument.");
                string id = Fresh();
                meanings.Add(id, new(HwOverflowMode.Wrap, HwFaultSemantics.None));
                BehavioralFunctionHwirMaterializer.EmitInstruction(new(id, opcode, operands, type,
                    constant, new(origin.Path, operation.Syntax.SpanStart, operation.Syntax.Span.Length), ordinal,
                    conversion), options, nodes, values, types, reserved);
                return id;
            }

            BehavioralScalarExpressionLowerer? lowerer = null;
            string Lower(IOperation op) => lowerer!.Lower(op);
            string Address(IArrayElementReferenceOperation e)
            {
                if (e.Indices is not [var index] || index.Type?.SpecialType != SpecialType.System_Int32)
                    throw new InvalidDataException("Transaction memory requires one int index.");
                return values[Lower(index)];
            }
            string Read(IArrayElementReferenceOperation e)
            {
                var memory = Memory(e);
                string address = Address(e);
                memory.Consume(e, HwMemoryAccessKind.Read);
                string result = memory.Image[0];
                for (int i = 1; i < memory.Image.Length; i++)
                    result = Mux(Op("eq", bit, address, addresses[i]), memory.Image[i], result, octet);
                return Value(result, Scalar(e.Type));
            }

            lowerer = new(Emit, locals, arguments, token, captures, loadMemory: Read);
            void Assign(ILocalSymbol local, string value)
            {
                Local(local);
                if (types[value] != Scalar(local.Type))
                    throw new InvalidDataException("Local assignment changes type.");
                locals[local] = value;
                assigned.Add(local);
            }
            void Statement(IOperation operation)
            {
                token.ThrowIfCancellationRequested();
                switch (operation)
                {
                    case IExpressionStatementOperation statement:
                        Statement(statement.Operation);
                        break;
                    case ISimpleAssignmentOperation { IsRef: false, Target: ILocalReferenceOperation local } assignment:
                        Assign(local.Local, Lower(assignment.Value));
                        break;
                    case ISimpleAssignmentOperation { IsRef: false, Target: IArrayElementReferenceOperation array } store:
                    {
                        var memory = Memory(array);
                        string address = Address(array);
                        string value = values[Lower(store.Value)];
                        memory.Consume(array, HwMemoryAccessKind.Write);
                        for (int i = 0; i < memory.Image.Length; i++)
                            memory.Image[i] = Mux(Op("eq", bit, address, addresses[i]), value, memory.Image[i], octet);
                        break;
                    }
                    case IIncrementOrDecrementOperation { Kind: OperationKind.Increment, IsChecked: false,
                        OperatorMethod: null, Target: ILocalReferenceOperation target }
                        when target.Type?.SpecialType == SpecialType.System_Int32:
                        Assign(target.Local, Value(Op("add", int32, values[locals[target.Local]],
                            Const(1, int32)), Scalar(target.Type)));
                        break;
                    case IVariableDeclaratorOperation { Initializer.Value: { } initializer } declaration:
                        Assign(declaration.Symbol, Lower(initializer));
                        break;
                    case IVariableDeclarationGroupOperation or IVariableDeclarationOperation:
                        foreach (var child in operation.ChildOperations) Statement(child);
                        break;
                    case IFlowCaptureOperation capture:
                        captures.Add(capture.Id, (Lower(capture.Value), Scalar(capture.Value.Type)));
                        break;
                    default:
                        throw new InvalidDataException($"Unsupported transaction operation {operation.Kind}.");
                }
            }

            foreach (var operation in block.Operations) Statement(operation);
            if (block.IsReturn)
            {
                if (resultNext is not null || block.BranchValue is null)
                    throw new InvalidDataException("Transaction FSM requires exactly one value return.");
                resultNext = values[Lower(block.BranchValue)];
                Edge(phase, 0, one);
            }
            else if (block.OnTrue is int yes && block.OnFalse is int no && block.BranchValue is { } condition)
            {
                string predicate = values[Lower(condition)];
                Edge(phase, slots[yes], predicate);
                Edge(phase, slots[no], Op("not", bit, predicate));
            }
            else if (block.OnTrue is int next && block.OnFalse is null && block.BranchValue is null)
                Edge(phase, slots[next], one);
            else
                throw new InvalidDataException("Unsupported transaction terminator.");

            foreach (var bank in banks)
            {
                var memory = memories[bank.Region.Parameter];
                memory.Complete();
                // Only the executed branch updates the bank. A bypass carries
                // its register image through the join and loop-header phis.
                for (int i = 0; i < bank.Registers.Length; i++)
                    if (memory.Image[i] != bank.Registers[i])
                        bank.Next[i] = Mux(Pc(phase), memory.Image[i], bank.Next[i], octet);
            }
            foreach (var local in assigned.OrderBy(Local, StringComparer.Ordinal))
            {
                string id = Local(local);
                localNext[local] = Mux(Pc(phase), values[locals[local]],
                    localNext.GetValueOrDefault(local, id), Type(Scalar(local.Type)));
            }
        }

        if (resultNext is null || edges[0].Count != 1 || edges.Any(incoming => incoming.Count == 0))
            throw new InvalidDataException("Transaction FSM requires a connected CFG and one completion edge.");
        for (int phase = 0; phase < edges.Length; phase++)
        {
            string next = edges[phase].Aggregate((left, right) => Op("or", bit, left, right));
            Register(Pc(phase), bit, next, phase == 0 ? "1" : "0");
        }

        foreach (var (local, id) in localRegisters)
        {
            var type = Type(Scalar(local.Type));
            Register(id, type, localNext.GetValueOrDefault(local, id), Bits(0, type.Width));
        }
        foreach (var bank in banks)
            for (int i = 0; i < bank.Registers.Length; i++)
                Register(bank.Registers[i], octet, bank.Next[i], Bits(bank.Region.InitialBytes.Span[i], 8));
        Register("cw_done", bit, edges[0][0], "0");
        Register("cw_result", octet, Mux(edges[0][0], resultNext, "cw_result", octet), Bits(0, 8));
        nodes.Add(new HwOutputDriveNode("cw_return_drive", output, "cw_result"));
        nodes.Add(new HwOutputDriveNode("cw_valid_drive", HwClockedProfiles.ValidOutput, "cw_done"));
        var timing = new HwTimingContract(bir.MaximumEdges, bir.MaximumEdges, clock);
        var contract = new HwHardwareContract(semanticId, HwModuleKind.Clocked, ports.ToArray(), timing, reset);
        var module = new HwModule(moduleName, moduleName, contract.Ports, nodes.ToArray(), [], contract, origin,
            ClockDomains: [new(clock, HwClockEdge.Rising, resetSignal)]);
        return new("hwir/v0.1", moduleName, [module],
            toolchain with { HardwareLanguageProfile = HwClockedProfiles.TransactionFsm }, []);
    }

    private sealed class MemoryBank
    {
        internal TransactionMemoryRegion Region { get; }
        internal string[] Registers { get; }
        internal string[] Next { get; }

        internal MemoryBank(TransactionMemoryRegion region, bool single)
        {
            Region = region;
            string prefix = single ? "cw_mem_" : $"cw_mem_{region.Parameter.Ordinal}_";
            Registers = Enumerable.Range(0, region.InitialBytes.Length).Select(i => prefix + i).ToArray();
            Next = Registers.ToArray();
        }
    }

    private sealed class BlockMemory
    {
        private readonly IReadOnlyList<HwMemoryAccessV1> accessOrder;
        private readonly Dictionary<string, HwMemorySsaAccessV1> versions;
        private readonly string exitVersion;
        private string currentVersion;
        private int accessIndex;

        internal string[] Image { get; }

        internal BlockMemory(MemoryBank bank, int blockOrdinal, int entryOrdinal)
        {
            var report = bank.Region.Report;
            string blockId = $"b{blockOrdinal}";
            if (blockOrdinal == entryOrdinal && !report.Blocks.Any(block => block.Id == blockId))
                blockId = "entry";
            accessOrder = report.Blocks.Single(block => block.Id == blockId).Accesses;
            currentVersion = report.Analysis.EntryVersions[blockId];
            exitVersion = report.Analysis.ExitVersions[blockId];
            versions = report.Analysis.Accesses.Where(access => access.BlockId == blockId)
                .ToDictionary(access => access.AccessId, StringComparer.Ordinal);
            Image = bank.Registers.ToArray();
        }

        internal void Consume(IArrayElementReferenceOperation element, HwMemoryAccessKind kind)
        {
            string sourceSpan = "/" + element.Syntax.SpanStart.ToString(System.Globalization.CultureInfo.InvariantCulture);
            if (accessIndex >= accessOrder.Count || accessOrder[accessIndex] is not { } access ||
                access.Kind != kind || !access.Id.EndsWith(sourceSpan, StringComparison.Ordinal) ||
                !versions.TryGetValue(access.Id, out var version) || version.VersionBefore != currentVersion ||
                (kind == HwMemoryAccessKind.Read
                    ? version.ObservedVersion != currentVersion || version.VersionAfter != currentVersion
                    : version.ObservedVersion is not null || version.VersionAfter == currentVersion))
                throw new InvalidDataException("Executable memory access differs from its ordered Memory SSA binding.");
            currentVersion = version.VersionAfter;
            accessIndex++;
        }

        internal void Complete()
        {
            if (accessIndex != accessOrder.Count || currentVersion != exitVersion)
                throw new InvalidDataException("Executable block did not consume its exact Memory SSA version chain.");
        }
    }

    private static BehavioralScalarType Scalar(ITypeSymbol? type) =>
        RoslynBehavioralScalarBuilder.ScalarType(type) ??
            throw new InvalidDataException("Transaction FSM requires built-in scalar types.");

    private static HwBitVectorType Type(BehavioralScalarType type) =>
        new(type.Width, type.IsSigned ? HwSignedness.Signed : HwSignedness.Unsigned);
}
