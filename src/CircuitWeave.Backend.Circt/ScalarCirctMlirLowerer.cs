using System.Security.Cryptography;
using System.Text;
using System.Diagnostics.CodeAnalysis;
using CircuitWeave.Backend;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Backend.Circt;

/// <summary>Stable typed rejection for an unsupported or mutated CIRCT candidate.</summary>
public sealed class CirctScalarCandidateException(string code, string reason)
    : Exception($"{code}: {reason}")
{
    /// <summary>Stable diagnostic identifier.</summary>
    public string Code { get; } = code;
}

/// <summary>
/// CLI-first HW/Comb MLIR for one 2-state scalar combinational module.
/// The IR is a candidate and must never bypass source/evidence/RTL proof gates.
/// </summary>
public sealed class ScalarCirctMlirLowerer : IHardwareMlirLowerer
{
    /// <summary>
    /// Lowers an input admitted by the full HWIR validator. The strict canonical
    /// digest and scalar-profile admission digest are separate identities; both
    /// validations are repeated against a private canonical-byte snapshot.
    /// </summary>
    public HardwareMlirModule LowerCanonicalToMlir(HwValidatedDesign strictCandidate,
        HardwareBackendOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(strictCandidate);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        if (options.BackendId != "circt-cli")
            Refuse("HWC0700", "Explicit circt-cli backend required.");

        HwDesign inputDesign = strictCandidate.Design ??
            throw new CirctScalarCandidateException("HWC0701", "Strict HWIR design is missing.");

        // Keep the untrusted graph bound ahead of either validator traversal.
        if (inputDesign.Modules is { Count: 1 } modules &&
            modules[0] is { } top &&
            (top.Ports?.Count > 16 || top.Nodes?.Count > 257))
            Refuse("HWC0702", "Scalar candidate exceeds 16 ports / 257 total nodes.");

        HwValidationResult strict = new FailClosedHardwareIrValidator()
            .Validate(inputDesign, cancellationToken);
        if (!strict.Accepted || strict.Validated is null)
            Refuse("HWC0701", "Strict HWIR candidate was not validated or its canonical digest is stale.");
        HwValidatedDesign strictValidated = strict.Validated!;
        if (!string.Equals(strictValidated.CanonicalDigest, strictCandidate.CanonicalDigest,
                StringComparison.Ordinal))
            Refuse("HWC0701", "Strict HWIR candidate was not validated or its canonical digest is stale.");

        // Snapshot the canonical wire bytes so the scalar validation and lowering
        // operate on exactly the design whose strict digest was just checked.
        byte[] canonicalBytes;
        HwDesign canonicalSnapshot;
        try
        {
            CanonicalHwirSerializer serializer = new CanonicalHwirSerializer();
            canonicalBytes = serializer.Serialize(strictValidated);
            canonicalSnapshot = serializer.Deserialize(canonicalBytes);
        }
        catch (HwCanonicalException error)
        {
            throw new CirctScalarCandidateException("HWC0701",
                "Strict canonical HWIR snapshot was refused: " + error.Code);
        }

        HwValidationResult scalar = new ScalarCombinationalHardwareIrValidator()
            .Validate(canonicalSnapshot, cancellationToken);
        if (!scalar.Accepted || scalar.Validated is null)
            Refuse("HWC0701", "Strict HWIR design is outside scalar-combinational admission.");
        HwValidatedDesign scalarValidated = scalar.Validated!;

        // The existing scalar API verifies its own profile digest and remains
        // byte-compatible for callers already holding a scalar-validator result.
        // The emitted MLIR carries both canonical-HWIR and scalar-admission SHAs.
        return LowerToMlir(scalarValidated, options, cancellationToken);
    }

