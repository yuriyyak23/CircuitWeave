using System.Collections.ObjectModel;
using System.Globalization;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Components;

/// <summary>
/// Explicit-context host DSL for static, unsigned, 2-state combinational graphs.
/// The parameterless-context legacy entry points refuse instead of inventing a
/// thread-local/current builder.
/// </summary>
public static class Hw
{
    public static HwBitVectorType Bits(int width, bool signed = false) =>
        width is >= 1 and <= 65536
            ? new(width, signed ? HwSignedness.Signed : HwSignedness.Unsigned)
            : throw new HwElaborationException(HwElaborationCodes.TypeMismatch, "Width must be 1..65536.");

    public static HwModule Module(string name, Action<HwModuleBuilder> describe) =>
        throw new HwElaborationException(HwElaborationCodes.Context,
            "Module creation needs an explicit IHardwareBuildContext.");

    public static HwModule Module(IHardwareBuildContext context, string name,
        Action<HwModuleBuilder> describe)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(describe);
        HwModuleBuilder builder = context.CreateModule(name);
        describe(builder);
        return context.Seal(builder);
    }

    public static HwExpr<T> Const<T>(ulong value) where T : IHwBits =>
        throw new HwElaborationException(HwElaborationCodes.Context,
            "Literal construction requires an explicit HwModuleBuilder.");

    public static HwExpr<T> Const<T>(HwModuleBuilder builder, ulong value) where T : IHwBits =>
        (builder ?? throw new ArgumentNullException(nameof(builder))).Constant<T>(value);

    public static HwExpr<T> Read<T>(HwPort<T> source) where T : IHwBits =>
        (source?.Owner ?? throw new HwElaborationException(HwElaborationCodes.Context,
            "Input token has no builder owner.")).Read(source);

    public static HwExpr<T> Add<T>(HwExpr<T> a, HwExpr<T> b) where T : IHwBits =>
        Owner(a).Binary("add", a, b);
    public static HwExpr<T> Sub<T>(HwExpr<T> a, HwExpr<T> b) where T : IHwBits =>
        Owner(a).Binary("sub", a, b);
    public static HwExpr<T> And<T>(HwExpr<T> a, HwExpr<T> b) where T : IHwBits =>
        Owner(a).Binary("and", a, b);
    public static HwExpr<T> Or<T>(HwExpr<T> a, HwExpr<T> b) where T : IHwBits =>
        Owner(a).Binary("or", a, b);

    public static HwExpr<T> Mux<T>(HwExpr<U1> selector, HwExpr<T> yes, HwExpr<T> no)
        where T : IHwBits => Owner(yes).Mux(selector, yes, no);

    public static HwExpr<TOut> Bitcast<TIn, TOut>(HwExpr<TIn> input)
        where TIn : IHwBits where TOut : IHwBits =>
        Owner(input).Convert<TIn, TOut>("bitcast", input, sameWidth: true);

    // Portable v0.1 operations have no offset-bearing slice node.
    // A low-zero slice is exactly 'trunc'; all nonzero offsets are refused.
    public static HwExpr<TOut> Slice<TIn, TOut>(HwExpr<TIn> input, int high, int low)
        where TIn : IHwBits where TOut : IHwBits =>
        Owner(input).Slice<TIn, TOut>(input, high, low);

    public static HwExpr<TOut> ZeroExtend<TIn, TOut>(HwExpr<TIn> input)
        where TIn : IHwBits where TOut : IHwBits =>
        Owner(input).Convert<TIn, TOut>("zext", input, sameWidth: false);

    public static HwExpr<TOut> SignExtend<TIn, TOut>(HwExpr<TIn> input)
        where TIn : IHwBits where TOut : IHwBits =>
        throw new HwElaborationException(HwElaborationCodes.UnsupportedConversion,
            "IHwBits markers carry unsigned widths only; signed source provenance is required.");

    private static HwModuleBuilder Owner<T>(HwExpr<T>? value) where T : IHwBits =>
        value?.Owner ?? throw new HwElaborationException(HwElaborationCodes.Context,
            "Expression is unbound to a module builder.");
}

