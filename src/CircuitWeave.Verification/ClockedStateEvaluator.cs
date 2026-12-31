using System.Collections.Immutable;
using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Verification;

/// <summary>Bounded evaluator for a single shared-control per-register-reset clocked module.</summary>
public sealed class ClockedStateEvaluator
{
    private readonly ImmutableArray<HwNode> _nodes;
    private readonly ImmutableArray<HwRegisterNode> _registers;
    private readonly ImmutableDictionary<string, string> _outputRegisterIds;

    private ClockedStateEvaluator(string sha, HwSourceOrigin origin, string semanticId,
        ImmutableDictionary<string, HwBitVectorType> inputs,
        ImmutableDictionary<string, HwBitVectorType> outputs,
        ImmutableArray<HwNode> nodes, ImmutableArray<HwRegisterNode> registers,
        ImmutableDictionary<string, string> outputRegisterIds)
    {
        HwirSha256 = sha;
        SemanticId = semanticId;
        Origin = origin;
        InputTypes = inputs;
        OutputTypes = outputs;
        _nodes = nodes;
        _registers = registers;
        _outputRegisterIds = outputRegisterIds;
    }

    public string HwirSha256 { get; }
    public string SemanticId { get; }
    public HwSourceOrigin Origin { get; }
    public ImmutableDictionary<string, HwBitVectorType> InputTypes { get; }
    public ImmutableDictionary<string, HwBitVectorType> OutputTypes { get; }

    public static ClockedStateEvaluator Open(ReadOnlyMemory<byte> hwir, string expectedSha256,
        CancellationToken token = default)
    {
        try
        {
            token.ThrowIfCancellationRequested();
            if (hwir.IsEmpty || string.IsNullOrWhiteSpace(expectedSha256)) Refuse("HWV1300", "HWIR bytes and a raw SHA-256 pin are required.");
            byte[] copy = hwir.ToArray();
            string sha = Convert.ToHexStringLower(SHA256.HashData(copy));
            if (!string.Equals(sha, expectedSha256, StringComparison.Ordinal)) Refuse("HWV1301", "Raw HWIR SHA-256 does not match the supplied pin.");
            var serializer = new CanonicalHwirSerializer();
            HwDesign design = serializer.Deserialize(copy);
            token.ThrowIfCancellationRequested();
            if (design.Modules.Count != 1 || design.TopModule != design.Modules[0].Id) Refuse("HWV1302", "Exactly one top-level module is required.");
            HwValidationResult validated = new FailClosedHardwareIrValidator().Validate(design, token);
            if (!validated.Accepted || validated.Validated is null) Refuse("HWV1303", "Strict HWIR validation refused the design.");
            byte[] canonical = serializer.Serialize(validated.Validated);
            if (!copy.AsSpan().SequenceEqual(canonical)) Refuse("HWV1304", "HWIR bytes are not the strict canonical roundtrip.");
            HwModule module = validated.Validated.Design.Modules[0];
            if (module.Contract is not { Kind: HwModuleKind.Clocked, Faults: HwFaultSemantics.None, Overflow: HwOverflowMode.Wrap } contract ||
                design.Toolchain.HardwareLanguageProfile != HwClockedProfiles.PerRegisterReset ||
                contract.Reset is not { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh, Value: "" } ||
                module.Origin is null || module.Ports is null || module.Nodes is null || module.Instances.Count != 0)
                Refuse("HWV1305", "Design must be a pinned, no-fault PerRegisterReset module without instances.");
            var reset = module.Contract!.Reset!;
            var clocks = module.Ports.Where(p => p.Kind == HwSignalKind.Clock && p.Direction == HwPortDirection.Input).ToArray();
            var resets = module.Ports.Where(p => p.Kind == HwSignalKind.Reset && p.Direction == HwPortDirection.Input).ToArray();
            var registers = module.Nodes.OfType<HwRegisterNode>().ToArray();
            var drives = module.Nodes.OfType<HwOutputDriveNode>().ToArray();
            if (module.Nodes.Any(n => n is not (HwConstantNode or HwOperationNode or HwMuxNode or HwRegisterNode or HwOutputDriveNode)))
                Refuse("HWV130A", "Only scalar combinational nodes, registers, and output drives are supported.");
            if (clocks.Length != 1 || resets.Length != 1 || resets[0].Name != reset.Signal || registers.Length == 0 ||
                module.ClockDomains is not [{ Edge: HwClockEdge.Rising }] ||
                registers.Any(r => r.Reset is null || r.Reset.Signal != reset.Signal || r.Enable is null || r.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold) ||
                registers.Select(r => r.Enable!).Distinct(StringComparer.Ordinal).Count() != 1)
                Refuse("HWV1306", "One common clock, synchronous reset, and reset-dominant enable are required.");
            string enable = registers[0].Enable!;
            var enablePorts = module.Ports.Where(p => p.Name == enable && p.Direction == HwPortDirection.Input && p.Kind == HwSignalKind.Data && p.Type == new HwBitVectorType(1)).ToArray();
            if (enablePorts.Length != 1 || clocks[0].Type != new HwBitVectorType(1) || resets[0].Type != new HwBitVectorType(1)) Refuse("HWV1307", "Shared control ports are absent or mistyped.");
            var outputPorts = module.Ports.Where(p => p.Direction == HwPortDirection.Output && p.Kind == HwSignalKind.Data).ToArray();
            if (module.Ports.Any(p => p.Direction == HwPortDirection.InOut ||
                p.Direction == HwPortDirection.Input && p.Kind is not (HwSignalKind.Data or HwSignalKind.Clock or HwSignalKind.Reset) ||
                p.Direction == HwPortDirection.Output && p.Kind != HwSignalKind.Data)) Refuse("HWV130B", "All ports must be data, one clock, or one reset with supported directions.");
            if (outputPorts.Length != registers.Length || drives.Length != outputPorts.Length ||
                drives.Select(d => d.OutputPort).Distinct(StringComparer.Ordinal).Count() != drives.Length ||
                drives.Select(d => d.Value).Distinct(StringComparer.Ordinal).Count() != drives.Length ||
                drives.Any(d => !registers.Any(r => r.Id == d.Value))) Refuse("HWV1308", "Every register must drive exactly one unique output port.");
            var outTypes = outputPorts.ToImmutableDictionary(p => p.Name, p => p.Type, StringComparer.Ordinal);
            var outRegs = drives.ToImmutableDictionary(d => d.OutputPort, d => d.Value, StringComparer.Ordinal);
            if (outTypes.Count != outRegs.Count || outputPorts.Any(p => registers.Single(r => r.Id == outRegs[p.Name]).Type != p.Type)) Refuse("HWV1309", "Output and register types differ.");
            var inputPorts = module.Ports.Where(p => p.Direction == HwPortDirection.Input && p.Kind == HwSignalKind.Data && p.Name != enable).ToArray();
            if (inputPorts.Any(p => !ValidType(p.Type)) || outputPorts.Any(p => !ValidType(p.Type)) || registers.Any(r => !ValidType(r.Type))) Refuse("HWV1310", "Only bounded two-state scalar ports and registers are supported.");
            token.ThrowIfCancellationRequested();
            var inputs = inputPorts.ToImmutableDictionary(p => p.Name, p => p.Type, StringComparer.Ordinal);
            var ordered = TopologicalOrder(ImmutableArray.CreateRange(module.Nodes), inputs.Keys, outRegs.Values, token);
            return new ClockedStateEvaluator(sha, module.Origin, module.Contract!.SemanticId, inputs, outTypes,
                ordered.ToImmutableArray(), ImmutableArray.CreateRange(registers), outRegs);
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidDataException) { throw; }
        catch (Exception e) when (e is FormatException or ArgumentException or InvalidOperationException or OverflowException or HwScalarEvaluationException)
        { throw new InvalidDataException("Clocked HWIR refused: " + e.Message, e); }
    }