    /// <inheritdoc/>
    public HardwareMlirModule LowerToMlir(HwValidatedDesign candidate,
        HardwareBackendOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        if (options.BackendId != "circt-cli")
            Refuse("HWC0700", "Explicit circt-cli backend required.");

        // Bound untrusted input BEFORE full-graph structural/semantic traversal.
        // A validated digest is not a substitute for a resource budget.
        if (candidate.Design?.Modules is { Count: 1 } candidateModules &&
            candidateModules[0] is { } top &&
            (top.Ports?.Count > 16 || top.Nodes?.Count > 257))
            Refuse("HWC0702", "Scalar candidate exceeds 16 ports / 257 total nodes.");

        HwDesign design = candidate.Design ??
            throw new CirctScalarCandidateException("HWC0701", "HWIR design is missing.");

        // Revalidate the full immutable candidate and its SHA-256 before trusting any node.
        HwValidationResult check = new ScalarCombinationalHardwareIrValidator()
            .Validate(design, cancellationToken);
        if (!check.Accepted || check.Validated is null ||
            check.Validated.CanonicalDigest != candidate.CanonicalDigest)
            Refuse("HWC0701", "HWIR candidate was not validated or its digest is stale.");

        HwModule module = RomHwirExpansion.Expand(design.Modules.Single(), 257, "HWC0702", cancellationToken);
        // Explicit resource budget: the generic scalar validator does not cap graph size.
        // Bounded emission must not walk attacker-provided unbounded DAGs.
        if (module.Ports.Count > 16 || module.Nodes.Count > 257 ||
            module.Instances.Count != 0 || module.ClockDomains is { Count: > 0 } ||
            module.Nodes.Any(n =>
                n is not HwOperationNode and not HwConstantNode and not HwOutputDriveNode) ||
            module.Ports.Count(p => p.Direction == HwPortDirection.Output) != 1 ||
            module.Ports.Any(p => p.Type.Width > 64) ||
            module.Nodes.OfType<HwOperationNode>().Any(o => o.ResultType.Width > 64) ||
            module.Nodes.OfType<HwConstantNode>().Any(c => c.Type.Width > 64) ||
            !SafeName(module.Name) ||
            module.Ports.Any(p => !SafeName(p.Name)) ||
            module.Nodes.Any(n => !SafeName(n.Id)))
            Refuse("HWC0702",
                "Only <=64-bit, safe-named, two-state combinational hw/comb is supported; no seq, clock domains, memory or instances.");

        // Scalar admission hashes ports in ordinal-name order. Emit the exact same
        // stable ABI order, independent of the original HWIR list ordering.
        // CIRCT's signless iN types preserve bit patterns; explicit sext/zext
        // operations below preserve the signed interpretation at widenings.
        HwPortContract[] dataPorts = module.Ports.Where(p => p.Direction == HwPortDirection.Input)
            .OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
        HwPortContract outputPort = module.Ports.Single(p => p.Direction == HwPortDirection.Output);
        HwOutputDriveNode[] drives = module.Nodes.OfType<HwOutputDriveNode>().ToArray();
        if (drives.Length != 1 || drives[0].OutputPort != outputPort.Name)
            Refuse("HWC0702", "One exact output driver required.");

        return WriteCombinational(candidate, module, dataPorts, [outputPort], drives, false, cancellationToken);
    }

