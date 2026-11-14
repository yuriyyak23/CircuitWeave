using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Components;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

static void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException("P04 FAIL: " + description);
}

static void Refuses(string code, Action action)
{
    try
    {
        action();
    }
    catch (HwElaborationException ex) when (ex.Code == code)
    {
        Check(ex.Diagnostics.Count > 0, "typed diagnostic must be non-empty");
        return;
    }
    throw new InvalidOperationException("P04 expected refusal " + code);
}

static HwBuildCapabilities Capabilities(int max = 1000) => new(false, false, false, max);
static HwToolchainIdentity Unqualified() => new("11.0.100-rc.2.26504.105",
    "15", "hwp-components-structural-v1", "none");

static (HwDesign Design, HwModule Top) Build()
{
    var context = new HwBuildContext(Capabilities());
    var leaf = context.CreateModule("Leaf");
    var x = leaf.Input<U8>("x");
    var y = leaf.Output<U8>("y");
    leaf.Assign(y, Hw.Add(Hw.Read(x), Hw.Const<U8>(leaf, 3)));
    var sealedLeaf = context.Seal(leaf);

    var top = context.CreateModule("Top");
    var a = top.Input<U8>("a");
    var b = top.Output<U8>("b");
    var inst = top.Instance("leaf0", sealedLeaf);
    top.BindInput(inst, "x", Hw.Read(a));
    top.BindOutput(inst, "y", b);
    var sealedTop = context.Seal(top);
    var candidate = context.CreateCandidate(sealedTop, Unqualified());
    Check(candidate.Evidence.Count == 0, "no fake evidence");
    Check(candidate.Modules.Count == 2, "static instance module closure");
    Check(candidate.Modules.Single(m => m.Id == "Top").Instances.Count == 1,
        "instance graph is present");
    Check(new HardwareIrStructuralPreflight().Check(candidate).WellFormed,
        "current main structural preflight accepts nested static candidate");
    Check(!new ScalarCombinationalHardwareIrValidator().Validate(candidate).Accepted,
        "current HWIR semantic validator must refuse multi-module candidate");
    return (candidate, sealedTop);
}

static byte[] Snapshot(HwDesign design)
{
    // Semantic node fields, operand order and instance port mappings are serialized
    // explicitly. Never hash only base HwNode Id/Origin (polymorphic field loss).
    var value = design.Modules.OrderBy(m => m.Id, StringComparer.Ordinal).Select(m => new
    {
        m.Id, m.Name, m.Contract,
        ports = m.Ports.OrderBy(p => p.Name, StringComparer.Ordinal),
        nodes = m.Nodes.OrderBy(n => n.Id, StringComparer.Ordinal).Select(n => n switch
        {
            HwConstantNode c => (object)new { kind = "const", c.Id, c.Type, c.BitPattern },
            HwOperationNode o => new { kind = "op", o.Id, o.Opcode, o.ResultType,
                operands = o.Operands.ToArray(), o.Overflow, o.Faults },
            HwMuxNode mux => new { kind = "mux", mux.Id, mux.Condition, mux.WhenTrue,
                mux.WhenFalse, mux.ResultType },
            HwOutputDriveNode d => new { kind = "drive", d.Id, d.OutputPort, d.Value },
            _ => throw new InvalidOperationException("Unexpected node kind")
        }).ToArray(),
        instances = m.Instances.OrderBy(i => i.Id, StringComparer.Ordinal).Select(i => new
        {
            i.Id, i.ModuleReference,
            mapping = i.PortConnections.OrderBy(x => x.Key, StringComparer.Ordinal)
                .Select(x => new { x.Key, x.Value }).ToArray()
        }).ToArray()
    }).ToArray();
    return JsonSerializer.SerializeToUtf8Bytes(value);
}

var (candidate, module) = Build();
var canonical = Snapshot(candidate);
var hash = Convert.ToHexString(SHA256.HashData(canonical)).ToLowerInvariant();
for (var i = 0; i < 30; i++)
{
    var replay = Build();
    Check(canonical.AsSpan().SequenceEqual(Snapshot(replay.Design)),
        "30 independent elaborations produce byte-identical typed nodes/connections");
}
Check(hash.Length == 64, "replay digest SHA256");