    public ImmutableDictionary<string, ulong> Evaluate(IReadOnlyDictionary<string, ulong> state,
        IReadOnlyDictionary<string, ulong> inputs, bool enabled, bool reset, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(inputs);
        try
        {
            CheckKeys(state, OutputTypes, "state");
            CheckKeys(inputs, InputTypes, "inputs");
            foreach (var item in state) CheckBits(item.Value, OutputTypes[item.Key]);
            foreach (var item in inputs) CheckBits(item.Value, InputTypes[item.Key]);
            var registerById = _registers.ToDictionary(r => r.Id, StringComparer.Ordinal);
            var values = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal);
            foreach (var port in InputTypes) values.Add(port.Key, new(port.Value, new BigInteger(inputs[port.Key])));
            foreach (var pair in _outputRegisterIds)
            {
                var reg = registerById[pair.Value];
                values[reg.Id] = new(reg.Type, new BigInteger(state[pair.Key]));
            }
            foreach (HwNode node in _nodes)
            {
                token.ThrowIfCancellationRequested();
                if (values.ContainsKey(node.Id)) continue;
                switch (node)
                {
                    case HwConstantNode c:
                        values.Add(c.Id, new(c.Type, ParseBits(c.BitPattern)));
                        break;
                    case HwOperationNode op:
                        values.Add(op.Id, HwScalarReferenceEvaluator.Evaluate(op, op.Operands.Select(x => Get(values, x)).ToArray()));
                        break;
                    case HwMuxNode mux:
                        var selector = Get(values, mux.Condition);
                        if (selector.Type != new HwBitVectorType(1)) Refuse("HWV1311", "Mux selector is not one bit.");
                        values.Add(mux.Id, Get(values, selector.Bits.IsZero ? mux.WhenFalse : mux.WhenTrue));
                        break;
                    case HwWireNode:
                        Refuse("HWV1312", "Undriven wire is not executable in this profile.");
                        break;
                    case HwRegisterNode:
                    case HwOutputDriveNode:
                        break;
                    default:
                        Refuse("HWV1313", "RAM, ROM, assertions, channels, and unknown nodes are unsupported.");
                        break;
                }
            }
            var result = ImmutableDictionary.CreateBuilder<string, ulong>(StringComparer.Ordinal);
            foreach (var pair in _outputRegisterIds)
            {
                token.ThrowIfCancellationRequested();
                var reg = registerById[pair.Value];
                ulong next;
                if (reset) next = ToUlong(ParseBits(reg.Reset!.Value));
                else if (!enabled) next = state[pair.Key];
                else next = ToUlong(Get(values, reg.NextValue).Bits);
                result.Add(pair.Key, next);
            }
            return result.ToImmutable();
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidDataException) { throw; }
        catch (Exception e) when (e is KeyNotFoundException or ArgumentException or InvalidOperationException or OverflowException or HwScalarEvaluationException)
        { throw new InvalidDataException("Clocked transition refused: " + e.Message, e); }
    }

    private static IEnumerable<HwNode> TopologicalOrder(ImmutableArray<HwNode> nodes,
        IEnumerable<string> inputs, IEnumerable<string> registers, CancellationToken token)
    {
        var byId = nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        var inputSet = inputs.ToHashSet(StringComparer.Ordinal);
        var registerSet = registers.ToHashSet(StringComparer.Ordinal);
        var indegree = new Dictionary<string, int>(StringComparer.Ordinal);
        var users = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (HwNode n in nodes)
        {
            token.ThrowIfCancellationRequested();
            var deps = Dependencies(n).Distinct(StringComparer.Ordinal).Where(d => !inputSet.Contains(d) && !registerSet.Contains(d)).ToArray();
            indegree[n.Id] = deps.Length;
            foreach (string d in deps)
            {
                if (!byId.ContainsKey(d)) Refuse("HWV1314", $"Graph dependency '{d}' is unresolved.");
                if (!users.TryGetValue(d, out var list)) users[d] = list = new();
                list.Add(n.Id);
            }
        }
        var ready = new SortedSet<string>(indegree.Where(p => p.Value == 0).Select(p => p.Key), StringComparer.Ordinal);
        var ordered = new List<HwNode>(nodes.Length);
        while (ready.Count != 0)
        {
            token.ThrowIfCancellationRequested();
            string id = ready.Min!; ready.Remove(id); ordered.Add(byId[id]);
            if (users.TryGetValue(id, out var list)) foreach (string user in list) if (--indegree[user] == 0) ready.Add(user);
        }
        if (ordered.Count != nodes.Length) Refuse("HWV1315", "Combinational graph contains a cycle.");
        return ordered;
    }

    private static IEnumerable<string> Dependencies(HwNode n) => n switch
    {
        HwOperationNode op => op.Operands,
        HwMuxNode mux => new[] { mux.Condition, mux.WhenTrue, mux.WhenFalse },
        HwRegisterNode reg => new[] { reg.NextValue },
        HwOutputDriveNode drive => new[] { drive.Value },
        _ => Array.Empty<string>()
    };
    private static HwScalarValue Get(Dictionary<string, HwScalarValue> values, string id) => values.TryGetValue(id, out var value) ? value : throw new InvalidDataException($"Unresolved evaluated value '{id}'.");
    private static void CheckKeys<T>(IReadOnlyDictionary<string, T> actual, ImmutableDictionary<string, HwBitVectorType> expected, string kind)
    {
        if (actual.Count != expected.Count || actual.Keys.Any(key => !expected.ContainsKey(key)))
            Refuse("HWV1316", $"{kind} keys must exactly match the declared interface.");
    }
    private static void CheckBits(ulong value, HwBitVectorType type)
    { if (type.Width < 64 && value >= (1UL << type.Width)) Refuse("HWV1317", "Value does not fit its declared width."); }
    private static BigInteger ParseBits(string bits)
    { if (bits.Length is < 1 or > 64 || bits.Any(c => c is not ('0' or '1'))) Refuse("HWV1318", "Bit pattern is malformed or wider than the scalar API."); return new BigInteger(Convert.ToUInt64(bits, 2)); }
    private static ulong ToUlong(BigInteger bits) => bits < 0 || bits > ulong.MaxValue ? throw new InvalidDataException("Transition result exceeds the scalar API width.") : (ulong)bits;
    private static bool ValidType(HwBitVectorType t) => t is { Width: >= 1 and <= 64, FourState: false } && t.Signedness is HwSignedness.Signed or HwSignedness.Unsigned;
    private static void Refuse(string code, string reason) => throw new InvalidDataException(code + ": " + reason);
}
