using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>Checks the bounded CPU window's dedicated and shared arithmetic wiring.</summary>
public static class CpuWindowTopology
{
    private sealed record Expression(string Kind, HwBitVectorType Type, string Detail, int A = 0, int B = 0, int C = 0);

    /// <summary>Require the same controller with exactly the specified address and PC unit sharing.</summary>
    public static void RequireDistinct(HwValidatedDesign dedicated, HwValidatedDesign shared,
        CancellationToken token = default) => RequireDistinct(dedicated, shared, token, false);

    /// <summary>Also require the independently reserved shared operand-address ADD16 when selected.</summary>
    public static void RequireDistinct(HwValidatedDesign dedicated, HwValidatedDesign shared,
        CancellationToken token, bool sharedOperandAddress) =>
        RequireDistinct(dedicated, shared, token, sharedOperandAddress, null);

    /// <summary>Check the two scheduled selector phases when address assembly spans two cycles.</summary>
    public static void RequireDistinct(HwValidatedDesign dedicated, HwValidatedDesign shared,
        CancellationToken token, bool sharedOperandAddress, int? delayedAddressIssueCycle)
        => RequireDistinct(dedicated, shared, token, sharedOperandAddress, delayedAddressIssueCycle, null);

    /// <summary>Also check the two scheduled phases for a two-cycle operand-address adder.</summary>
    public static void RequireDistinct(HwValidatedDesign dedicated, HwValidatedDesign shared,
        CancellationToken token, bool sharedOperandAddress, int? delayedAddressIssueCycle,
        (int LowIssueCycle, int HighIssueCycle)? delayedOperandIssues)
        => RequireDistinct(dedicated, shared, token, sharedOperandAddress, delayedAddressIssueCycle, delayedOperandIssues, false);

    /// <summary>Check early operand issue independently of the fetched opcode, with gated captures.</summary>
    public static void RequireDistinct(HwValidatedDesign dedicated, HwValidatedDesign shared,
        CancellationToken token, bool sharedOperandAddress, int? delayedAddressIssueCycle,
        (int LowIssueCycle, int HighIssueCycle)? delayedOperandIssues, bool earlyOperandAddress)
        => RequireDistinct(dedicated, shared, token, sharedOperandAddress, delayedAddressIssueCycle,
            delayedOperandIssues, earlyOperandAddress, false);

    /// <summary>Check a dedicated PC result captured before architectural retirement.</summary>
    public static void RequireDistinct(HwValidatedDesign dedicated, HwValidatedDesign shared,
        CancellationToken token, bool sharedOperandAddress, int? delayedAddressIssueCycle,
        (int LowIssueCycle, int HighIssueCycle)? delayedOperandIssues, bool earlyOperandAddress, bool overlappedPc)
        => RequireDistinct(dedicated, shared, token, sharedOperandAddress, delayedAddressIssueCycle,
            delayedOperandIssues, earlyOperandAddress, overlappedPc, null);