// Post-merge audit: CreateCandidate must use an EXACT transitive module closure.
// Building an unrelated sealed module later must not alter a prior top candidate.
{
    var context = new HwBuildContext(Capabilities());
    var leaf = context.CreateModule("OnlyLeaf");
    var leafIn = leaf.Input<U8>("data");
    var leafOut = leaf.Output<U8>("result");
    leaf.Connect(leafIn, leafOut);
    var leafModule = context.Seal(leaf);

    var parent = context.CreateModule("OnlyTop");
    var input = parent.Input<U8>("data");
    var output = parent.Output<U8>("result");
    var instance = parent.Instance("leaf", leafModule);
    parent.BindInput(instance, "data", Hw.Read(input));
    parent.BindOutput(instance, "result", output);
    var top = context.Seal(parent);

    var before = context.CreateCandidate(top, Unqualified());
    var stableBytes = Snapshot(before);
    Check(before.Modules.Select(m => m.Id).SequenceEqual(new[] { "OnlyLeaf", "OnlyTop" }),
        "top includes only the two reachable modules in stable order");

    var orphan = context.CreateModule("Unrelated");
    var orphanIn = orphan.Input<U8>("data");
    var orphanOut = orphan.Output<U8>("result");
    orphan.Connect(orphanIn, orphanOut);
    context.Seal(orphan);

    var after = context.CreateCandidate(top, Unqualified());
    Check(after.Modules.Count == 2 && after.Modules.All(m => m.Id != "Unrelated"),
        "unrelated sealed module must not be included in the candidate");
    Check(stableBytes.AsSpan().SequenceEqual(Snapshot(after)),
        "adding orphan modules does not change top's graph digest");
    Check(new HardwareIrStructuralPreflight().Check(after).WellFormed,
        "exact reachable closure remains structurally well formed");
}

// MaxNodes is a COMPLETE reachable-design budget, not N nodes per module.
{
    var context = new HwBuildContext(Capabilities(2));
    var leaf = context.CreateModule("SmallLeaf");
    var input = leaf.Input<U8>("data");
    var output = leaf.Output<U8>("result");
    leaf.Connect(input, output);
    var previous = context.Seal(leaf);

    for (var i = 1; i <= 2; ++i)
    {
        var parent = context.CreateModule("Small" + i);
        var source = parent.Input<U8>("data");
        var destination = parent.Output<U8>("result");
        var instance = parent.Instance("child", previous);
        parent.BindInput(instance, "data", Hw.Read(source));
        parent.BindOutput(instance, "result", destination);
        previous = context.Seal(parent);
        if (i == 1)
            Check(context.CreateCandidate(previous, Unqualified()).Modules.Count == 2,
                "exactly MaxNodes nodes/instances should be allowed");
    }
    Refuses(HwElaborationCodes.Budget,
        () => context.CreateCandidate(previous, Unqualified()));
}

// Bound deep combinational dependency and nested hierarchy before the
// recursive downstream structural preflight can exhaust the host stack.
{
    var context = new HwBuildContext(Capabilities(1000));
    var builder = context.CreateModule("DeepCombinational");
    var input = builder.Input<U8>("data");
    var output = builder.Output<U8>("result");
    var one = Hw.Const<U8>(builder, 1);
    var value = Hw.Read(input);
    for (var i = 0; i < 515; ++i)
        value = Hw.Add(value, one);
    builder.Assign(output, value);
    Refuses(HwElaborationCodes.Budget, () => context.Seal(builder));
}
{
    var context = new HwBuildContext(Capabilities(512));
    var leaf = context.CreateModule("Deep0");
    var input = leaf.Input<U8>("data");
    var output = leaf.Output<U8>("result");
    leaf.Connect(input, output);
    var previous = context.Seal(leaf);
    for (var i = 1; i <= 130; ++i)
    {
        var builder = context.CreateModule("Deep" + i);
        var source = builder.Input<U8>("data");
        var destination = builder.Output<U8>("result");
        var instance = builder.Instance("child", previous);
        builder.BindInput(instance, "data", Hw.Read(source));
        builder.BindOutput(instance, "result", destination);
        previous = context.Seal(builder);
    }
    Refuses(HwElaborationCodes.Budget,
        () => context.CreateCandidate(previous, Unqualified()));
}

