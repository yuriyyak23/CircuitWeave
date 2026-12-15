using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>
/// Real, strictly bounded semantic admission for single-module, 2-state scalar
/// combinational candidates. This is NOT source/RTL equivalence or accepted RTL.
/// Unrecognized constructs are refused (HWI02xx), never silently lowered.
/// </summary>
public sealed class ScalarCombinationalHardwareIrValidator : IHardwareIrValidator
{
    public HwValidationResult Validate(HwDesign design, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        cancellationToken.ThrowIfCancellationRequested();
        List<HwDiagnostic> errors = new List<HwDiagnostic>();
        void Error(string code, string description) =>
            errors.Add(new HwDiagnostic(code, HwDiagnosticSeverity.Error, description));

        HwStructuralPreflightResult structural = new HardwareIrStructuralPreflight().Check(design, cancellationToken);
        if (!structural.WellFormed)
            return new(false, null, structural.Diagnostics);

        if (design.Modules.Count != 1 || design.Evidence is null || design.Evidence.Count != 0 ||
            design.Toolchain.HardwareLanguageProfile != "hwp-scalar-v1" ||
            string.IsNullOrWhiteSpace(design.Toolchain.LanguageVersion) ||
            string.IsNullOrWhiteSpace(design.Toolchain.BackendId))
            Error("HWI0200", "Scalar candidate needs one module, pinned scalar toolchain and no claimed proof.");

        HwModule? module = design.Modules.SingleOrDefault(m => m.Id == design.TopModule);
        if (module is null)
        {
            Error("HWI0200", "Top module must be the only scalar module.");
            return new(false, null, errors);
        }

        if (module.Origin is not { Role: HwSourceRole.Primary } origin ||
            string.IsNullOrWhiteSpace(origin.Repository) ||
            origin.Commit is not { Length: 40 } ||
            !origin.Commit.All(IsLowerHex) ||
            string.IsNullOrWhiteSpace(origin.Path) ||
            string.IsNullOrWhiteSpace(origin.Assembly) ||
            string.IsNullOrWhiteSpace(origin.Type) ||
            string.IsNullOrWhiteSpace(origin.Member) ||
            origin.IdentityDigest is not { Length: 64 } ||
            !origin.IdentityDigest.All(IsLowerHex) ||
            !((origin.Line is null && origin.Column is null) || (origin.Line is > 0 && origin.Column is > 0)))
            Error("HWI0201", "Exact declared primary source origin and identity SHA-256 are required.");

        if (module.ArchitecturalTags is { Count: > 0 } || module.Instances.Count != 0)
            Error("HWI0202", "Instances and architectural tags are outside scalar combinational profile.");

        HwHardwareContract? contract = module.Contract;
        if (contract is null || contract.Kind != HwModuleKind.Combinational ||
            string.IsNullOrWhiteSpace(contract.SemanticId) ||
            contract.Ports is null || contract.Timing is null ||
            contract.Timing.LatencyCycles != 0 || contract.Timing.InitiationInterval != 1 ||
            contract.Timing.ClockDomain is not null ||
            contract.Reset is not null || contract.Memory is not null ||
            contract.Overflow != HwOverflowMode.Wrap || contract.Faults != HwFaultSemantics.None ||
            contract.Ports.Count != module.Ports.Count ||
            !contract.Ports.OrderBy(p => p.Name, StringComparer.Ordinal).SequenceEqual(
                module.Ports.OrderBy(p => p.Name, StringComparer.Ordinal)))
            Error("HWI0203", "Explicit combinational contract, ports, zero latency and wrap semantics required.");

        Dictionary<string, HwBitVectorType> signals = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal);
        HashSet<string> inputPorts = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, HwBitVectorType> outputPorts = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal);

        foreach (HwPortContract? port in module.Ports.OrderBy(p => p.Name, StringComparer.Ordinal))
        {
            if (port.Kind != HwSignalKind.Data || port.Direction == HwPortDirection.InOut ||
                !SafeType(port.Type))
                Error("HWI0204", $"Port '{port.Name}' uses unsupported width, X-state or direction.");
            if (port.Direction == HwPortDirection.Input)
            {
                signals.Add(port.Name, port.Type);
                inputPorts.Add(port.Name);
            }
            else if (port.Direction == HwPortDirection.Output)
                outputPorts.Add(port.Name, port.Type);
        }
        if (inputPorts.Count == 0 || outputPorts.Count == 0)
            Error("HWI0204", "Scalar combinational module requires inputs and explicit outputs.");

        foreach (HwNode? node in module.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal))
        {
            if (node.Origin is { } nodeOrigin &&
                (string.IsNullOrWhiteSpace(nodeOrigin.Repository) ||
                 nodeOrigin.Commit is not { Length: 40 } || !nodeOrigin.Commit.All(IsLowerHex) ||
                 module.Origin is null || nodeOrigin.Repository != module.Origin.Repository ||
                 nodeOrigin.Commit != module.Origin.Commit || nodeOrigin.Assembly != module.Origin.Assembly ||
                 string.IsNullOrWhiteSpace(nodeOrigin.Path) ||
                 string.IsNullOrWhiteSpace(nodeOrigin.Assembly) ||
                 string.IsNullOrWhiteSpace(nodeOrigin.Type) ||
                 string.IsNullOrWhiteSpace(nodeOrigin.Member) ||
                 nodeOrigin.IdentityDigest is not { Length: 64 } || !nodeOrigin.IdentityDigest.All(IsLowerHex) ||
                 !((nodeOrigin.Line is null && nodeOrigin.Column is null) ||
                   (nodeOrigin.Line is > 0 && nodeOrigin.Column is > 0))))
                Error("HWI0201", $"Node '{node.Id}' has an incomplete source origin.");
            switch (node)
            {
                case HwConstantNode c:
                    signals.Add(c.Id, c.Type);
                    if (!SafeType(c.Type))
                        Error("HWI0204", $"Constant '{c.Id}' uses unsupported type.");
                    break;
                case HwOperationNode op:
                    signals.Add(op.Id, op.ResultType);
                    if (!SafeType(op.ResultType))
                        Error("HWI0204", $"Operation '{op.Id}' uses unsupported type.");
                    break;
                case HwRomReadNode rom:
                    signals.Add(rom.Id, rom.ResultType);
                    if (!SafeType(rom.ResultType) || rom.Words.IsDefault ||
                        rom.Words.Length is < 1 or > 256 ||
                        rom.Words.Any(word => word is null || word.Length != rom.ResultType.Width ||
                            word.Any(bit => bit is not ('0' or '1'))))
                        Error("HWI0204", $"ROM read '{rom.Id}' has unsupported result type or table values.");
                    break;
                case HwOutputDriveNode:
                    break;
                default:
                    Error("HWI0202", $"Node '{node.Id}' ({node.GetType().Name}) has no admitted scalar semantics.");
                    break;
            }
        }

        foreach (HwOperationNode? op in module.Nodes.OfType<HwOperationNode>().OrderBy(n => n.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (op.Faults != HwFaultSemantics.None || op.Overflow != HwOverflowMode.Wrap ||
                !SafeType(op.ResultType))
            {
                Error("HWI0205", $"Operation '{op.Id}' requires wrap, no implicit faults and 2-state type.");
                continue;
            }

            if (op.Operands is null || op.Operands.Any(id => !signals.ContainsKey(id)))
            {
                Error("HWI0205", $"Operation '{op.Id}' has unknown operand.");
                continue;
            }

            HwBitVectorType[] operands = op.Operands.Select(id => signals[id]).ToArray();
            bool valid = op.Opcode switch
            {
                "add" or "sub" or "mul" or "and" or "or" or "xor" =>
                    operands.Length == 2 && operands.All(x => x == op.ResultType),
                // Exact, total 32-bit signed quotient semantics used by the
                // pinned Golden DivideWord method. This does not admit 64-bit
                // or generic signed division.
                "divw32_trunc0" => op.ResultType == new HwBitVectorType(32) &&
                    operands.Length == 2 && operands.All(x => x == new HwBitVectorType(32)),
                "divuw32_divzero_ones" => op.ResultType == new HwBitVectorType(32) &&
                    operands.Length == 2 && operands.All(x => x == new HwBitVectorType(32)),
                "shl32_mask5" or "lshr32_mask5" or "ashr32_mask5" => op.ResultType == new HwBitVectorType(32) &&
                    operands.Length == 2 && operands.All(x => x == op.ResultType),
                "shl64_mask6" or "lshr64_mask6" or "ashr64_mask6" =>
                    op.ResultType == new HwBitVectorType(64, HwSignedness.Unsigned) &&
                    operands.Length == 2 && operands.All(x => x == op.ResultType),
                "eq" => operands.Length == 2 && operands[0] == operands[1] &&
                    op.ResultType == new HwBitVectorType(1),
                "lt_signed" or "lt_unsigned" => operands.Length == 2 &&
                    operands[0].Width == operands[1].Width && operands[0].Width > 1 &&
                    operands[0].Signedness == operands[1].Signedness &&
                    operands[0].Signedness == (op.Opcode == "lt_signed"
                        ? HwSignedness.Signed : HwSignedness.Unsigned) &&
                    op.ResultType == new HwBitVectorType(1),
                "mux" => operands.Length == 3 && operands[0] == new HwBitVectorType(1) &&
                    operands[1] == op.ResultType && operands[2] == op.ResultType,
                "not" => operands.Length == 1 && operands[0] == op.ResultType,
                // Truncation preserves the low bits; the destination type owns
                // their interpretation, so unchecked casts may also change signedness.
                "trunc" => operands.Length == 1 &&
                    operands[0].Width > op.ResultType.Width,
                "sext" => operands.Length == 1 &&
                    operands[0].Width < op.ResultType.Width &&
                    operands[0].Signedness == HwSignedness.Signed &&
                    op.ResultType.Signedness == HwSignedness.Signed,
                "zext" => operands.Length == 1 &&
                    operands[0].Width < op.ResultType.Width &&
                    operands[0].Signedness == HwSignedness.Unsigned &&
                    op.ResultType.Signedness == HwSignedness.Unsigned,
                "bitcast" => operands.Length == 1 &&
                    operands[0].Width == op.ResultType.Width,
                _ => false
            };
            if (!valid)
                Error("HWI0205", $"Operation '{op.Id}' has unsupported opcode/width/sign rule '{op.Opcode}'.");
        }

        foreach (HwRomReadNode? rom in module.Nodes.OfType<HwRomReadNode>().OrderBy(n => n.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!signals.TryGetValue(rom.Address, out HwBitVectorType? addressType) ||
                !SafeType(addressType) || addressType.Width > 64 ||
                addressType.Width < 8 && rom.Words.Length > (1 << addressType.Width))
                Error("HWI0205", $"ROM read '{rom.Id}' has unresolved address or exceeds its unsigned address capacity.");
        }

        Dictionary<string, HwOutputDriveNode> drivers = new Dictionary<string, HwOutputDriveNode>(StringComparer.Ordinal);
        foreach (HwOutputDriveNode? drive in module.Nodes.OfType<HwOutputDriveNode>()
            .OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!outputPorts.TryGetValue(drive.OutputPort, out HwBitVectorType? output) ||
                !signals.TryGetValue(drive.Value, out HwBitVectorType? sourceType) ||
                sourceType != output)
                Error("HWI0206", $"Output drive '{drive.Id}' has missing or mismatched port/signal.");
            if (!drivers.TryAdd(drive.OutputPort, drive))
                Error("HWI0206", $"Output port '{drive.OutputPort}' has multiple drivers.");
        }
        foreach (string? port in outputPorts.Keys.Order(StringComparer.Ordinal))
            if (!drivers.ContainsKey(port))
                Error("HWI0206", $"Output port '{port}' is undriven.");

        if (errors.Count != 0) return new(false, null, errors);

        // Only admitted node kinds and fields are encoded; arrays are sorted by stable
        // identities while operand order is preserved (sub and casts are not commutative).
        string canonical = JsonSerializer.Serialize(new
        {
            profile = "CircuitWeave/scalar-candidate/v1",
            design.SchemaVersion,
            design.TopModule,
            design.Toolchain,
            module.Id,
            module.Name,
            module.Origin,
            module.Contract,
            ports = module.Ports.OrderBy(p => p.Name, StringComparer.Ordinal).ToArray(),
            nodes = module.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal).Select(n => n switch
            {
                HwConstantNode c => (object)new { kind = "const", c.Id, c.Type, c.BitPattern, c.Origin },
                HwOperationNode o => new { kind = "op", o.Id, o.Opcode, o.Operands, o.ResultType,
                    o.Overflow, o.Faults, o.Origin },
                HwRomReadNode r => new { kind = "romRead", r.Id, r.Address, r.ResultType, r.Words, r.Origin },
                HwOutputDriveNode d => new { kind = "drive", d.Id, d.OutputPort, d.Value, d.Origin },
                _ => throw new InvalidOperationException("Prevalidated scalar node changed during hashing.")
            }).ToArray()
        });
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)))
            .ToLowerInvariant();
        return new(true, new HwValidatedDesign(design, digest, []), []);
    }

    private static bool IsLowerHex(char c) => c is >= '0' and <= '9' or >= 'a' and <= 'f';

    private static bool SafeType(HwBitVectorType? t) =>
        t is { Width: >= 1 and <= 65536, FourState: false } &&
        t.Signedness is HwSignedness.Unsigned or HwSignedness.Signed;
}