    /// <summary>Also bind mixed-CMA capture and retirement to its scheduled complement profile.</summary>
    public static void RequireDistinct(HwValidatedDesign dedicated, HwValidatedDesign shared,
        CancellationToken token, bool sharedOperandAddress, int? delayedAddressIssueCycle,
        (int LowIssueCycle, int HighIssueCycle)? delayedOperandIssues, bool earlyOperandAddress, bool overlappedPc,
        int? cmaRetirementCycle)
    {
        ArgumentNullException.ThrowIfNull(dedicated);
        ArgumentNullException.ThrowIfNull(shared);
        token.ThrowIfCancellationRequested();
        if (earlyOperandAddress && (!sharedOperandAddress || delayedOperandIssues is null))
            Fail("Early operand address requires two scheduled issue and capture phases.");
        if (cmaRetirementCycle is < 0 or > 253)
            Fail("CMA retirement phase is outside the controller phase range.");
        HwModule a = Admit(dedicated, token), b = Admit(shared, token);
        if (a.Id != b.Id || a.Name != b.Name || a.Origin != b.Origin ||
            !a.Ports.OrderBy(p => p.Name, StringComparer.Ordinal).SequenceEqual(b.Ports.OrderBy(p => p.Name, StringComparer.Ordinal)) ||
            !(a.ClockDomains ?? []).SequenceEqual(b.ClockDomains ?? []) ||
            a.Contract! with { SemanticId = "", Ports = Array.Empty<HwPortContract>() } !=
                b.Contract! with { SemanticId = "", Ports = Array.Empty<HwPortContract>() } ||
            dedicated.Design.Toolchain != shared.Design.Toolchain || !dedicated.Design.Evidence.SequenceEqual(shared.Design.Evidence))
            Fail("Module identity, source, interface or clock contract differs.");

        // Intern expressions across both designs. IDs of generated combinational nodes are
        // intentionally excluded. Register names identify the same pre-edge storage.
        var expressions = new List<Expression> { null! };
        var ids = new Dictionary<Expression, int>();
        int Intern(Expression e)
        {
            if (ids.TryGetValue(e, out int id)) return id;
            id = expressions.Count;
            expressions.Add(e);
            ids.Add(e, id);
            return id;
        }
        var word = new HwBitVectorType(16);
        var bit = new HwBitVectorType(1);
        Graph ga = Build(a, Intern, token), gb = Build(b, Intern, token);
        int Leaf(string name, HwBitVectorType type) => Intern(new("register", type, name));
        var octet = new HwBitVectorType(8);
        int Opcode32() => Intern(new("op", bit, "eq", Leaf("cw_q_opcode", octet),
            Intern(new("const", octet, "00110010"))));
        int Phase(int phase)
        {
            int constant = Intern(new("const", octet, Convert.ToString(phase, 2).PadLeft(8, '0')));
            return Intern(new("op", bit, "eq", Leaf("cw_q_phase", octet), constant));
        }
        int AddressPhase(int phase) => Intern(new("op", bit, "and", Phase(phase), Opcode32()));
        int pc = Leaf("cw_q_pc", word), addressHold = Leaf("cw_q_address", word), pcHold = Leaf("cw_q_next_pc", word);
        bool Is(int id, string kind, HwBitVectorType type, string detail) => id > 0 &&
            expressions[id] is { } e && e.Kind == kind && e.Type == type && e.Detail == detail;
        bool IsMux(int id) => Is(id, "mux", word, "");
        bool IsAdd(int id) => Is(id, "op", word, "add");
        int Unique(IEnumerable<int> candidates, string name)
        {
            int[] found = candidates.Distinct().ToArray();
            if (found.Length != 1) Fail("Expected one " + name + ".");
            return found[0];
        }
        int addressMux = Unique(ga.Muxes.Where(id => IsMux(id) && expressions[id].C == addressHold &&
            IsAdd(expressions[id].B) && Is(expressions[expressions[id].B].A, "op", word, "zext") &&
            Is(expressions[expressions[id].B].B, "op", word, "trunc")).Select(id => id), "dedicated address selector");
        Expression am = expressions[addressMux];
        int sharedControl = am.A;
        if (delayedAddressIssueCycle is { } issueCycle)
        {
            if (issueCycle is < 0 or > 252) Fail("Delayed address issue cycle is outside the controller phase range.");
            if (am.A != AddressPhase(issueCycle + 2))
                Fail("Delayed address capture selector must use its scheduled phase and opcode 0x32.");
            sharedControl = Intern(new("op", bit, "or", AddressPhase(issueCycle + 1), am.A));
        }
        int addressAdd = am.B;
        Expression aa = expressions[addressAdd];
        int low16 = aa.A, shifted16 = aa.B;
        if (!Is(expressions[low16].A, "register", new HwBitVectorType(8), "cw_q_low") ||
            !Is(expressions[shifted16].A, "op", new HwBitVectorType(32), "shl32_mask5"))
            Fail("Dedicated address does not combine the registered low and shifted high bytes.");
        Expression shift = expressions[expressions[shifted16].A];
        if (!Is(shift.A, "op", new HwBitVectorType(32), "zext") ||
            !Is(expressions[shift.A].A, "register", new HwBitVectorType(8), "cw_q_high") ||
            !Is(shift.B, "const", new HwBitVectorType(32), "00000000000000000000000000001000"))
            Fail("Address shift differs from the admitted byte assembly.");
        int pcMux = Unique(ga.Muxes.Where(id => IsMux(id) && expressions[id].C == pcHold &&
            IsAdd(expressions[id].B) && expressions[expressions[id].B].A == pc), "dedicated PC selector");
        int pcAdd = expressions[pcMux].B;
        if (overlappedPc)
        {
            // Only the dedicated controller captures a speculative pure result.
            // Both the STA and NOP capture must be one edge before retirement.
            int capture = expressions[pcMux].A;
            int retire = ga.Roots["cw_q_retired"];
            int valid = Intern(new("op", bit, "not", ga.Roots["cw_q_fault"]));
            if (!Is(capture, "op", bit, "and") || expressions[capture].A != valid ||
                !Is(retire, "op", bit, "and") || expressions[retire].A != valid)
                Fail("Overlapped PC capture and retirement must both be fault gated.");
            int architecturalPc = ga.Roots["cw_q_pc"];
            if (!IsMux(architecturalPc) || expressions[architecturalPc].A != retire ||
                expressions[architecturalPc].B != pcHold || expressions[architecturalPc].C != pc)
                Fail("Architectural PC must change only at retirement.");
            int captureSelect = expressions[capture].B, retireSelect = expressions[retire].B;
            int nop = Intern(new("op", bit, "eq", Leaf("cw_q_opcode", octet),
                Intern(new("const", octet, "00000000"))));
            if (!Is(captureSelect, "mux", bit, "") || !Is(retireSelect, "mux", bit, "") ||
                expressions[captureSelect].A != nop || expressions[retireSelect].A != nop)
                Fail("Overlapped PC must retain separate NOP and STA phases.");
            int PhaseValue(int id)
            {
                if (!Is(id, "op", bit, "eq") || expressions[id].A != Leaf("cw_q_phase", octet) ||
                    expressions[expressions[id].B] is not { Kind: "const", Type: var type, Detail: var bits } ||
                    type != octet || bits.Length != 8 || bits.Any(c => c is not ('0' or '1')))
                    throw new InvalidDataException("CPU window topology: expected a PC phase comparison.");
                return Convert.ToInt32(bits, 2);
            }
            int nopCapture = PhaseValue(expressions[captureSelect].B);
            int staCapture = PhaseValue(expressions[captureSelect].C);
            if (staCapture <= 1 || nopCapture + 1 != PhaseValue(expressions[retireSelect].B) ||
                staCapture + 1 != PhaseValue(expressions[retireSelect].C) || nopCapture == staCapture)
                Fail("Overlapped PC capture must precede each retirement by one edge.");
            int write = Intern(new("op", bit, "and", valid, AddressPhase(staCapture - 1)));
            if (ga.Roots["cw_q_write"] != write)
                Fail("Overlapped STA PC capture must coincide with the accepted write.");
        }
        int delta = expressions[pcAdd].B;
        int nopSelector = Intern(new("op", bit, "eq", Leaf("cw_q_opcode", octet),
            Intern(new("const", octet, "00000000"))));
        bool cmaEnabled = cmaRetirementCycle is not null;
        if (cmaEnabled)
        {
            int cmaSelector = Intern(new("op", bit, "eq", Leaf("cw_q_opcode", octet),
                Intern(new("const", octet, "00101111"))));
            if (!IsMux(delta) || expressions[delta].A != cmaSelector ||
                !Is(expressions[delta].B, "const", word, "0000000000000001") ||
                !IsMux(expressions[delta].C) || expressions[expressions[delta].C].A != nopSelector ||
                !Is(expressions[expressions[delta].C].B, "const", word, "0000000000000001") ||
                !Is(expressions[expressions[delta].C].C, "const", word, "0000000000000011"))
                Fail("CMA and NOP PC delta selectors differ from the admitted opcode profile.");
        }
        else if (!IsMux(delta) || expressions[delta].A != nopSelector ||
            !Is(expressions[delta].B, "const", word, "0000000000000001") ||
            !Is(expressions[delta].C, "const", word, "0000000000000011"))
            Fail("Dedicated PC delta or address assembly selector differs.");
        int sharedLeft = Unique(gb.Muxes.Where(id => IsMux(id) && expressions[id].A == sharedControl &&
            expressions[id].B == low16 && expressions[id].C == pc), "shared left operand mux");
        int sharedRight = Unique(gb.Muxes.Where(id => IsMux(id) && expressions[id].A == sharedControl &&
            expressions[id].B == shifted16 && expressions[id].C == delta), "shared right operand mux");
        int sharedAdd = Unique(gb.Resources.Where(id => IsAdd(id) && expressions[id].A == sharedLeft &&
            expressions[id].B == sharedRight), "shared address and PC adder");
        if (ga.Registers.Count != gb.Registers.Count || ga.Outputs.Count != gb.Outputs.Count ||
            ga.Outputs.Any(p => !gb.Outputs.TryGetValue(p.Key, out string? value) || value != p.Value))
            Fail("Register or output ownership differs.");
        int sharedAddressCapture = Unique(gb.Muxes.Where(id => IsMux(id) &&
            expressions[id].A == am.A && expressions[id].B == sharedAdd &&
            expressions[id].C == addressHold), "shared address capture");
        int sharedPcCapture = Unique(gb.Muxes.Where(id => IsMux(id) &&
            expressions[id].B == sharedAdd && expressions[id].C == pcHold), "shared PC capture");
        if (expressions[sharedAddressCapture].A == expressions[sharedPcCapture].A)
            Fail("The two captures require separate scheduled conditions.");
        // The serialized plan can move retirement and gaps. Verify unit ownership
        // structurally, and leave the exact per-edge control comparison to replay.
        int expressionCount = expressions.Count;
        bool[] reachesShared = new bool[expressionCount];
        for (int i = 1; i < expressionCount; i++)
        {
            Expression e = expressions[i];
            reachesShared[i] = i == sharedAdd || e.A != 0 && reachesShared[e.A] ||
                e.B != 0 && reachesShared[e.B] || e.C != 0 && reachesShared[e.C];
        }
        bool Contains(int root, int item)
        {
            if (root == 0) return false;
            var pending = new Stack<int>();
            var seen = new HashSet<int>();
            pending.Push(root);
            while (pending.TryPop(out int id))
            {
                token.ThrowIfCancellationRequested();
                if (id == item) return true;
                if (id == 0 || !seen.Add(id)) continue;
                var expression = expressions[id];
                pending.Push(expression.A);
                pending.Push(expression.B);
                pending.Push(expression.C);
            }
            return false;
        }
        if (cmaEnabled)
        {
            int cycle = cmaRetirementCycle!.Value;
            int cma = Intern(new("op", bit, "eq", Leaf("cw_q_opcode", octet),
                Intern(new("const", octet, "00101111"))));
            int valid = Intern(new("op", bit, "not", ga.Roots["cw_q_fault"]));
            int atCapture = Intern(new("op", bit, "eq", Leaf("cw_q_phase", octet),
                Intern(new("const", octet, Convert.ToString(cycle, 2).PadLeft(8, '0')))));
            int capture = Intern(new("op", bit, "and", valid,
                Intern(new("op", bit, "and", cma, atCapture))));
            int atRetire = Intern(new("op", bit, "eq", Leaf("cw_q_phase", octet),
                Intern(new("const", octet, Convert.ToString(cycle + 1, 2).PadLeft(8, '0')))));
            int[] doneMuxes = gb.Muxes.Where(id => Is(id, "mux", bit, "") &&
                expressions[id].A == cma && expressions[id].B == atRetire).ToArray();
            if (doneMuxes.Length != 1 || !Contains(gb.Roots["cw_q_retired"], doneMuxes[0]) ||
                !gb.OutputExpressions.TryGetValue("next_pc", out int nextPcOutput) ||
                !gb.OutputExpressions.TryGetValue("next_accumulator", out int nextAccumulatorOutput) ||
                !gb.OutputExpressions.TryGetValue("accumulator", out int accumulatorOutput) ||
                !gb.OutputExpressions.TryGetValue("retired", out int retiredOutput) ||
                nextPcOutput != Leaf("cw_q_next_pc", word) ||
                nextAccumulatorOutput != Leaf("cw_q_next_accumulator", octet) ||
                accumulatorOutput != Leaf("cw_q_accumulator", octet) ||
                retiredOutput != Leaf("cw_q_retired", bit))
                Fail("Mixed CMA must retain one scheduled retirement and its PC/accumulator outputs.");
            int[] pcMuxes = gb.Muxes.Where(id => IsMux(id) && expressions[id].A == cma &&
                expressions[id].B == capture).ToArray();
            if (pcMuxes.Length != 1 || !Contains(gb.Roots["cw_q_next_pc"], pcMuxes[0]))
                Fail("CMA PC result must have its separately scheduled, fault-gated capture selector.");

            var wide = new HwBitVectorType(32);
            int[] complementCandidates = ga.Resources.Where(id =>
                Is(id, "op", octet, "trunc") &&
                Is(expressions[id].A, "op", wide, "not") &&
                Is(expressions[expressions[id].A].A, "op", wide, "zext") &&
                Is(expressions[expressions[expressions[id].A].A].A, "register", octet, "cw_q_accumulator"))
                .ToArray();
            if (complementCandidates.Length != 1 || !gb.Resources.Contains(complementCandidates[0]))
                Fail("CMA needs one shared typed complement of the live accumulator, separate from address/PC ADD16.");
            int nextAccumulatorHold = Leaf("cw_q_next_accumulator", octet);
            int[] accumulatorCaptures = gb.Muxes.Where(id => Is(id, "mux", octet, "") &&
                expressions[id].A == capture && expressions[id].B == complementCandidates[0] &&
                expressions[id].C == nextAccumulatorHold).ToArray();
            if (accumulatorCaptures.Length != 1 || !Contains(gb.Roots["cw_q_next_accumulator"], accumulatorCaptures[0]))
                Fail("CMA complement must be captured on the pinned phase and held otherwise.");
            int accumulatorSelect = Unique(gb.Muxes.Where(id => Is(id, "mux", octet, "") &&
                expressions[id].B == nextAccumulatorHold &&
                expressions[id].C == Leaf("cw_q_accumulator", octet)), "CMA architectural accumulator commit");
            int retireCma = Intern(new("op", bit, "and", gb.Roots["cw_q_retired"], cma));
            if (expressions[accumulatorSelect].A != retireCma || gb.Roots["cw_q_accumulator"] != accumulatorSelect)
                Fail("CMA accumulator changes only on its fault-gated architectural retirement.");
            // Dedicated and shared variants must use identical opcode, capture and commit controls.
            int dedicatedCmaCapture = Unique(ga.Muxes.Where(id => Is(id, "mux", octet, "") &&
                expressions[id].A == capture && expressions[id].B == complementCandidates[0] &&
                expressions[id].C == nextAccumulatorHold), "dedicated CMA complement capture");
            if (!Contains(ga.Roots["cw_q_next_accumulator"], dedicatedCmaCapture) ||
                !ga.OutputExpressions.TryGetValue("next_pc", out int dedicatedNextPc) ||
                !ga.OutputExpressions.TryGetValue("next_accumulator", out int dedicatedNextAccumulator) ||
                !ga.OutputExpressions.TryGetValue("accumulator", out int dedicatedAccumulator) ||
                !ga.OutputExpressions.TryGetValue("retired", out int dedicatedRetired) ||
                dedicatedNextPc != Leaf("cw_q_next_pc", word) ||
                dedicatedNextAccumulator != Leaf("cw_q_next_accumulator", octet) ||
                !ga.Muxes.Any(id => IsMux(id) && expressions[id].A == cma && expressions[id].B == capture &&
                    Contains(ga.Roots["cw_q_next_pc"], id)) ||
                dedicatedAccumulator != Leaf("cw_q_accumulator", octet) ||
                dedicatedRetired != Leaf("cw_q_retired", bit) ||
                ga.Roots["cw_q_accumulator"] != accumulatorSelect ||
                ga.Roots["cw_q_retired"] != gb.Roots["cw_q_retired"])
                Fail("Dedicated and shared CMA capture/commit controls differ.");
        }
        if (sharedOperandAddress)
        {
            bool IsOperandAdder(int id) => IsAdd(id) && expressions[id].A == pc &&
                IsMux(expressions[id].B) &&
                Is(expressions[expressions[id].B].B, "const", word, "0000000000000001") &&
                Is(expressions[expressions[id].B].C, "const", word, "0000000000000010");
            int operandA = Unique(ga.Resources.Where(IsOperandAdder), "dedicated operand-address adder");
            int operandB = Unique(gb.Resources.Where(IsOperandAdder), "shared operand-address adder");
            if (delayedOperandIssues is { } issues)
            {
                if (issues.LowIssueCycle is < 0 or > 252 || issues.HighIssueCycle is < 0 or > 252 ||
                    issues.HighIssueCycle < issues.LowIssueCycle + 2)
                    Fail("Delayed operand issue cycles do not fit the controller phases.");
                int lowCapture = AddressPhase(issues.LowIssueCycle + 2);
                int issuePhase = earlyOperandAddress
                    ? Phase(issues.LowIssueCycle + 1)
                    : AddressPhase(issues.LowIssueCycle + 1);
                int expected = Intern(new("op", bit, "or", issuePhase, lowCapture));
                int dedicatedOffsetSelect = expressions[operandA].B;
                int sharedOffsetSelect = expressions[operandB].B;
                if (!IsMux(dedicatedOffsetSelect) || !IsMux(sharedOffsetSelect) ||
                    expressions[dedicatedOffsetSelect].A != expected || expressions[sharedOffsetSelect].A != expected)
                    Fail("A two-cycle operand ADD16 must select offset 1 across its issue and capture phases.");
                int capture = Intern(new("op", bit, "or", lowCapture, AddressPhase(issues.HighIssueCycle + 2)));
                void RequireOperandCapture(Graph graph, int adder)
                {
                    int mux = Unique(graph.Muxes.Where(id => IsMux(id) && expressions[id].A == capture &&
                        expressions[id].B == adder), "scheduled operand-address capture");
                    if (!Contains(graph.Roots["cw_q_address"], mux))
                        Fail("The operand capture does not feed the address register.");
                }
                RequireOperandCapture(ga, operandA);
                RequireOperandCapture(gb, operandB);
            }
            if (ga.Resources.Count(id => id == operandA) != 1 || gb.Resources.Count(id => id == operandB) != 1 ||
                ga.Resources.Concat(gb.Resources).Any(id => IsAdd(id) && expressions[id].A == pc &&
                    (Is(expressions[id].B, "const", word, "0000000000000001") ||
                     Is(expressions[id].B, "const", word, "0000000000000010"))))
                Fail("Operand addresses must use one reserved ADD16 in each controller.");
            foreach (var register in ga.Registers.Keys)
            {
                token.ThrowIfCancellationRequested();
                bool addressRegister = register == "cw_q_address";
                if (Contains(ga.Roots[register], operandA) != addressRegister ||
                    Contains(gb.Roots[register], operandB) != addressRegister)
                    Fail("Operand-address results escaped the scheduled address register.");
            }
        }
        foreach (var pair in ga.Registers)
        {
            token.ThrowIfCancellationRequested();
            if (!gb.Registers.TryGetValue(pair.Key, out HwRegisterNode? other) ||
                pair.Value with { NextValue = "" } != other with { NextValue = "" })
                Fail("Register type, reset, enable, clock or origin differs.");
            int root = gb.Roots[pair.Key];
            int replacement = pair.Key switch { "cw_q_address" => sharedAddressCapture, "cw_q_next_pc" => sharedPcCapture, _ => 0 };
            int dedicatedRoot = ga.Roots[pair.Key];
            if (Contains(dedicatedRoot, addressAdd) != (pair.Key == "cw_q_address") ||
                Contains(dedicatedRoot, pcAdd) != (pair.Key == "cw_q_next_pc"))
                Fail("Dedicated address and PC results do not have exclusive capture ownership.");
            if (replacement == 0 && reachesShared[root] || replacement != 0 && !reachesShared[root] ||
                replacement != 0 && !Contains(root, replacement))
                Fail("Shared arithmetic output escaped its two scheduled capture registers.");
        }
        var dedicatedAdds = ga.Resources.Where(IsAdd).ToList();
        var sharedAdds = gb.Resources.Where(IsAdd).ToList();
        if (!dedicatedAdds.Remove(addressAdd) || !dedicatedAdds.Remove(pcAdd) ||
            !sharedAdds.Remove(sharedAdd) ||
            !dedicatedAdds.Order().SequenceEqual(sharedAdds.Order()))
            Fail("Normalized ADD16 resources differ outside the two scheduled operators.");
    }

