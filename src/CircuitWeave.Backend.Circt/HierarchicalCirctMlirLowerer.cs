using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Backend;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Backend.Circt;

/// <summary>Unverified bounded combinational hierarchy to CIRCT HW/Comb MLIR.</summary>
public sealed class HierarchicalCirctMlirLowerer : IHardwareMlirLowerer
{
    public HardwareMlirModule LowerToMlir(HwValidatedDesign candidate, HardwareBackendOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate); ArgumentNullException.ThrowIfNull(options);
        if (options.BackendId != "circt-cli" || candidate.Design?.Toolchain.HardwareLanguageProfile != "hwp-hwir-comb-v1")
            throw new CirctScalarCandidateException("HWC0710", "Explicit bounded combinational hierarchy and circt-cli required.");
        HwValidationResult checkedDesign = new FailClosedHardwareIrValidator().Validate(candidate.Design, cancellationToken);
        if (!checkedDesign.Accepted || checkedDesign.Validated?.CanonicalDigest != candidate.CanonicalDigest)
            throw new CirctScalarCandidateException("HWC0711", "Hierarchy failed validation or canonical identity changed.");
        Dictionary<string, HwModule> modules = candidate.Design.Modules
            .Select(m => RomHwirExpansion.Expand(m, FailClosedHardwareIrValidator.MaximumModuleNodesAndInstances - m.Instances.Count,
                "HWC0712", cancellationToken)).ToDictionary(m => m.Id, StringComparer.Ordinal);
        if (modules.Count > 81 || modules.Values.Any(m => m.Ports.Count > 1024 || m.Nodes.Count > FailClosedHardwareIrValidator.MaximumModuleNodesAndInstances || m.Instances.Count > 80 ||
            m.Ports.Any(p => p.Type.Width > 64 || !ScalarCirctMlirLowerer.SafeName(p.Name)) ||
            m.Nodes.Any(n => !ScalarCirctMlirLowerer.SafeName(n.Id)) || !ScalarCirctMlirLowerer.SafeName(m.Name) ||
            m.Nodes.OfType<HwOperationNode>().Any(o => o.ResultType.Width > 64 || o.Opcode is not ("add" or "sub" or "mul" or "and" or "or" or "xor" or "shl32_mask5" or "lshr32_mask5" or "ashr32_mask5" or "shl64_mask6" or "lshr64_mask6" or "ashr64_mask6" or "slt64" or "ult64" or "lt_unsigned" or "clz64" or "ctz64" or "popcount64" or "revbytes64" or "brev8_64" or "eq" or "mux" or "trunc" or "bitcast" or "zext" or "sext")) ||
            m.Nodes.OfType<HwWireNode>().Any(w => w.WireType.Width > 64) || m.Nodes.OfType<HwMuxNode>().Any(x => x.ResultType.Width > 64) ||
            m.Nodes.OfType<HwConstantNode>().Any(x => x.Type.Width > 64) ||
            m.Instances.Any(i => !ScalarCirctMlirLowerer.SafeName(i.Id))) ||
            modules.Values.Select(m => m.Name).Distinct(StringComparer.Ordinal).Count() != modules.Count)
            throw new CirctScalarCandidateException("HWC0712", "Hierarchy exceeds emitter bounds or uses unsafe names.");
        StringBuilder text = new StringBuilder();
        text.AppendLine("// Candidate hierarchy; no RTL equivalence or source proof.");
        text.AppendLine("// canonical-hwir-sha256: " + candidate.CanonicalDigest);
        text.AppendLine("module {");
        foreach (HwModule? m in modules.Values.OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            HwPortContract[] inputs = m.Ports.Where(p => p.Direction == HwPortDirection.Input).OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
            HwPortContract[] outputs = m.Ports.Where(p => p.Direction == HwPortDirection.Output).OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
            if (outputs.Length is < 1 or > 256 || m.Nodes.Any(n => n is not (HwOperationNode or HwMuxNode or HwWireNode or HwConstantNode or HwOutputDriveNode)) ||
                m.Instances.Any(i => modules[i.ModuleReference].Ports.Count(p => p.Direction == HwPortDirection.Output) is < 1 or > 256))
                throw new CirctScalarCandidateException("HWC0712", "Only bounded combinational modules and instances with outputs are supported.");
            Dictionary<string, HwBitVectorType> signalTypes = inputs.ToDictionary(p => p.Name, p => p.Type, StringComparer.Ordinal);
            foreach (HwNode n in m.Nodes)
                if (n is HwOperationNode op) signalTypes.Add(op.Id, op.ResultType);
                else if (n is HwMuxNode mux) signalTypes.Add(mux.Id, mux.ResultType);
                else if (n is HwWireNode wire) signalTypes.Add(wire.Id, wire.WireType);
                else if (n is HwConstantNode constant) signalTypes.Add(constant.Id, constant.Type);
            Dictionary<string, HwInstanceNode> outputsBySignal = new Dictionary<string, HwInstanceNode>(StringComparer.Ordinal);
            foreach (HwInstanceNode inst in m.Instances)
            {
                foreach (HwPortContract? childOutput in modules[inst.ModuleReference].Ports.Where(p => p.Direction == HwPortDirection.Output))
                    outputsBySignal.Add(inst.PortConnections[childOutput.Name], inst);
            }
            Dictionary<string, HwNode> operations = m.Nodes.Where(n => n is HwOperationNode or HwMuxNode).ToDictionary(n => n.Id, StringComparer.Ordinal);
            Dictionary<string, HwConstantNode> constants = m.Nodes.OfType<HwConstantNode>().ToDictionary(n => n.Id, StringComparer.Ordinal);
            Dictionary<string, string> ids = inputs.ToDictionary(p => p.Name, p => "%" + p.Name, StringComparer.Ordinal);
            HashSet<string> reserved = new HashSet<string>(signalTypes.Keys.Concat(m.Nodes.Select(n => n.Id)).Concat(m.Instances.Select(i => i.Id)), StringComparer.Ordinal);
            string Helper(string stem) { while (!reserved.Add(stem)) stem += "_"; return "%" + stem; }
            HashSet<string> active = new HashSet<string>(StringComparer.Ordinal); HashSet<string> done = new HashSet<string>(StringComparer.Ordinal);
            HashSet<string> activeInstances = new HashSet<string>(StringComparer.Ordinal);
            void Emit(string name)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (ids.ContainsKey(name)) return;
                if (done.Contains(name) || !active.Add(name)) throw new CirctScalarCandidateException("HWC0713", "Unresolved or cyclic hierarchy signal.");
                if (outputsBySignal.TryGetValue(name, out HwInstanceNode? inst))
                {
                    HwModule child = modules[inst.ModuleReference];
                    HwPortContract[] childInputs = child.Ports.Where(p => p.Direction == HwPortDirection.Input).OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
                    HwPortContract[] childOutputs = child.Ports.Where(p => p.Direction == HwPortDirection.Output).OrderBy(p => p.Name, StringComparer.Ordinal).ToArray();
                    if (!activeInstances.Add(inst.Id)) throw new CirctScalarCandidateException("HWC0713", "Cyclic hierarchy instance dependency.");
                    foreach (HwPortContract? p in childInputs) Emit(inst.PortConnections[p.Name]);
                    string[] targets = childOutputs.Select(p => Helper(inst.Id + "_result_" + p.Name)).ToArray();
                    string args = string.Join(", ", childInputs.Select(p => $"{p.Name}: {ids[inst.PortConnections[p.Name]]}: i{p.Type.Width}"));
                    text.AppendLine($"    {string.Join(", ", targets)} = hw.instance \"{inst.Id}\" @{child.Name}({args}) -> ({string.Join(", ", childOutputs.Select(p => p.Name + ": i" + p.Type.Width))})");
                    for (int i = 0; i < childOutputs.Length; i++) ids.Add(inst.PortConnections[childOutputs[i].Name], targets[i]);
                    activeInstances.Remove(inst.Id);
                }
                else if (constants.TryGetValue(name, out HwConstantNode? constant))
                {
                    ulong value = Convert.ToUInt64(constant.BitPattern, 2);
                    string result = "%" + name;
                    text.AppendLine($"    {result} = hw.constant {value} : i{constant.Type.Width}");
                    ids.Add(name, result);
                }
                else if (operations.TryGetValue(name, out HwNode? node))
                {
                    (string? opcode, IReadOnlyList<string>? operands, HwBitVectorType? type) = node switch
                    {
                        HwOperationNode op => (op.Opcode, op.Operands, op.ResultType),
                        HwMuxNode mux => ("mux", (IReadOnlyList<string>)new[] { mux.Condition, mux.WhenTrue, mux.WhenFalse }, mux.ResultType),
                        _ => throw new CirctScalarCandidateException("HWC0712", "Unsupported node.")
                    };
                    foreach (string operand in operands) Emit(operand);
                    string[] args = operands.Select(x => ids[x]).ToArray(); string result = "%" + name; int width = type.Width;
                    if (opcode is "add" or "sub" or "mul" or "and" or "or" or "xor")
                        text.AppendLine($"    {result} = comb.{opcode} bin {string.Join(", ", args)} : i{width}");
                    else if (opcode is "shl32_mask5" or "lshr32_mask5" or "ashr32_mask5")
                    {
                        string low = Helper(name + "_amount_low"); string zero = Helper(name + "_amount_zero"); string masked = Helper(name + "_amount");
                        text.AppendLine($"    {low} = comb.extract {args[1]} from 0 : (i32) -> i5");
                        text.AppendLine($"    {zero} = hw.constant 0 : i27");
                        text.AppendLine($"    {masked} = comb.concat {zero}, {low} : i27, i5");
                        string shift = opcode switch { "shl32_mask5" => "shl", "lshr32_mask5" => "shru", _ => "shrs" };
                        text.AppendLine($"    {result} = comb.{shift} bin {args[0]}, {masked} : i32");
                    }
                    else if (opcode is "shl64_mask6" or "lshr64_mask6" or "ashr64_mask6")
                    {
                        string low = Helper(name + "_amount_low"); string zero = Helper(name + "_amount_zero"); string masked = Helper(name + "_amount");
                        text.AppendLine($"    {low} = comb.extract {args[1]} from 0 : (i64) -> i6");
                        text.AppendLine($"    {zero} = hw.constant 0 : i58");
                        text.AppendLine($"    {masked} = comb.concat {zero}, {low} : i58, i6");
                        string shift = opcode switch { "shl64_mask6" => "shl", "lshr64_mask6" => "shru", _ => "shrs" };
                        text.AppendLine($"    {result} = comb.{shift} bin {args[0]}, {masked} : i64");
                    }
                    else if (opcode is "slt64" or "ult64") text.AppendLine($"    {result} = comb.icmp bin {(opcode == "slt64" ? "slt" : "ult")} {args[0]}, {args[1]} : i64");
                    else if (opcode == "lt_unsigned")
                        text.AppendLine($"    {result} = comb.icmp bin ult {args[0]}, {args[1]} : i{signalTypes[operands[0]].Width}");
                    else if (opcode is "clz64" or "ctz64")
                    {
                        string current = args[0]; string count = Helper(name + "_count_zero"); text.AppendLine($"    {count} = hw.constant 0 : i64");
                        int[] stages = [32, 16, 8, 4, 2, 1];
                        for (int stage = 0; stage < stages.Length; stage++)
                        {
                            int amount = stages[stage]; string chunk = Helper(name + "_chunk_" + amount); string zeroChunk = Helper(name + "_chunk_zero_" + amount); string empty = Helper(name + "_chunk_empty_" + amount);
                            int lowBit = opcode == "clz64" ? 64 - amount : 0;
                            text.AppendLine($"    {chunk} = comb.extract {current} from {lowBit} : (i64) -> i{amount}");
                            text.AppendLine($"    {zeroChunk} = hw.constant 0 : i{amount}");
                            text.AppendLine($"    {empty} = comb.icmp bin eq {chunk}, {zeroChunk} : i{amount}");
                            string shiftAmount = Helper(name + "_shift_amount_" + amount); text.AppendLine($"    {shiftAmount} = hw.constant {amount} : i64");
                            string shifted = Helper(name + "_shifted_" + amount); string shiftOpcode = opcode == "clz64" ? "shl" : "shru";
                            text.AppendLine($"    {shifted} = comb.{shiftOpcode} bin {current}, {shiftAmount} : i64");
                            string nextCurrent = Helper(name + "_current_" + amount); text.AppendLine($"    {nextCurrent} = comb.mux bin {empty}, {shifted}, {current} : i64");
                            string increment = Helper(name + "_increment_" + amount); text.AppendLine($"    {increment} = hw.constant {amount} : i64");
                            string zeroIncrement = Helper(name + "_zero_increment_" + amount); text.AppendLine($"    {zeroIncrement} = hw.constant 0 : i64");
                            string addend = Helper(name + "_addend_" + amount); text.AppendLine($"    {addend} = comb.mux bin {empty}, {increment}, {zeroIncrement} : i64");
                            string nextCount = stage == stages.Length - 1 ? result : Helper(name + "_count_" + stage); text.AppendLine($"    {nextCount} = comb.add bin {count}, {addend} : i64");
                            current = nextCurrent; count = nextCount;
                        }
                        string zero64 = Helper(name + "_zero64"); string inputIsZero = Helper(name + "_input_is_zero"); string sixtyFour = Helper(name + "_sixty_four");
                        text.AppendLine($"    {zero64} = hw.constant 0 : i64"); text.AppendLine($"    {inputIsZero} = comb.icmp bin eq {args[0]}, {zero64} : i64"); text.AppendLine($"    {sixtyFour} = hw.constant 64 : i64");
                        string corrected = Helper(name + "_zero_result"); text.AppendLine($"    {corrected} = comb.mux bin {inputIsZero}, {sixtyFour}, {result} : i64");
                        ids.Add(name, corrected); active.Remove(name); done.Add(name); return;
                    }
                    else if (opcode == "popcount64")
                    {
                        string previous = Helper(name + "_count_zero"); text.AppendLine($"    {previous} = hw.constant 0 : i64");
                        for (int bit = 0; bit < 64; bit++)
                        {
                            string extracted = Helper(name + "_bit_" + bit); text.AppendLine($"    {extracted} = comb.extract {args[0]} from {bit} : (i64) -> i1");
                            string zeros = Helper(name + "_bit_fill_" + bit); text.AppendLine($"    {zeros} = hw.constant 0 : i63");
                            string extended = Helper(name + "_bit_extended_" + bit); text.AppendLine($"    {extended} = comb.concat {zeros}, {extracted} : i63, i1");
                            string next = bit == 63 ? result : Helper(name + "_count_" + bit); text.AppendLine($"    {next} = comb.add bin {previous}, {extended} : i64"); previous = next;
                        }
                    }
                    else if (opcode is "revbytes64" or "brev8_64")
                    {
                        List<string> pieces = new List<string>();
                        if (opcode == "revbytes64")
                        {
                            for (int byteIndex = 0; byteIndex < 8; byteIndex++)
                            {
                                string piece = Helper(name + "_byte_" + byteIndex);
                                text.AppendLine($"    {piece} = comb.extract {args[0]} from {byteIndex * 8} : (i64) -> i8");
                                pieces.Add(piece);
                            }
                            text.AppendLine($"    {result} = comb.concat {string.Join(", ", pieces)} : {string.Join(", ", Enumerable.Repeat("i8", pieces.Count))}");
                        }
                        else
                        {
                            for (int byteIndex = 7; byteIndex >= 0; byteIndex--)
                                for (int bitIndex = 0; bitIndex < 8; bitIndex++)
                                {
                                    string piece = Helper(name + "_bit_" + byteIndex + "_" + bitIndex);
                                    text.AppendLine($"    {piece} = comb.extract {args[0]} from {byteIndex * 8 + bitIndex} : (i64) -> i1");
                                    pieces.Add(piece);
                                }
                            text.AppendLine($"    {result} = comb.concat {string.Join(", ", pieces)} : {string.Join(", ", Enumerable.Repeat("i1", pieces.Count))}");
                        }
                    }
                    else if (opcode == "eq") text.AppendLine($"    {result} = comb.icmp bin eq {args[0]}, {args[1]} : i{signalTypes[operands[0]].Width}");
                    else if (opcode == "mux") text.AppendLine($"    {result} = comb.mux bin {args[0]}, {args[1]}, {args[2]} : i{width}");
                    else if (opcode == "trunc") text.AppendLine($"    {result} = comb.extract {args[0]} from 0 : (i{signalTypes[operands[0]].Width}) -> i{width}");
                    else if (opcode == "bitcast") { ids.Add(name, args[0]); active.Remove(name); done.Add(name); return; }
                    else if (opcode is "zext" or "sext")
                    {
                        int inputWidth = signalTypes[operands[0]].Width; int extension = width - inputWidth;
                        string fill = Helper(name + "_fill");
                        if (opcode == "zext") text.AppendLine($"    {fill} = hw.constant 0 : i{extension}");
                        else { string sign = Helper(name + "_sign"); text.AppendLine($"    {sign} = comb.extract {args[0]} from {inputWidth - 1} : (i{inputWidth}) -> i1"); text.AppendLine($"    {fill} = comb.replicate {sign} : (i1) -> i{extension}"); }
                        text.AppendLine($"    {result} = comb.concat {fill}, {args[0]} : i{extension}, i{inputWidth}");
                    }
                    else throw new CirctScalarCandidateException("HWC0712", "Unsupported hierarchy opcode: " + opcode);
                    ids.Add(name, result);
                }
                else throw new CirctScalarCandidateException("HWC0713", "Missing hierarchy signal: " + name);
                active.Remove(name); done.Add(name);
            }
            text.AppendLine($"  hw.module @{m.Name}({string.Join(", ", inputs.Select(p => $"in %{p.Name} : i{p.Type.Width}").Concat(outputs.Select(p => $"out {p.Name} : i{p.Type.Width}")))}) {{");
            string[] outputSignals = outputs.Select(port => m.Nodes.OfType<HwOutputDriveNode>().SingleOrDefault(d => d.OutputPort == port.Name)?.Value ?? port.Name).ToArray();
            foreach (string? signal in outputSignals) Emit(signal);
            text.AppendLine($"    hw.output {string.Join(", ", outputSignals.Select(signal => ids[signal]))} : {string.Join(", ", outputs.Select(port => "i" + port.Type.Width))}");
            text.AppendLine("  }");
        }
        text.AppendLine("}");
        string mlir = text.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
        return new(mlir, Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(mlir))).ToLowerInvariant());
    }
}