    // Diagnostic only. Canonical v0.1 sorts ports by name. Check the original ordered
    // materialization against the caller's independent ABI before taking the snapshot.
    internal static HardwareMlirModule LowerSyntheticMultiResult(HwValidatedDesign candidate,
        string expectedTop, IReadOnlyList<HwPortContract> orderedPorts,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (candidate.Design.Modules.Count != 1 || candidate.Design.Modules[0].Nodes.Count > 257 ||
            orderedPorts.Count is < 3 or > 16 || candidate.Design.Modules[0].Ports.Count != orderedPorts.Count)
            Refuse("HWC0702", "Expected one bounded synthetic module.");
        HwPortContract[] ports = orderedPorts.ToArray();
        HwPortContract[] inputs = ports.TakeWhile(p => p.Direction == HwPortDirection.Input).ToArray();
        HwPortContract[] outputs = ports.Skip(inputs.Length).ToArray();
        if (inputs.Length == 0 || outputs.Length < 2 || outputs.Any(p => p.Direction != HwPortDirection.Output) ||
            !candidate.Design.Modules[0].Ports.SequenceEqual(ports))
            Refuse("HWC0702", "Ordered synthetic port signature mismatch.");

        CanonicalHwirSerializer serializer = new CanonicalHwirSerializer();
        HwDesign snapshot;
        try { snapshot = serializer.Deserialize(serializer.Serialize(candidate)); }
        catch (HwCanonicalException ex)
        {
            throw new CirctScalarCandidateException("HWC0701", "Invalid synthetic snapshot: " + ex.Code);
        }
        HwValidationResult check = new FailClosedHardwareIrValidator().Validate(snapshot, cancellationToken);
        if (!check.Accepted || check.Validated is null || check.Validated.CanonicalDigest != candidate.CanonicalDigest)
            Refuse("HWC0701", "Stale synthetic HWIR digest.");
        HwModule top = snapshot.Modules.Single();
        if (top.Name != expectedTop || top.Id != snapshot.TopModule || !SafeName(top.Name) ||
            top.Origin?.Repository != "synthetic-only" ||
            top.Contract is not { Kind: HwModuleKind.Combinational, Reset: null, Memory: null,
                Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None } ||
            top.Contract.Timing != new HwTimingContract(0, 1) ||
            top.Instances.Count != 0 || top.ClockDomains is { Count: > 0 } ||
            !top.Ports.SequenceEqual(ports.OrderBy(p => p.Name, StringComparer.Ordinal)) ||
            ports.Any(p => !SafeName(p.Name) || p.Type.Width > 64) ||
            top.Nodes.Any(n => !SafeName(n.Id) || n switch
            {
                HwOperationNode o => o.ResultType.Width > 64 || o.Overflow != HwOverflowMode.Wrap ||
                    o.Faults != HwFaultSemantics.None,
                HwMuxNode m => m.ResultType.Width > 64,
                HwConstantNode c => c.Type.Width > 64,
                HwOutputDriveNode => false,
                _ => true
            }))
            Refuse("HWC0702", "Unsupported synthetic combinational module.");

        Dictionary<string, HwOutputDriveNode> byPort = top.Nodes.OfType<HwOutputDriveNode>().ToDictionary(d => d.OutputPort, StringComparer.Ordinal);
        if (byPort.Count != outputs.Length || outputs.Any(p => !byPort.ContainsKey(p.Name)))
            Refuse("HWC0702", "One explicit driver per output required.");
        // Normalize muxes only in the private emission view. Hash the original snapshot.
        HwModule view = top with { Nodes = top.Nodes.Select(n => n is HwMuxNode m
            ? new HwOperationNode(m.Id, "mux", [m.Condition, m.WhenTrue, m.WhenFalse], m.ResultType)
            : n).ToArray() };
        return WriteCombinational(check.Validated, view, inputs, outputs,
            outputs.Select(p => byPort[p.Name]).ToArray(), true, cancellationToken);
    }