    private static HwModule Admit(HwValidatedDesign candidate, CancellationToken token)
    {
        var check = new FailClosedHardwareIrValidator().Validate(candidate.Design, token);
        if (!check.Accepted || check.Validated is null || check.Validated.CanonicalDigest != candidate.CanonicalDigest ||
            candidate.Design.Modules.Count != 1 || candidate.Design.TopModule != candidate.Design.Modules[0].Id ||
            candidate.Design.Toolchain.HardwareLanguageProfile != HwClockedProfiles.PerRegisterReset)
            Fail("A strict single-module per-register-reset design is required.");
        HwModule module = candidate.Design.Modules[0];
        if (module.Contract is not { Kind: HwModuleKind.Clocked, Faults: HwFaultSemantics.None,
                Overflow: HwOverflowMode.Wrap, Memory: null } || module.Origin is null || module.Instances.Count != 0 ||
            module.Nodes.Any(n => n is not (HwConstantNode or HwOperationNode or HwMuxNode or HwRegisterNode or HwOutputDriveNode)))
            Fail("Unsupported controller nodes or contract.");
        return module;
    }

    private sealed record Graph(Dictionary<string, int> Roots, List<int> Muxes, List<int> Resources,
        Dictionary<string, HwRegisterNode> Registers, Dictionary<string, string> Outputs,
        Dictionary<string, int> OutputExpressions);