public sealed class HwModuleBuilder
{
    private readonly Dictionary<string, HwPortContract> _ports = new(StringComparer.Ordinal);
    private readonly Dictionary<string, object> _portTokens = new(StringComparer.Ordinal);
    private readonly Dictionary<string, HwBitVectorType> _signals = new(StringComparer.Ordinal);
    private readonly HashSet<object> _expressions = new(ReferenceEqualityComparer.Instance);
    private readonly List<HwNode> _nodes = [];
    private readonly List<HwInstance> _instances = [];
    private readonly Dictionary<HwInstance, SortedDictionary<string, string>> _bindings =
        new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<string, HwModule> _childModules = new(StringComparer.Ordinal);
    private readonly HashSet<string> _instanceNames = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _drivers = new(StringComparer.Ordinal);
    private int _sequence;
    private bool _sealed;

    internal HwBuildContext Context { get; }
    public string Name { get; }

    internal HwModuleBuilder(HwBuildContext context, string name)
    {
        Context = context;
        Name = name;
    }

    internal static void ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 128 ||
            !(name[0] is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or '_') ||
            name.Skip(1).Any(c => !(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z'
                or >= '0' and <= '9' or '_')))
            throw new HwElaborationException(HwElaborationCodes.InvalidName,
                $"Identifier '{name}' must be a 1..128 character ASCII hardware identifier.");
    }

    private void RequireOpen()
    {
        if (_sealed)
            throw new HwElaborationException(HwElaborationCodes.Frozen,
                $"Module '{Name}' is already sealed.");
    }

    private static HwBitVectorType TypeOf<T>() where T : IHwBits
    {
        int width = T.Width;
        if (width is < 1 or > 65536)
            throw new HwElaborationException(HwElaborationCodes.TypeMismatch,
                $"Invalid typed width {width}; expected 1..65536.");
        return new HwBitVectorType(width, HwSignedness.Unsigned);
    }

    private string NextId()
    {
        RequireOpen();
        if (_nodes.Count + _instances.Count >= Context.Capabilities.MaxNodes)
            throw new HwElaborationException(HwElaborationCodes.Budget,
                $"MaxNodes {Context.Capabilities.MaxNodes} exceeded in '{Name}'.");
        return "$n" + (++_sequence).ToString("D8", CultureInfo.InvariantCulture);
    }

    private void AddPort(string name, HwPortDirection direction, HwBitVectorType type)
    {
        RequireOpen();
        ValidateName(name);
        if (_ports.ContainsKey(name) || _instanceNames.Contains(name))
            throw new HwElaborationException(HwElaborationCodes.DuplicateSymbol,
                $"Duplicate port/instance name '{name}'.");
        _ports.Add(name, new HwPortContract(name, direction, type));
        if (direction == HwPortDirection.Input)
            _signals.Add(name, type);
    }

    public HwPort<T> Input<T>(string name) where T : IHwBits
    {
        AddPort(name, HwPortDirection.Input, TypeOf<T>());
        HwPort<T> port = new HwPort<T>(name, HwPortDirection.Input, name) { Owner = this };
        _portTokens.Add(name, port);
        return port;
    }

    public HwPort<T> Output<T>(string name) where T : IHwBits
    {
        AddPort(name, HwPortDirection.Output, TypeOf<T>());
        HwPort<T> port = new HwPort<T>(name, HwPortDirection.Output, name) { Owner = this };
        _portTokens.Add(name, port);
        return port;
    }

    private void RequirePort<T>(HwPort<T>? port, HwPortDirection direction) where T : IHwBits
    {
        RequireOpen();
        if (port is null || !ReferenceEquals(port.Owner, this) ||
            !_portTokens.TryGetValue(port.Name, out object? registered) ||
            !ReferenceEquals(registered, port) || port.Direction != direction ||
            !_ports.TryGetValue(port.Name, out HwPortContract? contract) ||
            contract.Direction != direction || contract.Type != TypeOf<T>() ||
            port.NodeId != port.Name)
            throw new HwElaborationException(HwElaborationCodes.Context,
                "Forged, foreign, mutated or wrong-direction port token.");
    }

    public HwExpr<T> Read<T>(HwPort<T> input) where T : IHwBits
    {
        RequirePort(input, HwPortDirection.Input);
        return NewExpr<T>(input.NodeId);
    }

    private HwExpr<T> NewExpr<T>(string id) where T : IHwBits
    {
        HwExpr<T> result = new HwExpr<T>(id) { Owner = this };
        _expressions.Add(result);
        return result;
    }

    internal void RequireExpr<T>(HwExpr<T>? expr) where T : IHwBits
    {
        RequireOpen();
        if (expr is null || !ReferenceEquals(expr.Owner, this) ||
            !_expressions.Contains(expr) ||
            !_signals.TryGetValue(expr.NodeId, out HwBitVectorType? type) || type != TypeOf<T>())
            throw new HwElaborationException(HwElaborationCodes.DanglingSignal,
                "Foreign, dangling, fabricated or mismatched expression token.");
    }

    internal HwExpr<T> Constant<T>(ulong value) where T : IHwBits
    {
        HwBitVectorType type = TypeOf<T>();
        RequireOpen();
        if (type.Width < 64 && (value >> type.Width) != 0)
            throw new HwElaborationException(HwElaborationCodes.TypeMismatch,
                "Constant exceeds its declared unsigned width.");
        string id = NextId();
        char[] bits = new char[type.Width];
        for (int i = 0; i < bits.Length; i++)
        {
            int bit = type.Width - 1 - i;
            bits[i] = bit >= 64 ? '0' : ((value >> bit) & 1UL) != 0 ? '1' : '0';
        }
        _nodes.Add(new HwConstantNode(id, type, new string(bits)));
        _signals.Add(id, type);
        return NewExpr<T>(id);
    }

    internal HwExpr<T> Binary<T>(string opcode, HwExpr<T> a, HwExpr<T> b) where T : IHwBits
    {
        RequireExpr(a);
        RequireExpr(b);
        string id = NextId();
        _nodes.Add(new HwOperationNode(id, opcode,
            Array.AsReadOnly(new[] { a.NodeId, b.NodeId }), TypeOf<T>()));
        _signals.Add(id, TypeOf<T>());
        return NewExpr<T>(id);
    }

    internal HwExpr<T> Mux<T>(HwExpr<U1> selector, HwExpr<T> yes, HwExpr<T> no)
        where T : IHwBits
    {
        RequireExpr(selector);
        RequireExpr(yes);
        RequireExpr(no);
        string id = NextId();
        _nodes.Add(new HwMuxNode(id, selector.NodeId, yes.NodeId, no.NodeId, TypeOf<T>()));
        _signals.Add(id, TypeOf<T>());
        return NewExpr<T>(id);
    }

    internal HwExpr<TOut> Convert<TIn, TOut>(string opcode, HwExpr<TIn> source,
        bool sameWidth) where TIn : IHwBits where TOut : IHwBits
    {
        RequireExpr(source);
        HwBitVectorType input = TypeOf<TIn>();
        HwBitVectorType output = TypeOf<TOut>();
        if (sameWidth ? input.Width != output.Width :
            opcode == "trunc" ? input.Width <= output.Width :
            opcode == "zext" ? input.Width >= output.Width : true)
            throw new HwElaborationException(HwElaborationCodes.UnsupportedConversion,
                $"'{opcode}' cannot convert {input.Width} bits into {output.Width} bits.");
        string id = NextId();
        _nodes.Add(new HwOperationNode(id, opcode,
            Array.AsReadOnly(new[] { source.NodeId }), output));
        _signals.Add(id, output);
        return NewExpr<TOut>(id);
    }

    internal HwExpr<TOut> Slice<TIn, TOut>(HwExpr<TIn> source, int high, int low)
        where TIn : IHwBits where TOut : IHwBits
    {
        RequireExpr(source);
        if (low != 0 || high < low || high >= TIn.Width || high - low + 1 != TOut.Width)
            throw new HwElaborationException(HwElaborationCodes.UnsupportedConversion,
                "Only exact low-zero truncation can be encoded by current portable HWIR.");
        return Convert<TIn, TOut>(TIn.Width == TOut.Width ? "bitcast" : "trunc",
            source, sameWidth: TIn.Width == TOut.Width);
    }

    public void Assign<T>(HwPort<T> output, HwExpr<T> value) where T : IHwBits
    {
        RequirePort(output, HwPortDirection.Output);
        RequireExpr(value);
        if (_drivers.ContainsKey(output.Name))
            throw new HwElaborationException(HwElaborationCodes.DuplicateDriver,
                $"Output '{output.Name}' already has a driver.");
        // Reserve capacity BEFORE recording a driver. A refused budget must
        // never leave behind a phantom driver that Seal could accept.
        string id = NextId();
        _drivers.Add(output.Name, value.NodeId);
        _nodes.Add(new HwOutputDriveNode(id, output.Name, value.NodeId));
    }

    public void Connect<T>(HwPort<T> source, HwPort<T> destination) where T : IHwBits
    {
        RequirePort(source, HwPortDirection.Input);
        RequirePort(destination, HwPortDirection.Output);
        Assign(destination, Read(source));
    }

    public HwInstance Instance(string name, HwModule child)
    {
        RequireOpen();
        ValidateName(name);
        ArgumentNullException.ThrowIfNull(child);
        if (_ports.ContainsKey(name) || _instanceNames.Contains(name))
            throw new HwElaborationException(HwElaborationCodes.DuplicateSymbol,
                $"Duplicate instance/port name '{name}'.");
        if (!Context.IsSealedChild(child) || child.Id == Name)
            throw new HwElaborationException(HwElaborationCodes.InstanceTopology,
                "Instance requires a previously sealed child module in the SAME context.");
        string id = NextId();
        _instanceNames.Add(name);
        SortedDictionary<string, string> map = new SortedDictionary<string, string>(StringComparer.Ordinal);
        HwInstance instance = new HwInstance(name, child.Id,
            new ReadOnlyDictionary<string, string>(map)) { Owner = this, Identity = id };
        _instances.Add(instance);
        _bindings.Add(instance, map);
        _childModules.Add(id, child);
        return instance;
    }

    private (SortedDictionary<string, string> Map, HwModule Child) RequireInstance(HwInstance? inst)
    {
        RequireOpen();
        if (inst is null || !ReferenceEquals(inst.Owner, this) ||
            !_instances.Any(i => ReferenceEquals(i, inst)) ||
            inst.Identity is not string id || !_bindings.TryGetValue(inst, out SortedDictionary<string, string>? bindings) ||
            !_childModules.TryGetValue(id, out HwModule? child) ||
            !ReferenceEquals(inst.PortConnections, _instances.First(i => ReferenceEquals(i, inst)).PortConnections))
            throw new HwElaborationException(HwElaborationCodes.Context,
                "Foreign, fabricated or mutated instance token.");
        return (bindings, child);
    }

    public void BindInput<T>(HwInstance instance, string childPort, HwExpr<T> source)
        where T : IHwBits
    {
        (SortedDictionary<string, string>? map, HwModule? child) = RequireInstance(instance);
        RequireExpr(source);
        HwPortContract? port = child.Ports.SingleOrDefault(p => p.Name == childPort);
        if (port is null || port.Direction != HwPortDirection.Input ||
            port.Kind != HwSignalKind.Data || port.Type != TypeOf<T>())
            throw new HwElaborationException(HwElaborationCodes.InstanceTopology,
                "Instance input binding has wrong port name, direction or type.");
        if (!map.TryAdd(childPort, source.NodeId))
            throw new HwElaborationException(HwElaborationCodes.DuplicateDriver,
                $"Instance input '{childPort}' bound twice.");
    }

    public void BindOutput<T>(HwInstance instance, string childPort, HwPort<T> destination)
        where T : IHwBits
    {
        (SortedDictionary<string, string>? map, HwModule? child) = RequireInstance(instance);
        RequirePort(destination, HwPortDirection.Output);
        HwPortContract? port = child.Ports.SingleOrDefault(p => p.Name == childPort);
        if (port is null || port.Direction != HwPortDirection.Output ||
            port.Kind != HwSignalKind.Data || port.Type != TypeOf<T>())
            throw new HwElaborationException(HwElaborationCodes.InstanceTopology,
                "Instance output binding has wrong port name, direction or type.");
        if (map.ContainsKey(childPort) || !_drivers.TryAdd(destination.Name,
            (string)instance.Identity!))
            throw new HwElaborationException(HwElaborationCodes.DuplicateDriver,
                "Instance output/parent port has an existing driver.");
        map.Add(childPort, destination.Name);
    }

    public HwInstance Instance<T>(string name) where T : IHardwareComponent =>
        throw new HwElaborationException(HwElaborationCodes.InstanceTopology,
            "Generic runtime construction is ambiguous; use Instance(name, sealedChild).");

    public HwClock Clock(string name, HwClockEdge edge) => Temporal("Clock");
    public HwReset Reset(string name, HwResetPolarity polarity, HwResetKind kind) =>
        TemporalReset("Reset");
    public HwReg<T> Reg<T>(string name, HwClock clock, HwReset? reset = null) where T : IHwBits =>
        TemporalReg<T>("Register/clock/reset");
    public HwMemory<T> Memory<T>(string name, int depth, int readPorts, int writePorts)
        where T : IHwBits => TemporalMemory<T>("Memory read/write timing and collision");
    public HwChannel<T> Channel<T>(string name) => TemporalChannel<T>("Channel handshake");
    public void Next<T>(HwReg<T> register, HwExpr<T> next, HwExpr<U1>? enable = null)
        where T : IHwBits => RefuseTemporal("Next-state transition");
    public void Assert(HwExpr<U1> predicate, string message) =>
        RefuseTemporal("Assertion clock/domain and sampling");

    private static HwClock Temporal(string topic) =>
        throw new HwElaborationException(HwElaborationCodes.UnsupportedTemporal,
            topic + " timing contract is not implemented.");
    private static HwReset TemporalReset(string topic) =>
        throw new HwElaborationException(HwElaborationCodes.UnsupportedTemporal,
            topic + " timing contract is not implemented.");
    private static HwReg<T> TemporalReg<T>(string topic) where T : IHwBits =>
        throw new HwElaborationException(HwElaborationCodes.UnsupportedTemporal,
            topic + " timing contract is not implemented.");
    private static HwMemory<T> TemporalMemory<T>(string topic) where T : IHwBits =>
        throw new HwElaborationException(HwElaborationCodes.UnsupportedTemporal,
            topic + " timing contract is not implemented.");
    private static HwChannel<T> TemporalChannel<T>(string topic) =>
        throw new HwElaborationException(HwElaborationCodes.UnsupportedTemporal,
            topic + " timing contract is not implemented.");
    private static void RefuseTemporal(string topic) =>
        throw new HwElaborationException(HwElaborationCodes.UnsupportedTemporal,
            topic + " timing contract is not implemented.");

    internal HwModule SealInternal()
    {
        RequireOpen();
        foreach (HwPortContract? output in _ports.Values.Where(p => p.Direction == HwPortDirection.Output))
            if (!_drivers.ContainsKey(output.Name))
                throw new HwElaborationException(HwElaborationCodes.DanglingSignal,
                    $"Output '{output.Name}' has no driver.");
        foreach (HwOperationNode op in _nodes.OfType<HwOperationNode>())
            foreach (string operand in op.Operands)
                if (!_signals.ContainsKey(operand))
                    throw new HwElaborationException(HwElaborationCodes.DanglingSignal,
                        $"Operation '{op.Id}' references missing signal '{operand}'.");
        foreach (HwMuxNode mux in _nodes.OfType<HwMuxNode>())
            if (!_signals.ContainsKey(mux.Condition) ||
                !_signals.ContainsKey(mux.WhenTrue) || !_signals.ContainsKey(mux.WhenFalse))
                throw new HwElaborationException(HwElaborationCodes.DanglingSignal,
                    $"Mux '{mux.Id}' has dangling operands.");
        foreach (HwOutputDriveNode drive in _nodes.OfType<HwOutputDriveNode>())
            if (!_signals.ContainsKey(drive.Value))
                throw new HwElaborationException(HwElaborationCodes.DanglingSignal,
                    $"Drive '{drive.Id}' has missing source.");

        // Local DFS is independent from HWIR admission; cycle detection must not
        // depend on mutation of returned immutable node arrays.
        Dictionary<string, string[]> deps = _nodes.OfType<HwOperationNode>()
            .ToDictionary(n => n.Id, n => n.Operands.ToArray(), StringComparer.Ordinal);
        foreach (HwMuxNode n in _nodes.OfType<HwMuxNode>())
            deps.Add(n.Id, [n.Condition, n.WhenTrue, n.WhenFalse]);
        // Iterative 3-color postorder DFS with memoized longest paths.
        // Visiting a leaf first (stable node-ID ordering) must NOT suppress
        // the depth of a later root that depends on that cached leaf.
        // This also detects graph cycles without recursive host stack usage.
        const int maxCombinationalDepth = 512;
        Dictionary<string, byte> visited = new Dictionary<string, byte>(StringComparer.Ordinal);
        Dictionary<string, int> longestPath = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (string? root in deps.Keys.Order(StringComparer.Ordinal))
        {
            Stack<(string Id, bool Exit)> stack = new Stack<(string Id, bool Exit)>();
            stack.Push((root, false));
            while (stack.Count != 0)
            {
                (string? id, bool exit) = stack.Pop();
                if (!deps.TryGetValue(id, out string[]? operands)) continue;
                if (exit)
                {
                    int depth = 0;
                    foreach (string? dependency in operands)
                    {
                        if (!deps.ContainsKey(dependency)) continue;
                        if (!longestPath.TryGetValue(dependency, out int dependencyDepth))
                            throw new HwElaborationException(HwElaborationCodes.CombinationalCycle,
                                $"Unresolved/cyclic combinational dependency '{dependency}'.");
                        depth = Math.Max(depth, dependencyDepth + 1);
                    }
                    if (depth > maxCombinationalDepth)
                        throw new HwElaborationException(HwElaborationCodes.Budget,
                            $"Combinational dependency depth exceeds {maxCombinationalDepth}.");
                    longestPath.Add(id, depth);
                    visited[id] = 2;
                    continue;
                }
                if (visited.TryGetValue(id, out byte state))
                {
                    if (state == 1)
                        throw new HwElaborationException(HwElaborationCodes.CombinationalCycle,
                            $"Combinational dependency cycle at '{id}'.");
                    if (state == 2) continue;
                }
                visited[id] = 1;
                stack.Push((id, true));
                for (int i = operands.Length - 1; i >= 0; --i)
                    stack.Push((operands[i], false));
            }
        }

        List<HwInstanceNode> hwInstances = new List<HwInstanceNode>();
        foreach (HwInstance inst in _instances)
        {
            (SortedDictionary<string, string>? map, HwModule? child) = RequireInstance(inst);
            if (child.Ports.Count != map.Count ||
                child.Ports.Any(p => !map.ContainsKey(p.Name)))
                throw new HwElaborationException(HwElaborationCodes.InstanceTopology,
                    $"Instance '{inst.Name}' requires every child port exactly once.");
            ReadOnlyDictionary<string, string> frozenMap = new ReadOnlyDictionary<string, string>(
                new SortedDictionary<string, string>(map, StringComparer.Ordinal));
            hwInstances.Add(new HwInstanceNode((string)inst.Identity!, child.Id,
                frozenMap, new ReadOnlyDictionary<string, string>(
                    new SortedDictionary<string, string>(StringComparer.Ordinal))));
        }

        ReadOnlyCollection<HwPortContract> ports = Array.AsReadOnly(_ports.Values.OrderBy(p => p.Name,
            StringComparer.Ordinal).ToArray());
        ReadOnlyCollection<HwNode> nodes = Array.AsReadOnly(_nodes.OrderBy(n => n.Id,
            StringComparer.Ordinal).ToArray());
        ReadOnlyCollection<HwInstanceNode> instances = Array.AsReadOnly(hwInstances.OrderBy(n => n.Id,
            StringComparer.Ordinal).ToArray());
        HwHardwareContract contract = new HwHardwareContract("cw.components.combinational.v1",
            HwModuleKind.Combinational, ports, new HwTimingContract(0, 1),
            Overflow: HwOverflowMode.Wrap, Faults: HwFaultSemantics.None);
        _sealed = true;
        return new HwModule(Name, Name, ports, nodes, instances, contract);
    }
}
