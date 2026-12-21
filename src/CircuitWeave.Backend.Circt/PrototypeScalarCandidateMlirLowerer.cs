using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Backend;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Backend.Circt;

/// <summary>
/// A bounded MLIR candidate lowered from a Prototype-validated design. It is not
/// a strict admission, canonical HWIR artifact, RTL artifact, or proof.
/// </summary>
public sealed record PrototypeScalarMlirCandidateV1(
    HardwareMlirModule Module,
    string CandidateDesignDigest,
    string Status,
    string SourceRevision,
    IReadOnlyList<string> ProvenanceGaps);

/// <summary>
/// Lowers a small, explicit scalar combinational opcode set from a Prototype
/// candidate. The lowering is selected from typed graph structure, never names.
/// This API has no path to strict HwValidatedDesign or native tool execution.
/// </summary>
public sealed class PrototypeScalarCandidateMlirLowerer
{
    /// <summary>Version of the bounded Prototype-only MLIR lowering contract.</summary>
    public const string ContractVersion = "cw-prototype-scalar-mlir/v2";
    private const int MaxMlirBytes = 64 * 1024;

    /// <summary>
    /// Revalidates a Prototype candidate and lowers its supported scalar graph
    /// to bounded MLIR without granting strict admission or invoking a tool.
    /// </summary>
    /// <param name="candidate">Candidate to revalidate and lower.</param>
    /// <param name="options">Backend options; the explicit backend must be circt-cli.</param>
    /// <param name="cancellationToken">Cancellation token checked during graph validation and emission.</param>
    /// <returns>CandidateOnly MLIR and its output digest.</returns>
    public PrototypeScalarMlirCandidateV1 LowerToMlir(
        HwPrototypeValidatedDesign candidate,
        HardwareBackendOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        if (options.BackendId != "circt-cli")
            Refuse("HWC0700", "Explicit circt-cli backend required.");

        HwDesign design = candidate.Design ??
            throw new CirctScalarCandidateException("HWC0702", "Prototype design is missing.");
        IReadOnlyList<HwModule>? modules = design.Modules;
        if (modules is null || modules.Count != 1)
            Refuse("HWC0702", "Prototype scalar candidate exceeds the single-module resource bound.");
        HwModule module = modules[0] ??
            throw new CirctScalarCandidateException("HWC0702", "Prototype module is missing.");
        IReadOnlyList<HwPortContract>? ports = module.Ports;
        IReadOnlyList<HwNode>? nodes = module.Nodes;
        IReadOnlyList<HwInstanceNode>? instances = module.Instances;
        if (ports is null || nodes is null || instances is null ||
            ports.Count > 16 || nodes.Count > 257)
            Refuse("HWC0702", "Prototype scalar candidate exceeds the fixed graph bounds.");

        // Prototype validation is repeated at this boundary. In particular, do
        // not translate a prototype type into HwValidatedDesign or trust a stale
        // candidate digest supplied by a caller.
        HwPrototypeValidationResult revalidated = new FailClosedHardwareIrValidator()
            .ValidatePrototypeCandidate(design, cancellationToken);
        if (!revalidated.Accepted)
            Refuse("HWC0701", "Prototype candidate was not revalidated or its candidate identity changed.");
        HwPrototypeValidatedDesign current = revalidated.Validated ??
            throw new CirctScalarCandidateException("HWC0701", "Prototype validator returned no candidate.");
        if (
            current.Status != "CandidateOnly" ||
            current.CandidateDesignDigest != candidate.CandidateDesignDigest ||
            !current.ProvenanceGaps.SequenceEqual(candidate.ProvenanceGaps, StringComparer.Ordinal) ||
            candidate.Status != "CandidateOnly")
            Refuse("HWC0701", "Prototype candidate was not revalidated or its candidate identity changed.");

        HwHardwareContract contract = module.Contract ??
            throw new CirctScalarCandidateException("HWC0702", "Prototype hardware contract is missing.");
        if (contract.Kind != HwModuleKind.Combinational ||
            contract.Timing is not { LatencyCycles: 0, InitiationInterval: 1, ClockDomain: null } ||
            contract.Overflow != HwOverflowMode.Wrap || contract.Faults != HwFaultSemantics.None ||
            instances.Count != 0 || module.ClockDomains is { Count: > 0 } ||
            nodes.Any(node => node is not HwOperationNode and not HwConstantNode and not HwOutputDriveNode) ||
            nodes.OfType<HwOutputDriveNode>().Count() != 1 ||
            ports.Count(port => port.Direction == HwPortDirection.Input) is < 1 or > 15 ||
            ports.Count(port => port.Direction == HwPortDirection.Output) != 1 ||
            ports.Select(port => port.Name).Distinct(StringComparer.Ordinal).Count() != ports.Count ||
            ports.Any(port => port.Type.Width > 64 || port.Type.FourState ||
                port.Kind != HwSignalKind.Data || port.ClockDomain is not null) ||
            nodes.OfType<HwOperationNode>().Any(operation => operation.ResultType.Width > 64 ||
                operation.ResultType.FourState || operation.Overflow != HwOverflowMode.Wrap ||
                operation.Faults != HwFaultSemantics.None) ||
            nodes.OfType<HwConstantNode>().Any(constant => constant.Type.Width > 64 ||
                constant.Type.FourState || !IsBitPattern(constant.BitPattern, constant.Type.Width)) ||
            !ScalarCirctMlirLowerer.SafeName(module.Name) ||
            ports.Any(port => !ScalarCirctMlirLowerer.SafeName(port.Name)) ||
            nodes.Any(node => !ScalarCirctMlirLowerer.SafeName(node.Id)))
            Refuse("HWC0702", "Only a bounded, pure combinational scalar candidate is supported.");

        HwPortContract[] inputs = ports.Where(port => port.Direction == HwPortDirection.Input).ToArray();
        HwPortContract output = ports.Single(port => port.Direction == HwPortDirection.Output);
        HwOutputDriveNode drive = nodes.OfType<HwOutputDriveNode>().Single();
        if (inputs.Any(input => input.Type.Width is < 1 or > 64) ||
            output.Type.Width is < 1 or > 64 ||
            drive.OutputPort != output.Name || !ScalarCirctMlirLowerer.SafeName(drive.Id))
            Refuse("HWC0702", "Bounded ordered scalar inputs and one output with an explicit driver are required.");

        Dictionary<string, HwBitVectorType> typeByValue = inputs.ToDictionary(input => input.Name, input => input.Type, StringComparer.Ordinal);
        Dictionary<string, HwConstantNode> constants = new Dictionary<string, HwConstantNode>(StringComparer.Ordinal);
        Dictionary<string, HwOperationNode> operations = new Dictionary<string, HwOperationNode>(StringComparer.Ordinal);
        HashSet<string> allNames = new HashSet<string>(inputs.Select(input => input.Name), StringComparer.Ordinal) { output.Name };
        foreach (HwNode node in nodes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!allNames.Add(node.Id))
                Refuse("HWC0703", "Port and node SSA names must be distinct.");
            switch (node)
            {
                case HwConstantNode constant:
                    constants.Add(constant.Id, constant);
                    typeByValue.Add(constant.Id, constant.Type);
                    break;
                case HwOperationNode operation:
                    if (operation.Opcode is not ("trunc" or "zext" or "bitcast" or "and" or "or" or
                        "shl32_mask5" or "ashr32_mask5"))
                        Refuse("HWC0704", $"Unsupported comb opcode {operation.Opcode}.");
                    operations.Add(operation.Id, operation);
                    typeByValue.Add(operation.Id, operation.ResultType);
                    break;
                case HwOutputDriveNode:
                    break;
                default:
                    Refuse("HWC0702", "Prototype scalar graph contains an unsupported node kind.");
                    break;
            }
        }

