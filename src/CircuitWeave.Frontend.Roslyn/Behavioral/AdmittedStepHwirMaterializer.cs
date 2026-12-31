using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.IndependentLadder;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static class AdmittedStepHwirMaterializer
{
    /// <summary>One normal Step against a frozen external-memory boundary, with registered commands.</summary>
    internal static HwDesign MaterializeBus(BoundedRoslynHardwareFrontend.AdmittedStepStage stage,
        ScheduledStepCandidate scheduled, HwToolchainIdentity toolchain, HwSourceOrigin origin,
        CancellationToken token, CpuWindowPlan? window = null,
        IReadOnlyList<IReadOnlyList<byte>>? versionedReads = null, bool liveStep = false)
    {
        token.ThrowIfCancellationRequested();
        var plan = scheduled.Schedule;
        var effects = stage.Projection.Effects;
        var memory = plan.Problem.MemoryPorts.Single();
        if (scheduled.AttemptId != stage.AttemptId || !ReferenceEquals(stage.Retirement, scheduled.Retirement) ||
            stage.Projection.ElementCount != 65_536 || plan.RetirementCycle is < 1 or > 254 ||
            plan.Problem.BirIntent?.TypedBodyDigest != stage.CanonicalBirSha256 ||
            effects is not [{ OutputVersion: null }, { OutputVersion: null }, { OutputVersion: null },
                { OutputVersion: not null }] || effects.Any(effect => effect.InputVersion != effects[0].InputVersion) ||
            effects[3].OutputVersion == effects[3].InputVersion)
            throw new InvalidDataException("Step bus requires one image, three version-preserving reads and one new version.");

        var slots = plan.Certificate.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
        var addressUnit = slots["sta.form-address"];
        var pcUnit = slots["step.next-pc"];
        var addressProfile = plan.Problem.Operations.Single(op => op.Id == addressUnit.OperationId);
        var pcProfile = plan.Problem.Operations.Single(op => op.Id == pcUnit.OperationId);
        int addressLatency = addressProfile.ResultLatencyCycles ?? 0;
        int pcLatency = pcProfile.ResultLatencyCycles ?? 0;
        bool commonPool = addressUnit.ResourceId == pcUnit.ResourceId;
        bool share = commonPool && pcUnit.ResourceInstance == 0;
        bool overlappedPc = plan.IsNextPcOverlapped();
        bool hasCma = window?.Frames.Any(frame => frame.IsCma()) == true;
        ScheduleOperationProfile? cmaComplement = window?.CmaComplement;
        int cmaLatency = cmaComplement?.ResultLatencyCycles ?? 0;
        int cmaRetirement = hasCma
            ? CpuWindowSchedule.CmaRetirementCycle(plan, cmaComplement ??
                throw new InvalidDataException("CMA frame has no explicit complement reservation."))
            : 0;
        if (hasCma && (cmaComplement is not
                { Id: "cma.complement", ResultLatencyCycles: 1 or 2,
                    ResourceModelKnown: true, ResourceOccupancyCycles: >= 1 and <= 32,
                    CombinationalDelayPicoseconds: >= 0, RequiredResourceId: { } cmaResource } ||
                cmaComplement.ResourceOccupancyCycles < cmaLatency ||
                cmaComplement.CombinationalDelayPicoseconds > plan.Problem.ClockPeriodPicoseconds ||
                cmaResource == memory.ResourceId || cmaResource == addressUnit.ResourceId ||
                cmaResource == pcUnit.ResourceId || cmaResource == window?.OperandAddress?.RequiredResourceId ||
                plan.Problem.Resources.SingleOrDefault(resource => resource.Id == cmaResource) is not { Capacity: 1 } ||
                plan.Certificate.Assignments.Any(assignment => assignment.ResourceId == cmaResource)))
            throw new InvalidDataException("CMA requires a distinct bounded complement functional unit.");
        if (overlappedPc && (window is null || !commonPool || share || pcUnit.ResourceInstance != 1))
            throw new InvalidDataException("Overlapped next-PC requires a window and two lanes in one pool.");
        if (commonPool && window is null || addressUnit.ResourceInstance != 0 ||
            pcUnit.ResourceInstance is not (0 or 1) || !commonPool && pcUnit.ResourceInstance != 0 ||
            plan.Problem.Operations.Any(op =>
                (op.Id is "sta.form-address" or "step.next-pc") &&
                (op.ResourceOccupancyCycles is < 1 or > 32 ||
                    window is null && op.ResourceOccupancyCycles != 1)))
            throw new InvalidDataException("The selected CPU controller cannot honor the address or PC reservation.");
        if (addressLatency is not (1 or 2) || addressLatency > addressProfile.ResourceOccupancyCycles ||
            pcLatency is not (1 or 2) || pcLatency > pcProfile.ResourceOccupancyCycles ||
            window is null && (addressLatency != 1 || pcLatency != 1))
            throw new InvalidDataException("The selected CPU controller cannot honor the address or PC completion.");

        const string clock = "clk";
        string moduleId = liveStep ? "cw_live_sta_nop_step" : window is null ? "cw_admitted_step" : "cw_cpu_window";
        var bit = new HwBitVectorType(1);
        var octet = new HwBitVectorType(8);
        var word = new HwBitVectorType(16);
        var wide = new HwBitVectorType(32);
        var reset = new HwResetContract("reset", HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "");
        List<HwPortContract> ports =
        [
            new(clock, HwPortDirection.Input, bit, HwSignalKind.Clock),
            new(reset.Signal, HwPortDirection.Input, bit, HwSignalKind.Reset),
            new("enable", HwPortDirection.Input, bit),
            new("start", HwPortDirection.Input, bit),
            new("response_valid", HwPortDirection.Input, bit),
            new("read_data", HwPortDirection.Input, octet)
        ];
        List<HwNode> nodes = [];
        string Add(HwNode node)
        {
            nodes.Add(node);
            return node.Id;
        }
        static string Bits(int value, int width) => Convert.ToString(value, 2).PadLeft(width, '0');
        string Constant(int value, HwBitVectorType type) =>
            Add(new HwConstantNode($"cw_const_{type.Width}_{value}_{nodes.Count}", type, Bits(value, type.Width)));
        string Op(string opcode, HwBitVectorType type, params string[] operands) =>
            Add(new HwOperationNode("cw_op_" + nodes.Count, opcode, operands, type));
        string Select(string condition, string yes, string no, HwBitVectorType type) =>
            Add(new HwMuxNode("cw_sel_" + nodes.Count, condition, yes, no, type));
        void Drive(string name, HwBitVectorType type, string next, int initial = 0)
        {
            string id = "cw_q_" + name;
            ports.Add(new(name, HwPortDirection.Output, type, ClockDomain: clock));
            Add(new HwRegisterNode(id, type, clock, next, "enable", reset with { Value = Bits(initial, type.Width) },
                EnablePolicy: HwRegisterEnablePolicy.ResetDominatesHold));
            Add(new HwOutputDriveNode("cw_drive_" + name, name, id));
        }

        string zeroByte = Constant(0, octet);
        string At(int phase) => Op("eq", bit, "cw_q_phase", Constant(phase, octet));
        string And(string x, string y) => Op("and", bit, x, y);
        string Or(string x, string y) => Op("or", bit, x, y);
        string Not(string x) => Op("not", bit, x);
        // A registered command for slot c is launched by the preceding enabled edge.
        // Slot zero follows acceptance of start. Only enable can stall the entire bus.
        // A start consumes one complete admitted image. Subsequent fetches belong to the same transaction.
        string uncommitted = Op("eq", bit, "cw_q_cycles", zeroByte);
        string launch = And(And(At(0), "start"), And(uncommitted, Not("cw_q_fault")));
        int cooldown = 0;
        if (liveStep)
        {
            // Software may start again after every physical resource has drained.
            cooldown = Math.Max(plan.Problem.Resources.Max(r => r.IssueIntervalCycles),
                Math.Max(plan.Problem.Operations.Max(op => op.ResourceOccupancyCycles),
                    window?.OperandAddress?.ResourceOccupancyCycles ?? 0));
            if (window is null || hasCma || overlappedPc || window.UsesEarlyOperandAddress() ||
                cooldown is < 1 or > 255)
                throw new InvalidDataException("Live Step requires a serial, non-speculative reservation.");
            string empty = Op("eq", bit, "cw_q_gap", zeroByte);
            launch = And(And(And(At(0), empty), "start"), Not("cw_q_fault"));
        }
        int Slot(int ordinal) => slots[effects[ordinal].OperationId].StartCycle;
        int Response(int ordinal) => Slot(ordinal) + memory.ReadLatencyCycles + 1;
        string fetch = At(Response(0));
        string IsStorePath(string condition) => window is null ? condition :
            And(condition, Op("eq", bit, "cw_q_opcode", Constant(0x32, octet)));
        string low = IsStorePath(At(Response(1))), high = IsStorePath(At(Response(2)));
        string readDue = Or(fetch, Or(low, high));
        string invalid = Op("xor", bit, readDue, "response_valid");
        if (liveStep)
        {
            string supported = Or(Op("eq", bit, "read_data", zeroByte),
                Op("eq", bit, "read_data", Constant(0x32, octet)));
            invalid = Or(invalid, And(fetch, Not(supported)));
        }
        else
        {
            // Only the source-bound lowering supplies response guards. The comparison
            // trace never drives the bus, the data path or the opcode decoder.
            if (window is not null && versionedReads?.Count != window.Frames.Length)
                throw new InvalidDataException("A read set is required for every committed memory version.");
            string ExpectedByte(int operand)
            {
                if (window is null) return Constant(stage.Retirement.Reads[operand].Value, octet);
                string value = zeroByte;
                for (int index = window.Frames.Length - 1; index >= 0; index--)
                {
                    var reads = versionedReads![index];
                    if (operand >= reads.Count) continue;
                    string current = Op("eq", bit, "cw_q_ordinal", Constant(index, octet));
                    value = Select(current, Constant(reads[operand], octet), value, octet);
                }
                return value;
            }
            string[] due = [fetch, low, high];
            for (int i = 0; i < due.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                string equal = Op("eq", bit, "read_data", ExpectedByte(i));
                invalid = Or(invalid, And(due[i], Not(equal)));
            }
        }
        if (hasCma)
        {
            string opcodeIsSta = Op("eq", bit, "read_data", Constant(0x32, octet));
            string opcodeIsNop = Op("eq", bit, "read_data", zeroByte);
            string opcodeIsCma = Op("eq", bit, "read_data", Constant(0x2F, octet));
            string supportedOpcode = Or(opcodeIsSta, Or(opcodeIsNop, opcodeIsCma));
            invalid = Or(invalid, And(fetch, Not(supportedOpcode)));
        }
        // Never squash a write which the external memory has already accepted.
        // The last response is checked before the registered write request can rise.
        string checkResponse = And(window is null ? uncommitted : Not(At(0)),
            Op("lt_unsigned", bit, "cw_q_phase", Constant(Slot(3) + 1, octet)));
        string fault = Or("cw_q_fault", And(checkResponse, invalid));
        string valid = Not(fault);
        string done = At(plan.RetirementCycle + 1);
        // PC and opcode are already registered and stable from issue until
        // retirement. Capture the combinational result on the certified edge.
        string pcSlot = At(pcUnit.StartCycle + pcLatency);
        string delta = Constant(3, word);
        string duration = Constant(stage.Retirement.Cycles, octet);
        string? restart = null;
        string? ordinal = null;
        string? cmaCapture = null;
        if (window is not null)
        {
            int nopRetire = CpuWindowSchedule.NopRetirementCycle(plan);
            Drive("opcode", octet, Select(And(valid, fetch), "read_data", "cw_q_opcode", octet));
            string nop = Op("eq", bit, "cw_q_opcode", zeroByte);
            done = Select(nop, At(nopRetire + 1), done, bit);
            if (hasCma)
            {
                string cma = Op("eq", bit, "cw_q_opcode", Constant(0x2F, octet));
                done = Select(cma, At(cmaRetirement + 1), done, bit);
                cmaCapture = And(valid, And(cma, At(cmaRetirement)));
                pcSlot = Select(cma, cmaCapture, pcSlot, bit);
            }
            pcSlot = Select(nop, At(nopRetire), pcSlot, bit);
            delta = Select(nop, Constant(1, word), delta, word);
            if (hasCma)
                delta = Select(Op("eq", bit, "cw_q_opcode", Constant(0x2F, octet)), Constant(1, word), delta, word);
            duration = Select(nop, Constant(4, octet), duration, octet);
            if (hasCma)
                duration = Select(Op("eq", bit, "cw_q_opcode", Constant(0x2F, octet)), Constant(4, octet), duration, octet);
            ordinal = Op("add", octet, "cw_q_ordinal", Constant(1, octet));
        }
        if (overlappedPc) pcSlot = And(valid, pcSlot);
        string retire = And(valid, done);
        if (window is not null)
        {
            Drive("ordinal", octet, Select(retire, ordinal!, "cw_q_ordinal", octet));
            // A completed store may still own the memory issue slot. The PC unit
            // reservation may likewise extend past the architectural retirement edge.
            if (liveStep)
            {
                string empty = Op("eq", bit, "cw_q_gap", zeroByte);
                string countdown = Select(empty, zeroByte, Op("sub", octet, "cw_q_gap", Constant(1, octet)), octet);
                Drive("gap", octet, Select(retire, Constant(cooldown, octet), countdown, octet));
            }
            else
            {
                var gaps = window.CertifyDispatch(token).Gaps;
                string hold = zeroByte;
                for (int i = 0; i < gaps.Length; i++)
                    if (gaps[i] != 0)
                        hold = Select(Op("eq", bit, "cw_q_ordinal", Constant(i, octet)),
                            Constant(gaps[i], octet), hold, octet);
                string empty = Op("eq", bit, "cw_q_gap", zeroByte);
                string lastHold = Op("eq", bit, "cw_q_gap", Constant(1, octet));
                string countdown = Select(empty, zeroByte, Op("sub", octet, "cw_q_gap", Constant(1, octet)), octet);
                Drive("gap", octet, Select(retire, hold, countdown, octet));
                string more = Op("lt_unsigned", bit, ordinal!, Constant(window.Frames.Length, octet));
                string immediate = And(And(retire, more), Op("eq", bit, hold, zeroByte));
                restart = And(valid, Or(immediate, lastHold));
            }
        }
        string increment = Op("add", octet, "cw_q_phase", Constant(1, octet));
        string advance = Or(launch, Not(At(0)));
        string nextPhase = Select(And(And(valid, advance), Not(retire)), increment, zeroByte, octet);
        Drive("phase", octet, restart is null ? nextPhase : Select(restart, Constant(1, octet), nextPhase, octet));
        Drive("fault", bit, fault);
        Drive("low", octet, Select(And(valid, low), "read_data", "cw_q_low", octet));
        Drive("high", octet, Select(And(valid, high), "read_data", "cw_q_high", octet));

        // The admitted mapping proves byte -> int promotions, shift by eight, OR and unchecked truncation.
        string high32 = Op("zext", wide, "cw_q_high");
        string shifted = Op("shl32_mask5", wide, high32, Constant(8, wide));
        string captureAddress = IsStorePath(At(addressUnit.StartCycle + addressLatency));
        string address, pcResult;
        if (commonPool)
        {
            // Low occupies bits 0..7 and high occupies 8..15. No carry can be
            // generated, so unsigned addition preserves the source OR after truncation.
            string left = Op("zext", word, "cw_q_low");
            string right = Op("trunc", word, shifted);
            if (share)
            {
                // The operand bytes are registered before issue and held through
                // capture. Both enabled slots select the same address operands.
                string useAddress = addressLatency == 1 ? captureAddress :
                    Or(IsStorePath(At(addressUnit.StartCycle + 1)), captureAddress);
                string lhs = Select(useAddress, left, "cw_q_pc", word);
                string rhs = Select(useAddress, right, delta, word);
                address = pcResult = Op("add", word, lhs, rhs);
            }
            else
            {
                address = Op("add", word, left, right);
                pcResult = Op("add", word, "cw_q_pc", delta);
            }
        }
        else
        {
            string low32 = Op("zext", wide, "cw_q_low");
            address = Op("trunc", word, Op("or", wide, low32, shifted));
            pcResult = Op("add", word, "cw_q_pc", delta);
        }
        string store = IsStorePath(At(Slot(3)));
        string readLow = IsStorePath(At(Slot(1))), readHigh = IsStorePath(At(Slot(2)));
        string request = Or(launch, Or(readLow, Or(readHigh, store)));
        if (restart is not null) request = Or(request, restart);
        Drive("request", bit, And(valid, request));
        Drive("write", bit, And(valid, store));
        Drive("write_data", octet, hasCma || liveStep ? "cw_q_accumulator" : Constant(stage.Accumulator, octet), stage.Accumulator);
        // Load the registered store address on the form-address completion edge.
        // For a later store slot the address register holds its previous value.
        string busAddress = Select(captureAddress, address, "cw_q_address", word);
        if (window?.OperandAddress is { } operand)
        {
            // A separate ADD16 is reserved for the two PC-relative operand reads.
            // Unsigned word addition wraps exactly as the source ushort conversion.
            if (operand.Id != "sta.operand-address" || operand.ResultLatencyCycles is not (1 or 2) ||
                operand.ResourceOccupancyCycles < operand.ResultLatencyCycles ||
                operand.ResourceOccupancyCycles is < 1 or > 32 || !operand.ResourceModelKnown ||
                operand.RequiredResourceId is null || operand.RequiredResourceId == memory.ResourceId ||
                operand.RequiredResourceId == addressUnit.ResourceId || operand.RequiredResourceId == pcUnit.ResourceId ||
                plan.Problem.Resources.SingleOrDefault(r => r.Id == operand.RequiredResourceId) is not { Capacity: 1 })
                throw new InvalidDataException("Operand address requires a distinct ADD16 with a bounded result latency.");
            // The high offset is the default. Keep the low offset selected across
            // its entire reservation and publish either address only at capture.
            bool earlyOperand = window.UsesEarlyOperandAddress();
            if (earlyOperand && operand.ResultLatencyCycles != 2)
                throw new InvalidDataException("Early operand address requires a two-cycle result.");
            string lowOffset = operand.ResultLatencyCycles == 2
                ? Or(earlyOperand ? At(Slot(1) - 1) : IsStorePath(At(Slot(1) - 1)),
                    earlyOperand ? At(Slot(1)) : readLow)
                : readLow;
            string offset = Select(lowOffset, Constant(1, word), Constant(2, word), word);
            string operandAddress = Op("add", word, "cw_q_pc", offset);
            busAddress = Select(Or(readLow, readHigh), operandAddress, busAddress, word);
        }
        else
        {
            string OperandAddress(int offset) => window is null
                ? Constant(stage.Retirement.Reads[offset].Address, word)
                : Op("add", word, "cw_q_pc", Constant(offset, word));
            busAddress = Select(readHigh, OperandAddress(2), busAddress, word);
            busAddress = Select(readLow, OperandAddress(1), busAddress, word);
        }
        if (restart is not null) busAddress = Select(restart, "cw_q_next_pc", busAddress, word);
        Drive("address", word, Select(launch, "cw_q_pc", busAddress, word));

        // A shared instance may be unavailable across the store. The dedicated
        // overlap writes a temporary result on the accepted store edge.
        if (pcUnit.StartCycle + pcLatency != plan.RetirementCycle ||
            (overlappedPc ? pcUnit.StartCycle + pcLatency - 1 != Slot(3) || pcUnit.StartCycle > Slot(3) :
                pcUnit.StartCycle < Slot(3) + 1 || !share && pcUnit.StartCycle != Slot(3) + 1))
            throw new InvalidDataException("The selected PC reservation is outside the Step bus profile.");
        Drive("pc", word, Select(retire, "cw_q_next_pc", "cw_q_pc", word), stage.ProgramCounter);
        Drive("next_pc", word, Select(pcSlot, pcResult, "cw_q_next_pc", word));
        Drive("cycles", octet, Select(retire, duration, "cw_q_cycles", octet));
        Drive("retired", bit, retire);
        if (hasCma)
        {
            string accumulatorWide = Op("zext", wide, "cw_q_accumulator");
            string complementedWide = Add(new HwOperationNode("cw_op_cma_complement", "not", [accumulatorWide], wide));
            string complemented = Op("trunc", octet, complementedWide);
            string cma = Op("eq", bit, "cw_q_opcode", Constant(0x2F, octet));
            Drive("next_accumulator", octet,
                Select(cmaCapture!, complemented, "cw_q_next_accumulator", octet), stage.Accumulator);
            Drive("accumulator", octet,
                Select(And(retire, cma), "cw_q_next_accumulator", "cw_q_accumulator", octet), stage.Accumulator);
        }
        if (liveStep)
            Drive("accumulator", octet, "cw_q_accumulator", stage.Accumulator);
        string semanticId = liveStep ? window!.SemanticId + "_live_sta_nop_v1" :
            window?.SemanticId ?? "cw_step_" + plan.Certificate.ProblemDigest;
        var contract = new HwHardwareContract(semanticId, HwModuleKind.Clocked,
            ports, new(1, 1, clock), reset);
        var module = new HwModule(moduleId, moduleId, ports, nodes, [], contract, origin,
            ClockDomains: [new(clock, HwClockEdge.Rising, reset.Signal)]);
        return new("hwir/v0.1", moduleId, [module],
            toolchain with { HardwareLanguageProfile = HwClockedProfiles.PerRegisterReset }, []);
    }

    internal static BehavioralFunctionHwirMaterializationResult Materialize(
        BoundedRoslynHardwareFrontend.AdmittedStepStage stage,
        BehavioralFunctionHwirMaterializationOptions options,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(options);
        token.ThrowIfCancellationRequested();

        if (stage.Projection.Effects.Length != 4 || stage.Retirement.Reads.Length != 3 ||
            stage.Retirement.NextMemory.Length != 65_536 ||
            string.IsNullOrEmpty(stage.ImageSha256) ||
            stage.Projection.Effects[0].OperationId != "step.fetch-opcode" ||
            stage.Projection.Effects[1].OperationId != "sta.read-low" ||
            stage.Projection.Effects[2].OperationId != "sta.read-high" ||
            stage.Projection.Effects[3].OperationId != "sta.write-accumulator")
            return BehavioralFunctionHwirMaterializationResult.Refuse(
                "Admitted Step memory effects or immutable retirement do not match the bounded STA contract.");

        if (stage.CanonicalBirSha256.Length != 64 || stage.SourceSha256.Length != 64 ||
            string.IsNullOrWhiteSpace(options.ModuleId) || string.IsNullOrWhiteSpace(options.ModuleName) ||
            string.IsNullOrWhiteSpace(options.SemanticId) || options.Toolchain is null || options.SourceOrigin is null)
            return BehavioralFunctionHwirMaterializationResult.Refuse(
                "Admitted Step materialization requires pinned artifact and target identity inputs.");

        // A scalar result cannot preserve the admitted memory effects and artifact pins.
        // Refuse even if a malformed boundary has empty operation collections.
        return BehavioralFunctionHwirMaterializationResult.Refuse(
            "Effectful Step HWIR materialization requires a memory and state transition capability.");
    }
}