// Longest-path guard on a shared-module DAG. The short route is visited first:
// a naive "already visited" filter could miss the longer route through the same
// suffix and silently accept more than the safe hierarchy-depth bound.
{
    var context = new HwBuildContext(Capabilities(1000));
    var leaf = context.CreateModule("SharedLeaf");
    var input = leaf.Input<U8>("data");
    var output = leaf.Output<U8>("result");
    leaf.Connect(input, output);
    var shared = context.Seal(leaf);
    for (var i = 1; i <= 30; ++i)
    {
        var builder = context.CreateModule("SharedTail" + i);
        var parentInput = builder.Input<U8>("data");
        var parentOutput = builder.Output<U8>("result");
        var instance = builder.Instance("child", shared);
        builder.BindInput(instance, "data", Hw.Read(parentInput));
        builder.BindOutput(instance, "result", parentOutput);
        shared = context.Seal(builder);
    }

    var deep = shared;
    for (var i = 1; i <= 103; ++i)
    {
        var builder = context.CreateModule("LongBranch" + i);
        var parentInput = builder.Input<U8>("data");
        var parentOutput = builder.Output<U8>("result");
        var instance = builder.Instance("child", deep);
        builder.BindInput(instance, "data", Hw.Read(parentInput));
        builder.BindOutput(instance, "result", parentOutput);
        deep = context.Seal(builder);
    }

    var root = context.CreateModule("SharedRoot");
    var rootInput = root.Input<U8>("data");
    var shortOutput = root.Output<U8>("shortResult");
    var longOutput = root.Output<U8>("longResult");
    var shortInstance = root.Instance("a_short", shared);
    root.BindInput(shortInstance, "data", Hw.Read(rootInput));
    root.BindOutput(shortInstance, "result", shortOutput);
    var longInstance = root.Instance("b_long", deep);
    root.BindInput(longInstance, "data", Hw.Read(rootInput));
    root.BindOutput(longInstance, "result", longOutput);
    var sealedRoot = context.Seal(root);
    Refuses(HwElaborationCodes.Budget,
        () => context.CreateCandidate(sealedRoot, Unqualified()));
}

// Diagnostics are immutable snapshots, not aliases of mutable validator output.
{
    var source = new List<HwDiagnostic> {
        new(HwElaborationCodes.InstanceTopology, HwDiagnosticSeverity.Error, "first")
    };
    var refusal = new HwElaborationException(HwElaborationCodes.InstanceTopology,
        "snapshot", source);
    source.Clear();
    Check(refusal.Diagnostics.Count == 1, "diagnostic list deep-freezes membership");
    var empty = new HwElaborationException(HwElaborationCodes.InstanceTopology,
        "empty upstream diagnostics", new List<HwDiagnostic>());
    Check(empty.Diagnostics.Count == 1 &&
        empty.Diagnostics[0].Code == HwElaborationCodes.InstanceTopology,
        "refusal with empty upstream diagnostics must preserve a typed reason");
    try
    {
        ((IList<HwDiagnostic>)refusal.Diagnostics).Clear();
        throw new InvalidOperationException("P04 FAIL: diagnostic snapshot is mutable.");
    }
    catch (NotSupportedException) { }
}