    private static Graph Build(HwModule module, Func<Expression, int> intern, CancellationToken token)
    {
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var p in module.Ports.Where(p => p.Direction == HwPortDirection.Input))
            values.Add(p.Name, intern(new("input", p.Type, p.Name)));
        var registers = module.Nodes.OfType<HwRegisterNode>().ToDictionary(r => r.Id, StringComparer.Ordinal);
        foreach (var r in registers.Values) values.Add(r.Id, intern(new("register", r.Type, r.Id)));
        var muxes = new List<int>();
        var resources = new List<int>();
        var pending = module.Nodes.Where(n => n is HwConstantNode or HwOperationNode or HwMuxNode).ToList();
        while (pending.Count != 0)
        {
            token.ThrowIfCancellationRequested();
            int before = pending.Count;
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                HwNode n = pending[i];
                if (n is HwOperationNode op && op.Operands.Any(x => !values.ContainsKey(x)) ||
                    n is HwMuxNode mux && (!values.ContainsKey(mux.Condition) || !values.ContainsKey(mux.WhenTrue) || !values.ContainsKey(mux.WhenFalse))) continue;
                int id = n switch
                {
                    HwConstantNode c => intern(new("const", c.Type, c.BitPattern)),
                    HwOperationNode o when o.Operands.Count is 1 or 2 => intern(new("op", o.ResultType, o.Opcode,
                        values[o.Operands[0]], o.Operands.Count == 2 ? values[o.Operands[1]] : 0)),
                    HwMuxNode m => intern(new("mux", m.ResultType, "", values[m.Condition], values[m.WhenTrue], values[m.WhenFalse])),
                    _ => throw new InvalidDataException("Unsupported CPU window operation arity.")
                };
                values.Add(n.Id, id);
                if (n is HwMuxNode) muxes.Add(id);
                resources.Add(id);
                pending.RemoveAt(i);
            }
            if (pending.Count == before) Fail("Controller contains an unresolved or cyclic combinational dependency.");
        }
        var roots = registers.ToDictionary(p => p.Key, p => values[p.Value.NextValue], StringComparer.Ordinal);
        var outputs = module.Nodes.OfType<HwOutputDriveNode>().ToDictionary(d => d.OutputPort, d => d.Value, StringComparer.Ordinal);
        var outputExpressions = module.Nodes.OfType<HwOutputDriveNode>()
            .ToDictionary(d => d.OutputPort, d => values[d.Value], StringComparer.Ordinal);
        return new(roots, muxes, resources, registers, outputs, outputExpressions);
    }

    private static void Fail(string reason) => throw new InvalidDataException("CPU window topology: " + reason);
}