        // Check the entire graph and output cone. Unused computation is not
        // silently emitted or discarded from this bounded candidate translation.
        HashSet<string> reachable = new HashSet<string>(StringComparer.Ordinal);
        List<HwOperationNode> sorted = new List<HwOperationNode>();
        HashSet<string> active = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> completed = new HashSet<string>(StringComparer.Ordinal);
        void Visit(string id)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (active.Contains(id)) Refuse("HWC0703", "Combinational cycle in Prototype graph.");
            if (!typeByValue.TryGetValue(id, out HwBitVectorType? type))
                Refuse("HWC0703", $"Unbound signal {id}.");
            if (!reachable.Add(id)) return;
            if (!operations.TryGetValue(id, out HwOperationNode? operation)) return;
            active.Add(id);
            ValidateOperation(operation, typeByValue);
            foreach (string operand in operation.Operands) Visit(operand);
            active.Remove(id);
            if (completed.Add(id)) sorted.Add(operation);
        }
        if (!typeByValue.TryGetValue(drive.Value, out HwBitVectorType? drivenType) ||
            !SameType(drivenType, output.Type))
            Refuse("HWC0703", "Output value type does not match the output port.");
        Visit(drive.Value);
        if (reachable.Count != typeByValue.Count)
            Refuse("HWC0703", "Prototype graph contains a disconnected input or dead value.");

        StringBuilder text = new();
        text.AppendLine("// CircuitWeave Prototype candidate MLIR; not strict admission or accepted RTL.");
        text.AppendLine($"// prototype-candidate-design-sha256: {candidate.CandidateDesignDigest}");
        text.AppendLine("module {");
        string inputSignature = string.Join(", ", inputs.Select(input =>
            $"in %{input.Name} : i{input.Type.Width}"));
        text.AppendLine($"  hw.module @{module.Name}({inputSignature}, out {output.Name} : i{output.Type.Width}) {{");

        Dictionary<string, string> emitted = inputs.ToDictionary(input => input.Name, input => "%" + input.Name, StringComparer.Ordinal);
        HashSet<string> usedSsaNames = new HashSet<string>(allNames, StringComparer.Ordinal);
        string Helper(string stem)
        {
            string value = stem;
            while (!usedSsaNames.Add(value)) value += "_";
            return "%" + value;
        }

        foreach (HwConstantNode constant in constants.Values.OrderBy(node => node.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            ulong bits = Convert.ToUInt64(constant.BitPattern, 2);
            text.AppendLine($"    %{constant.Id} = hw.constant {bits.ToString(CultureInfo.InvariantCulture)} : i{constant.Type.Width}");
            emitted.Add(constant.Id, "%" + constant.Id);
        }

        foreach (HwOperationNode operation in sorted)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string[] args = operation.Operands.Select(id => emitted.TryGetValue(id, out string? value)
                ? value : throw new CirctScalarCandidateException("HWC0703", $"Missing value for {id}.")).ToArray();
            int width = operation.ResultType.Width;
            string valueId = "%" + operation.Id;
            switch (operation.Opcode)
            {
                case "bitcast":
                    // CIRCT integer types are signless; a same-width signedness
                    // reinterpretation changes no bits and is represented as an alias.
                    emitted.Add(operation.Id, args[0]);
                    continue;
                case "trunc":
                    text.AppendLine($"    {valueId} = comb.extract {args[0]} from 0 : (i{typeByValue[operation.Operands[0]].Width}) -> i{width}");
                    break;
                case "zext":
                {
                    int sourceWidth = typeByValue[operation.Operands[0]].Width;
                    int extensionWidth = width - sourceWidth;
                    string zeros = Helper(operation.Id + "_zeros");
                    text.AppendLine($"    {zeros} = hw.constant 0 : i{extensionWidth}");
                    text.AppendLine($"    {valueId} = comb.concat {zeros}, {args[0]} : i{extensionWidth}, i{sourceWidth}");
                    break;
                }
                case "and":
                    text.AppendLine($"    {valueId} = comb.and bin {string.Join(", ", args)} : i{width}");
                    break;
                case "or":
                    text.AppendLine($"    {valueId} = comb.or bin {string.Join(", ", args)} : i{width}");
                    break;
                case "shl32_mask5":
                case "ashr32_mask5":
                {
                    string low = Helper(operation.Id + "_amount_low");
                    string zero = Helper(operation.Id + "_amount_zero");
                    string masked = Helper(operation.Id + "_amount");
                    text.AppendLine($"    {low} = comb.extract {args[1]} from 0 : (i32) -> i5");
                    text.AppendLine($"    {zero} = hw.constant 0 : i27");
                    text.AppendLine($"    {masked} = comb.concat {zero}, {low} : i27, i5");
                    string shiftOpcode = operation.Opcode == "shl32_mask5" ? "shl" : "shrs";
                    text.AppendLine($"    {valueId} = comb.{shiftOpcode} bin {args[0]}, {masked} : i32");
                    break;
                }
                default:
                    Refuse("HWC0704", $"Unsupported comb opcode {operation.Opcode}.");
                    break;
            }
            emitted.Add(operation.Id, valueId);
        }

        if (!emitted.TryGetValue(drive.Value, out string? result))
            Refuse("HWC0703", "Missing explicit output value.");
        text.AppendLine($"    hw.output {result} : i{output.Type.Width}");
        text.AppendLine("  }");
        text.AppendLine("}");
        string mlir = text.ToString().Replace("\r\n", "\n", StringComparison.Ordinal);
        byte[] bytes = Encoding.UTF8.GetBytes(mlir);
        if (bytes.Length is 0 or > MaxMlirBytes)
            Refuse("HWC0702", "Prototype MLIR exceeds the fixed output bound.");
        string digest = Convert.ToHexStringLower(SHA256.HashData(bytes));
        return new PrototypeScalarMlirCandidateV1(
            new HardwareMlirModule(mlir, digest),
            candidate.CandidateDesignDigest,
            "CandidateOnly",
            "NotEstablished",
            current.ProvenanceGaps.ToArray());
    }

    private static void ValidateOperation(
        HwOperationNode operation,
        IReadOnlyDictionary<string, HwBitVectorType> types)
    {
        foreach (string operandId in operation.Operands)
            if (!types.TryGetValue(operandId, out HwBitVectorType? operandType) || operandType.FourState)
                Refuse("HWC0703", $"Operation {operation.Id} has a missing or four-state operand.");

        HwBitVectorType result = operation.ResultType;
        switch (operation.Opcode)
        {
            case "bitcast":
                if (operation.Operands.Count != 1 ||
                    types[operation.Operands[0]].Width != result.Width)
                    Refuse("HWC0704", "bitcast must preserve the scalar bit width.");
                break;
            case "zext":
                if (operation.Operands.Count != 1 ||
                    types[operation.Operands[0]].Signedness != HwSignedness.Unsigned ||
                    result.Signedness != HwSignedness.Unsigned ||
                    types[operation.Operands[0]].Width >= result.Width)
                    Refuse("HWC0704", "zext requires an unsigned, strictly widening scalar.");
                break;
            case "trunc":
                if (operation.Operands.Count != 1 ||
                    types[operation.Operands[0]].Width <= result.Width)
                    Refuse("HWC0704", "trunc requires a strictly narrowing scalar.");
                break;
            case "and":
                if (operation.Operands.Count != 2 ||
                    !SameType(types[operation.Operands[0]], types[operation.Operands[1]]) ||
                    !SameType(types[operation.Operands[0]], result))
                    Refuse("HWC0704", "and operands and result must have the same scalar type.");
                break;
            case "or":
                if (operation.Operands.Count != 2 ||
                    !SameType(types[operation.Operands[0]], types[operation.Operands[1]]) ||
                    !SameType(types[operation.Operands[0]], result))
                    Refuse("HWC0704", "or operands and result must have the same scalar type.");
                break;
            case "shl32_mask5":
            case "ashr32_mask5":
                if (operation.Operands.Count != 2 ||
                    types[operation.Operands[0]].Width != 32 ||
                    types[operation.Operands[1]].Width != 32 ||
                    result.Width != 32 ||
                    types[operation.Operands[0]].FourState ||
                    types[operation.Operands[1]].FourState ||
                    result.FourState ||
                    !SameType(types[operation.Operands[0]], result))
                    Refuse("HWC0704", "32-bit masked shifts require two 32-bit operands and a matching 32-bit result.");
                break;
            default:
                Refuse("HWC0704", $"Unsupported comb opcode {operation.Opcode}.");
                break;
        }
    }

    private static bool SameType(HwBitVectorType left, HwBitVectorType right) =>
        left.Width == right.Width && left.Signedness == right.Signedness && left.FourState == right.FourState;

    private static bool IsBitPattern(string value, int width) =>
        value is not null && value.Length == width && value.All(bit => bit is '0' or '1');

    [DoesNotReturn]
    private static void Refuse(string code, string reason) =>
        throw new CirctScalarCandidateException(code, reason);
}