// Additional typed combinational op coverage and low-zero slice representation.
{
    var ctx = new HwBuildContext(Capabilities());
    var b = ctx.CreateModule("Combinational");
    var input = b.Input<U8>("a");
    var selector = b.Input<U1>("choose");
    var output = b.Output<U8>("value");
    var shifted = Hw.Slice<U8, U2>(Hw.Read(input), 1, 0);
    var expanded = Hw.ZeroExtend<U2, U8>(shifted);
    var bitcast = Hw.Bitcast<U8, U8>(expanded);
    var mixed = Hw.And(Hw.Sub(Hw.Read(input), Hw.Const<U8>(b, 1)), bitcast);
    Refuses(HwElaborationCodes.UnsupportedConversion,
        () => Hw.Slice<U8, U2>(Hw.Read(input), 2, 1));
    Refuses(HwElaborationCodes.TypeMismatch, () => Hw.Const<U8>(b, 256));
    Refuses(HwElaborationCodes.UnsupportedConversion,
        () => Hw.Bitcast<U8, U16>(Hw.Read(input)));
    Refuses(HwElaborationCodes.UnsupportedConversion,
        () => Hw.ZeroExtend<U8, U2>(Hw.Read(input)));
    b.Assign(output, Hw.Mux(Hw.Read(selector), mixed, Hw.Or(bitcast, Hw.Read(input))));
    var sealedModule = ctx.Seal(b);
    var cand = ctx.CreateCandidate(sealedModule, Unqualified());
    Check(new HardwareIrStructuralPreflight().Check(cand).WellFormed,
        "bounded mux/cast/trunc/zext candidate passes structural checks");
    Check(sealedModule.Nodes.OfType<HwOperationNode>().Any(n => n.Opcode == "trunc"),
        "low-zero slice encoded as exact truncation");
    Refuses(HwElaborationCodes.Frozen, () => b.Output<U8>("afterSeal"));
    Refuses(HwElaborationCodes.Frozen,
        () => Hw.Read(input));
    Check(sealedModule.Nodes is System.Collections.Generic.IList<HwNode>,
        "node collection exposes read-only list interface");
    try
    {
        ((IList<HwNode>)sealedModule.Nodes).Add(new HwConstantNode("attack",
            new HwBitVectorType(1), "1"));
        throw new InvalidOperationException("P04 FAIL: sealed graph was mutable.");
    }
    catch (NotSupportedException) { }
    // Nonzero slices are rejected before seal; the HWIR has no offset field.
}

// Context isolation, token mutation, duplicate drivers, duplicate ids and budgets.
{
    var first = new HwBuildContext(Capabilities());
    var second = new HwBuildContext(Capabilities());
    var a = first.CreateModule("Alpha");
    var b = second.CreateModule("Beta");
    var aIn = a.Input<U8>("x");
    var bIn = b.Input<U8>("x");
    var aExpr = Hw.Read(aIn);
    var bExpr = Hw.Read(bIn);
    Refuses(HwElaborationCodes.DanglingSignal, () => Hw.Add(aExpr, bExpr));
    Refuses(HwElaborationCodes.DanglingSignal,
        () => Hw.Sub(aExpr with { NodeId = aExpr.NodeId }, aExpr));
    Refuses(HwElaborationCodes.Context,
        () => a.Connect(bIn, a.Output<U8>("z")));
    Refuses(HwElaborationCodes.Context, () => second.Seal(a));
    Refuses(HwElaborationCodes.DuplicateSymbol, () => a.Input<U2>("x"));
    Refuses(HwElaborationCodes.InvalidName, () => a.Input<U8>("$n0001"));
    var out1 = a.Output<U8>("out1");
    a.Assign(out1, aExpr);
    Refuses(HwElaborationCodes.DuplicateDriver, () => a.Assign(out1, aExpr));
    Refuses(HwElaborationCodes.DanglingSignal, () => first.Seal(a)); // z undriven
    var out2 = a.Output<U8>("out2");
    Refuses(HwElaborationCodes.DanglingSignal, () => first.Seal(a));
    a.Assign(out2, aExpr);
    // z was created during failed cross-context Connect and remains undriven.
    Refuses(HwElaborationCodes.DanglingSignal, () => first.Seal(a));
    var budget = new HwBuildContext(Capabilities(1)).CreateModule("Budget");
    _ = Hw.Const<U8>(budget, 1);
    Refuses(HwElaborationCodes.Budget, () => Hw.Const<U8>(budget, 2));

    var budgetContext = new HwBuildContext(Capabilities(1));
    var limited = budgetContext.CreateModule("Limited");
    var limitedInput = limited.Input<U8>("input0");
    var limitedOutput = limited.Output<U8>("output0");
    _ = Hw.Const<U8>(limited, 1);
    Refuses(HwElaborationCodes.Budget,
        () => limited.Assign(limitedOutput, Hw.Read(limitedInput)));
    Refuses(HwElaborationCodes.DanglingSignal, () => budgetContext.Seal(limited));
}

