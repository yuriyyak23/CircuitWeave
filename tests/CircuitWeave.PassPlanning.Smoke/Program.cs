using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;

static void Assert(bool ok, string description)
{
    if (!ok) throw new InvalidOperationException("Pass planner smoke: " + description);
}

static HwModule Module(string id, params string[] childModules) =>
    new(id, id, [], [], childModules
        .Select((child, index) => new HwInstanceNode(
            "instance-" + index, child, new Dictionary<string,string>(),
            new Dictionary<string,string>()))
        .ToArray());

static HwDesign Design(params HwModule[] modules) =>
    new("hwir/v0.1", "top", modules,
        new HwToolchainIdentity("net11", "C#15", "test", "none"), []);

static void MustRefuse(Action action, string description)
{
    try { action(); }
    catch (HardwarePassPlanException) { return; }
    throw new InvalidOperationException("Expected a fail-closed refusal: " + description);
}

DeterministicHardwarePassPlanner planner = new DeterministicHardwarePassPlanner();
HwDesign design = Design(
    Module("top", "left", "right", "left"),
    Module("left", "leaf"),
    Module("right"),
    Module("leaf"));
HardwarePassDefinition[] passes = new[]
{
    new HardwarePassDefinition("build-module", HardwarePassDependencyMode.FullyParallel),
    new HardwarePassDefinition("resolve-ports", HardwarePassDependencyMode.BottomUp, ReadsChildResults: true),
    new HardwarePassDefinition("global-pack", HardwarePassDependencyMode.Serial, MutatesSharedState: true)
};
HardwarePassPlan first = planner.Build(design, passes);
HardwarePassPlan second = planner.Build(design, passes);
static string Dump(HardwarePassPlan plan) => string.Join("|",
    plan.Waves.Select(w => w.PassId + ":" + w.Wave + ":" + string.Join(",", w.ModuleIds)));

Assert(Dump(first) == Dump(second), "stable schedule with repeated instances");
Assert(first.Waves.Count == 8, "1 full + 3 bottom-up + 4 serial waves");
Assert(string.Join(",", first.Waves[0].ModuleIds) == "leaf,left,right,top",
    "fully parallel deterministic order");
Assert(string.Join(",", first.Waves[1].ModuleIds) == "leaf,right",
    "bottom-up leaf wave");
Assert(string.Join(",", first.Waves[2].ModuleIds) == "left",
    "bottom-up parent wave");
Assert(string.Join(",", first.Waves[3].ModuleIds) == "top",
    "bottom-up root wave");
Assert(first.Waves.Count(w => w.PassId == "resolve-ports"
    && w.ModuleIds.Contains("leaf")) == 1,
    "shared module specialization compiled once");

MustRefuse(() => planner.Build(Design(Module("top", "missing")),
    [passes[0]]), "unknown internal module without IP binding");
MustRefuse(() => planner.Build(Design(Module("top", "top")),
    [passes[0]]), "recursive module reference");
MustRefuse(() => planner.Build(design,
    [new HardwarePassDefinition("bad", HardwarePassDependencyMode.FullyParallel,
        ReadsChildResults: true)]), "dependency-violating pass");
MustRefuse(() => planner.Build(design,
    [new HardwarePassDefinition("bad", HardwarePassDependencyMode.BottomUp,
        MutatesSharedState: true)]), "unsafe shared mutation");
MustRefuse(() => planner.Build(design, [passes[0], passes[0]]), "duplicate pass IDs");

Console.WriteLine("Deterministic pass planner smoke PASS (planning only; no RTL qualification).");