    private static HardwareMlirModule WriteCombinational(HwValidatedDesign candidate, HwModule module,
        HwPortContract[] dataPorts, HwPortContract[] outputs, HwOutputDriveNode[] drives,
        bool synthetic, CancellationToken cancellationToken)
    {
        Dictionary<string, HwBitVectorType> types = new Dictionary<string,HwBitVectorType>(StringComparer.Ordinal);
        Dictionary<string, string> ids = new Dictionary<string,string>(StringComparer.Ordinal);
        foreach (HwPortContract? p in dataPorts)
        {
            types[p.Name] = p.Type;
            ids[p.Name] = "%" + p.Name;
        }
        HwConstantNode[] constants = module.Nodes.OfType<HwConstantNode>()
            .OrderBy(c => c.Id, StringComparer.Ordinal).ToArray();
        foreach (HwConstantNode constant in constants)
            types.Add(constant.Id, constant.Type);
        Dictionary<string, HwOperationNode> operations = module.Nodes.OfType<HwOperationNode>()
            .ToDictionary(o => o.Id, StringComparer.Ordinal);
        foreach (HwOperationNode? operation in operations.Values)
            types.Add(operation.Id, operation.ResultType);

        // SSA helper IDs must be distinct from every user-controlled port/node ID,
        // including unused nodes. CIRCT otherwise accepts an accidental collision
        // only to fail much later with opaque duplicate-SSA diagnostics.
        HashSet<string> usedSsaNames = new HashSet<string>(types.Keys, StringComparer.Ordinal);
        string Helper(string stem)
        {
            string id = stem;
            while (!usedSsaNames.Add(id))
                id += "_";
            return "%" + id;
        }

        List<HwOperationNode> sorted = new List<HwOperationNode>();
        HashSet<string> active = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> done = new HashSet<string>(StringComparer.Ordinal);
        void Walk(string id)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!operations.TryGetValue(id, out HwOperationNode? operation)) return;
            if (done.Contains(id)) return;
            if (!active.Add(id))
                Refuse("HWC0703", "Combinational cycle in candidate lowering.");
            foreach (string input in operation.Operands)
            {
                if (!types.ContainsKey(input))
                    Refuse("HWC0703", $"Unbound signal {input}.");
                Walk(input);
            }
            active.Remove(id);
            done.Add(id);
            sorted.Add(operation);
        }
        foreach (string? id in operations.Keys.Order(StringComparer.Ordinal)) Walk(id);

        StringBuilder text = new StringBuilder();
        text.AppendLine(synthetic ? "// CircuitWeave SyntheticOnly multi-result diagnostic" :
            "// CircuitWeave scalar CANDIDATE: neither verified Golden nor accepted RTL.");
        string canonicalHwirSha;
        try
        {
            CanonicalHwirSerializer serializer = new CanonicalHwirSerializer();
            canonicalHwirSha = synthetic
                ? Convert.ToHexStringLower(SHA256.HashData(serializer.Serialize(candidate)))
                : serializer.ComputeSha256(candidate.Design);
        }
        catch (HwCanonicalException error)
        {
            throw new CirctScalarCandidateException("HWC0701",
                "Canonical HWIR serialization failed: " + error.Code);
        }
        text.AppendLine($"// declared-source-identity-sha256: {module.Origin!.IdentityDigest}");
        text.AppendLine($"// canonical-hwir-sha256: {canonicalHwirSha}");
        text.AppendLine(synthetic ? $"// validator-digest: {candidate.CanonicalDigest}" :
            $"// scalar-admission-sha256: {candidate.CanonicalDigest}");
        text.AppendLine("module {");
        IEnumerable<string> portList = dataPorts.Select(p => $"in %{p.Name} : i{p.Type.Width}")
            .Concat(outputs.Select(p => $"out {p.Name} : i{p.Type.Width}"));
        text.AppendLine($"  hw.module @{module.Name}({string.Join(", ", portList)}) {{");

        foreach (HwConstantNode constant in constants)
        {
            cancellationToken.ThrowIfCancellationRequested();
            ulong bits = Convert.ToUInt64(constant.BitPattern, 2);
            text.AppendLine($"    %{constant.Id} = hw.constant {bits.ToString(System.Globalization.CultureInfo.InvariantCulture)} : i{constant.Type.Width}{(synthetic ? "" : Location(constant.Origin))}");
            ids.Add(constant.Id, "%" + constant.Id);
        }

        foreach (HwOperationNode operation in sorted)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string[] args = operation.Operands.Select(id =>
                ids.TryGetValue(id, out string? value) ? value :
                    throw new CirctScalarCandidateException("HWC0703", $"Missing value for {id}"))
                .ToArray();
            string id = "%" + operation.Id;
            int width = operation.ResultType.Width;
            string location = synthetic ? "" : Location(operation.Origin);
            switch (operation.Opcode)
            {
                case "add" or "sub" or "mul" or "and" or "or" or "xor":
                    text.AppendLine($"    {id} = comb.{operation.Opcode} bin {string.Join(", ", args)} : i{width}{location}");
                    break;
                case "divw32_trunc0":
                {
                    // Golden DivideWord is a total 32-bit operation. Guard the
                    // two source-defined corner cases around CIRCT's signed
                    // division primitive; the unused quotient on those paths
                    // cannot affect the selected result.
                    string zero = Helper(operation.Id + "_div_zero");
                    string minimum = Helper(operation.Id + "_div_min");
                    string negativeOne = Helper(operation.Id + "_div_negative_one");
                    string allOnes = Helper(operation.Id + "_div_all_ones");
                    string isZero = Helper(operation.Id + "_div_is_zero");
                    string isMinimum = Helper(operation.Id + "_div_is_minimum");
                    string isNegativeOne = Helper(operation.Id + "_div_is_negative_one");
                    string isOverflow = Helper(operation.Id + "_div_is_overflow");
                    string quotient = Helper(operation.Id + "_div_quotient");
                    string overflowResult = Helper(operation.Id + "_div_overflow_result");
                    text.AppendLine($"    {zero} = hw.constant 0 : i32");
                    text.AppendLine($"    {minimum} = hw.constant 2147483648 : i32");
                    text.AppendLine($"    {negativeOne} = hw.constant -1 : i32");
                    text.AppendLine($"    {allOnes} = hw.constant -1 : i32");
                    text.AppendLine($"    {isZero} = comb.icmp bin eq {args[1]}, {zero} : i32");
                    text.AppendLine($"    {isMinimum} = comb.icmp bin eq {args[0]}, {minimum} : i32");
                    text.AppendLine($"    {isNegativeOne} = comb.icmp bin eq {args[1]}, {negativeOne} : i32");
                    text.AppendLine($"    {isOverflow} = comb.and bin {isMinimum}, {isNegativeOne} : i1");
                    text.AppendLine($"    {quotient} = comb.divs bin {args[0]}, {args[1]} : i32");
                    text.AppendLine($"    {overflowResult} = comb.mux bin {isOverflow}, {minimum}, {quotient} : i32");
                    text.AppendLine($"    {id} = comb.mux bin {isZero}, {allOnes}, {overflowResult} : i32{location}");
                    break;
                }
                case "divuw32_divzero_ones":
                {
                    // The Golden DIVUW uses only each operand's low word. Its
                    // all-ones zero-divisor quotient is explicit because the
                    // CIRCT unsigned division primitive is not total there.
                    string zero = Helper(operation.Id + "_divu_zero");
                    string allOnes = Helper(operation.Id + "_divu_all_ones");
                    string isZero = Helper(operation.Id + "_divu_is_zero");
                    string quotient = Helper(operation.Id + "_divu_quotient");
                    text.AppendLine($"    {zero} = hw.constant 0 : i32");
                    text.AppendLine($"    {allOnes} = hw.constant -1 : i32");
                    text.AppendLine($"    {isZero} = comb.icmp bin eq {args[1]}, {zero} : i32");
                    text.AppendLine($"    {quotient} = comb.divu bin {args[0]}, {args[1]} : i32");
                    text.AppendLine($"    {id} = comb.mux bin {isZero}, {allOnes}, {quotient} : i32{location}");
                    break;
                }
                case "shl32_mask5" or "lshr32_mask5" or "ashr32_mask5":
                {
                    string low = Helper(operation.Id + "_amount_low");
                    string zero = Helper(operation.Id + "_amount_zero");
                    string masked = Helper(operation.Id + "_amount");
                    text.AppendLine($"    {low} = comb.extract {args[1]} from 0 : (i32) -> i5");
                    text.AppendLine($"    {zero} = hw.constant 0 : i27");
                    text.AppendLine($"    {masked} = comb.concat {zero}, {low} : i27, i5");
                    string shiftOpcode = operation.Opcode switch
                    {
                        "shl32_mask5" => "shl",
                        "lshr32_mask5" => "shru",
                        _ => "shrs"
                    };
                    text.AppendLine($"    {id} = comb.{shiftOpcode} bin {args[0]}, {masked} : i32{location}");
                    break;
                }
                case "shl64_mask6" or "lshr64_mask6" or "ashr64_mask6":
                {
                    string low = Helper(operation.Id + "_amount_low");
                    string zero = Helper(operation.Id + "_amount_zero");
                    string masked = Helper(operation.Id + "_amount");
                    text.AppendLine($"    {low} = comb.extract {args[1]} from 0 : (i64) -> i6");
                    text.AppendLine($"    {zero} = hw.constant 0 : i58");
                    text.AppendLine($"    {masked} = comb.concat {zero}, {low} : i58, i6");
                    string shiftOpcode = operation.Opcode switch
                    {
                        "shl64_mask6" => "shl",
                        "lshr64_mask6" => "shru",
                        _ => "shrs"
                    };
                    text.AppendLine($"    {id} = comb.{shiftOpcode} bin {args[0]}, {masked} : i64{location}");
                    break;
                }
                case "eq":
                    text.AppendLine($"    {id} = comb.icmp bin eq {args[0]}, {args[1]} : i{types[operation.Operands[0]].Width}{location}");
                    break;
                case "lt_signed" or "lt_unsigned":
                    text.AppendLine($"    {id} = comb.icmp bin {(operation.Opcode == "lt_signed" ? "slt" : "ult")} {args[0]}, {args[1]} : i{types[operation.Operands[0]].Width}{location}");
                    break;
                case "mux":
                    text.AppendLine($"    {id} = comb.mux bin {args[0]}, {args[1]}, {args[2]} : i{width}{location}");
                    break;
                case "not":
                {
                    string ones = Helper(operation.Id + "_ones");
                    text.AppendLine($"    {ones} = hw.constant -1 : i{width}");
                    text.AppendLine($"    {id} = comb.xor bin {args[0]}, {ones} : i{width}{location}");
                    break;
                }
                case "trunc":
                    text.AppendLine($"    {id} = comb.extract {args[0]} from 0 : (i{types[operation.Operands[0]].Width}) -> i{width}{location}");
                    break;
                case "sext":
                {
                        int inputWidth = types[operation.Operands[0]].Width;
                        int extension = width - inputWidth;
                        string sign = Helper(operation.Id + "_sign");
                        string fill = Helper(operation.Id + "_fill");
                    text.AppendLine($"    {sign} = comb.extract {args[0]} from {inputWidth - 1} : (i{inputWidth}) -> i1");
                    text.AppendLine($"    {fill} = comb.replicate {sign} : (i1) -> i{extension}");
                    text.AppendLine($"    {id} = comb.concat {fill}, {args[0]} : i{extension}, i{inputWidth}{location}");
                    break;
                }
                case "zext":
                {
                        int inputWidth = types[operation.Operands[0]].Width;
                        int extension = width - inputWidth;
                        string zeros = Helper(operation.Id + "_zeros");
                    text.AppendLine($"    {zeros} = hw.constant 0 : i{extension}");
                    text.AppendLine($"    {id} = comb.concat {zeros}, {args[0]} : i{extension}, i{inputWidth}{location}");
                    break;
                }
                case "bitcast":
                    // Same bit width, already verified. CIRCT integers are signless;
                    // the value is an SSA alias (no redundant hardware cast).
                    ids.Add(operation.Id, args[0]);
                    continue;
                default:
                    Refuse("HWC0704", $"Unsupported comb opcode {operation.Opcode}.");
                    break;
            }
            ids.Add(operation.Id, id);
        }

        IEnumerable<string> values = drives.Select(d => ids.TryGetValue(d.Value, out string? id) ? id :
            throw new CirctScalarCandidateException("HWC0703", "Missing explicit output value."));
        IEnumerable<string> widths = outputs.Select(p => $"i{p.Type.Width}");
        text.AppendLine($"    hw.output {string.Join(", ", values)} : {string.Join(", ", widths)}{(synthetic ? "" : Location(drives[0].Origin))}");
        text.AppendLine($"  }}{(synthetic ? "" : Location(module.Origin))}");
        text.AppendLine("}");
        // StringBuilder.AppendLine uses Environment.NewLine. MLIR is an immutable
        // cross-host artifact: force LF on Windows and Linux before hashing.
        string mlir = text.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(mlir)))
            .ToLowerInvariant();
        return new HardwareMlirModule(mlir, digest);
    }

    // Conservatively reject Verilog/SystemVerilog keywords, since CIRCT exports
    // user-controlled module and port names verbatim. This is a narrow profile,
    // not a general escaped-identifier serializer.
    private static readonly HashSet<string> ReservedSvIdentifiers = new(
        ("always always_comb always_ff always_latch and assign automatic begin buf bufif0 bufif1 " +
         "case casex casez cell cmos config deassign default defparam design disable edge else " +
         "end endcase endconfig endfunction endgenerate endmodule endpackage endprimitive " +
         "endprogram endproperty endsequence endtask enum event for force foreach forever fork " +
         "function generate genvar if iff import inout input inside instance integer interface " +
         "join join_any join_none local localparam logic macromodule modport module nand negedge " +
         "nor not or output package parameter pmos posedge primitive priority program property " +
         "pull0 pull1 pulldown pullup rand randc reg release repeat return rnmos rpmos " +
         "scalared sequence signed specify specparam static string struct supply0 supply1 " +
         "table task time tran tranif0 tranif1 tri tri0 tri1 triand trior trireg type typedef " +
         "union unique unsigned use uwire var vectored virtual void wait wand weak0 weak1 " +
         "while wire with wor xnor xor " +
         // Remaining IEEE 1800 keyword families omitted by the legacy narrow
         // reject-set. Names like 'bit', 'int', 'clocking' and 'class' are
         // valid HWIR identifiers but invalid unescaped SV module/port names.
         "accept_on alias before bind bins binsof bit break byte checker chandle " +
         "class clocking const constraint context continue cover covergroup " +
         "coverpoint cross dist do endchecker endclass endclocking endgroup " +
         "endtable expect extends extern final first_match implements implies " +
         "int intersect let liblist library longint matches nettype new " +
         "nexttime null priority protected pure randcase randsequence real " +
         "realtime ref reject_on restrict s_always s_eventually s_nexttime " +
         "s_until s_until_with shortint shortreal soft solve std strong super " +
         "sync_accept_on sync_reject_on tagged this throughout timeprecision " +
         "timeunit unique0 until until_with untyped weak wildcard " +
         "pulsestyle_onevent pulsestyle_ondetect showcancelled noshowcancelled " +
         "specify endspecify endgenerate endprimitive endconfig endmodule " +
         "endfunction endtask endproperty endsequence join_none localparam " +
         // Verilog primitive, strength, timing and SV assertion/coverage tokens.
         "assert assume initial highz0 highz1 large medium small nmos " +
         "notif0 notif1 rcmos rtran rtranif0 rtranif1 strong0 strong1 " +
         "endinterface endspecify export packed wait_order ignore_bins illegal_bins " +
         "interconnect " +
         "endgenerate endprimitive endtable endclocking endclass").Split(' ', StringSplitOptions.RemoveEmptyEntries),
        StringComparer.Ordinal);

    private static string Location(HwSourceOrigin? origin)
    {
        if (origin is null) return string.Empty;
        if (string.IsNullOrWhiteSpace(origin.Path) || origin.Path.Length > 4096 ||
            origin.Path.Any(char.IsControl) || origin.Line is not > 0 || origin.Column is not > 0)
            Refuse("HWC0709", "Source location cannot be represented in canonical MLIR.");
        string path = origin.Path.Replace("\\", "\\\\", StringComparison.Ordinal)
            .Replace("\"", "\\\"", StringComparison.Ordinal);
        return $" loc(\"{path}\":{origin.Line}:{origin.Column})";
    }

    internal static bool SafeName(string? name) =>
        !string.IsNullOrEmpty(name) && name.Length <= 128 &&
        (char.IsAsciiLetter(name[0]) || name[0] == '_') &&
        name.All(c => char.IsAsciiLetterOrDigit(c) || c == '_') &&
        !ReservedSvIdentifiers.Contains(name);

    [DoesNotReturn]
    private static void Refuse(string code, string reason) =>
        throw new CirctScalarCandidateException(code, reason);
}