// Instance port direction, incomplete topology, driver duplication, post-seal isolation.
{
    var ctx = new HwBuildContext(Capabilities());
    var child = ctx.CreateModule("Child");
    var inp = child.Input<U8>("in0");
    var outp = child.Output<U8>("out0");
    child.Connect(inp, outp);
    var frozen = ctx.Seal(child);
    var parent = ctx.CreateModule("Parent");
    var source = parent.Input<U8>("source");
    var dest = parent.Output<U8>("dest");
    var inst = parent.Instance("i0", frozen);
    Refuses(HwElaborationCodes.InstanceTopology,
        () => parent.BindInput(inst, "out0", Hw.Read(source)));
    Refuses(HwElaborationCodes.InstanceTopology,
        () => parent.BindOutput(inst, "in0", dest));
    parent.BindInput(inst, "in0", Hw.Read(source));
    Refuses(HwElaborationCodes.DanglingSignal, () => ctx.Seal(parent));
    parent.BindOutput(inst, "out0", dest);
    Refuses(HwElaborationCodes.DuplicateDriver,
        () => parent.Assign(dest, Hw.Read(source)));
    Refuses(HwElaborationCodes.DuplicateDriver,
        () => parent.BindOutput(inst, "out0", dest));
    var sealedParent = ctx.Seal(parent);
    Check(sealedParent.Instances[0].PortConnections.Count == 2,
        "complete frozen static topology");
    Refuses(HwElaborationCodes.Frozen,
        () => parent.BindInput(inst, "in0", Hw.Read(source)));
    var maps = sealedParent.Instances[0].PortConnections;
    try
    {
        ((IDictionary<string, string>)maps).Add("attack", "source");
        throw new InvalidOperationException("P04 FAIL: sealed map was mutable.");
    }
    catch (NotSupportedException) { }
    Refuses(HwElaborationCodes.Context,
        () => new HwBuildContext(Capabilities()).CreateCandidate(sealedParent, Unqualified()));
}

{
    var ctx = new HwBuildContext(Capabilities());
    var builder = ctx.CreateModule("Temporal");
    Refuses(HwElaborationCodes.UnsupportedTemporal,
        () => builder.Clock("clk", HwClockEdge.Rising));
    Refuses(HwElaborationCodes.UnsupportedTemporal,
        () => builder.Reset("rst", HwResetPolarity.ActiveHigh, HwResetKind.Synchronous));
    Refuses(HwElaborationCodes.UnsupportedTemporal,
        () => builder.Reg<U8>("r", new HwClock("foreign", HwClockEdge.Rising)));
    Refuses(HwElaborationCodes.UnsupportedTemporal,
        () => builder.Next(new HwReg<U8>("r", "fake", "clk"), Hw.Const<U8>(builder, 1)));
    Refuses(HwElaborationCodes.UnsupportedTemporal,
        () => builder.Memory<U8>("ram", 256, 1, 1));
    Refuses(HwElaborationCodes.UnsupportedTemporal,
        () => builder.Channel<U8>("ch"));
    Refuses(HwElaborationCodes.UnsupportedConversion,
        () => Hw.SignExtend<U8, U16>(Hw.Const<U8>(builder, 1)));
    Refuses(HwElaborationCodes.Context, () => Hw.Const<U8>(2));
    Refuses(HwElaborationCodes.Context, () => Hw.Module("Implicit", _ => { }));
}

Refuses(HwElaborationCodes.SemanticRefused,
    () => new HardwareElaborator().Elaborate(new Component(), Capabilities()));
Console.WriteLine($"P04 PASS | 30 deterministic replays | typed positive/negative/mutation | SHA256 {hash} | NOT RTL proof");

sealed class Component : HwComponent
{
    public override HwModule Describe(IHardwareBuildContext ctx) => Hw.Module(ctx, "Component", b =>
    {
        var input = b.Input<U8>("data");
        var output = b.Output<U8>("out0");
        b.Assign(output, Hw.Read(input));
    });
}
