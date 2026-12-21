using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>One pure next-state function. All equations share the ordered current-state and data inputs.</summary>
public sealed record RegisterEquationV1(string StateParameter, string OutputPort,
    HardwareSourceRequest Request, HardwareBindingEntry Binding);

/// <summary>Commit all enabled registers on one rising edge. Synchronous reset has priority.</summary>
public sealed record ClockedTransitionV1(string SemanticId, HwSequentialClockIntent Clock,
    IReadOnlyList<RegisterEquationV1> Equations);

/// <summary>Source-owned state reads and the exclusive value selectors that feed one register.</summary>
public sealed record ClockedStateReadV1(string State, int Version, string Value, string ClrType,
    string Path, int Start, int Length);
public sealed record ClockedStateWriteV1(string RootId, string SymbolDigest, string State, int Version,
    string ClrType, IReadOnlyList<ClockedStateReadV1> Reads,
    IReadOnlyList<ClockedStateInputV1> Incoming, string RegisterInput);
public sealed record ClockedStateInputV1(string? Block, string Value);

public sealed partial class BoundedRoslynHardwareFrontend
{
    public HwValidationResult ExtractClockedTransition(CSharpHlsTransitionV1 transition,
        CSharpHlsCompanionSetV1 companions, CSharpHlsCompanionResolutionV1 resolution,
        string selectedRootId, HwToolchainIdentity toolchain, CancellationToken cancellationToken = default) =>
        ExtractClockedTransition(transition, companions, resolution, selectedRootId, toolchain, out _, cancellationToken);

    public HwValidationResult ExtractClockedTransition(CSharpHlsTransitionV1 transition,
        CSharpHlsCompanionSetV1 companions, CSharpHlsCompanionResolutionV1 resolution,
        string selectedRootId, HwToolchainIdentity toolchain, out IReadOnlyList<ClockedStateWriteV1> writes,
        CancellationToken cancellationToken = default, PackedStateSelectionV1? packedState = null)
    {
        writes = [];
        cancellationToken.ThrowIfCancellationRequested();
        RegisterEquationV1[] equations;
        try
        {
            equations = CSharpHlsCompanionResolverV1.BindStateResults(transition, companions, resolution,
                selectedRootId, inputs, toolchain);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
        {
            return new(false, null, [new("HWI0304", HwDiagnosticSeverity.Error, ex.Message)]);
        }
        HwSequentialClockIntent clock = new HwSequentialClockIntent(transition.ModuleName, transition.ClockPort, HwClockEdge.Rising,
            new(transition.ResetPort, HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, transition.ResetBits),
            transition.EnablePort, null);
        PackedTransitionBinding? binding = null;
        if (packedState is not null)
        {
            PackedStateProjectionResultV1 projection = AnalyzePackedState(packedState, cancellationToken);
            binding = new();
            if (!binding.Initialize(projection, packedState, equations.Select(e => e.StateParameter)))
                return new(false, null, [new("HWI0304", HwDiagnosticSeverity.Error, projection.Refusal ??
                    "Expected one bounded static void ref-state method with matching explicit fields.")]);
        }
        return ExtractClockedTransitionCore(new(transition.SemanticId, clock, equations), out writes,
            cancellationToken, binding, packedState?.AssemblyName);
    }

    /// <summary>
    /// Compose explicitly bound pure scalar equations into a structural clocked candidate.
    /// No C# field, alias, assignment or statement order implies register storage.
    /// </summary>
    public HwValidationResult ExtractClockedTransition(ClockedTransitionV1 transition,
        CancellationToken cancellationToken = default) =>
        ExtractClockedTransitionCore(transition, out _, cancellationToken);

    private HwValidationResult ExtractClockedTransitionCore(ClockedTransitionV1 transition,
        out IReadOnlyList<ClockedStateWriteV1> writes, CancellationToken cancellationToken,
        PackedTransitionBinding? packed = null, string? packedAssembly = null)
    {
        writes = [];
        List<ClockedStateWriteV1> staged = new List<ClockedStateWriteV1>();
        static HwValidationResult Refuse(string reason) =>
            new(false, null, [new("HWI0304", HwDiagnosticSeverity.Error, reason)]);

        ArgumentNullException.ThrowIfNull(transition);
        if (transition.Clock is not { Edge: HwClockEdge.Rising, StallPort: null,
                Reset: { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh } reset,
                EnablePort: { } enable } clock ||
            transition.Equations is not { Count: >= 1 and <= 16 } ||
            string.IsNullOrWhiteSpace(transition.SemanticId))
            return Refuse("Expected one rising clock, synchronous reset, explicit enable and 1–16 equations.");

        RegisterEquationV1[] equations = transition.Equations.ToArray();
        if (equations.Length is < 1 or > 16 || equations.Any(e => e?.Request is null || e.Binding is null))
            return Refuse("Missing or excessive register equations.");
        HashSet<string> states = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        bool Reserve(string name) => !string.IsNullOrWhiteSpace(name) && names.Add(name);
        if (string.IsNullOrWhiteSpace(clock.ModuleId) || !Reserve(clock.ClockPort) ||
            !Reserve(reset.Signal) || !Reserve(enable) ||
            equations.Any(e => !Reserve(e.StateParameter) || !states.Add(e.StateParameter) || !Reserve(e.OutputPort)))
            return Refuse("Clock, reset, enable, register and output identifiers must be distinct.");

        List<HwPortContract> ports = new List<HwPortContract>
        {
            new(clock.ClockPort, HwPortDirection.Input, new(1), HwSignalKind.Clock),
            new(reset.Signal, HwPortDirection.Input, new(1), HwSignalKind.Reset),
            new(enable, HwPortDirection.Input, new(1))
        };
        List<HwNode> nodes = new List<HwNode>();
        HwPortContract[]? signature = null;
        HwSourceOrigin? primary = null;
        HwToolchainIdentity? toolchain = null;
        for (int i = 0; i < equations.Length; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            RegisterEquationV1 equation = equations[i];
            HardwareFrontendResult result = ExtractCore(equation.Request, equation.Binding, false, cancellationToken, out BehavioralFunctionBoundary? function);
            if (result.Admission.Verdict != HwAdmissionVerdict.Admitted || result.CandidateDesign is not { } design)
                return new(false, null, result.Admission.Diagnostics);
            if (function is null || design.Modules is not [var module] || module.Origin is not { } origin ||
                module.Contract is not { Kind: HwModuleKind.Combinational, Faults: HwFaultSemantics.None })
                return Refuse("Each equation requires one admitted pure scalar BIR function.");

            primary ??= origin;
            toolchain ??= design.Toolchain;
            if (origin.Repository != primary.Repository || origin.Commit != primary.Commit ||
                origin.Assembly != primary.Assembly || toolchain != design.Toolchain)
                return Refuse("Equations must belong to one pinned assembly, revision and toolchain.");
            HwPortContract[] inputsForEquation = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
            if (signature is null)
            {
                signature = inputsForEquation;
                foreach (HwPortContract? input in signature.Where(p => !states.Contains(p.Name)))
                {
                    if (!Reserve(input.Name)) return Refuse("Data port collides with a state or control identifier.");
                    ports.Add(input);
                }
            }
            else if (!signature.SequenceEqual(inputsForEquation))
                return Refuse("All equations must have identical ordered and typed current-state/data parameters.");

            if (packed is not null && (packedAssembly != origin.Assembly ||
                !packed.Matches(function, signature.Select(p => p.Name).ToArray(), equation.StateParameter)))
                return Refuse("Packed state SSA differs from the typed next-state equation for " + equation.StateParameter);
            BehavioralFunctionBoundary? bound = BehavioralStateEquation.Bind(function, signature.Select(p => p.Name).ToArray(),
                states, equation.StateParameter);
            if (bound?.StateEffects is not { } effect ||
                bound.Body.EffectStatus != BehavioralFunctionEffectStatus.ExplicitStateTransition)
                return Refuse("State equation has no complete typed next-state definition.");
            HwPortContract? state = signature.SingleOrDefault(p => p.Name == effect.Write.State);
            HwPortContract output = module.Ports.Single(p => p.Direction == HwPortDirection.Output);
            if (state is null || state.Type != output.Type || reset.Value?.Length != output.Type.Width ||
                reset.Value.Any(bit => bit is not ('0' or '1')))
                return Refuse("State parameter, result and shared synchronous reset must have matching widths and types.");

            // Formal state inputs become register outputs. All right-hand sides see the
            // pre-edge values, including mutually dependent equations and hold paths.
            Dictionary<string, string> signals = signature.Where(p => !states.Contains(p.Name))
                .ToDictionary(p => p.Name, p => p.Name, StringComparer.Ordinal);
            foreach (BehavioralReadState read in effect.Reads) signals[read.State] = read.State;
            if (module.Nodes.SelectMany(n => n switch
                {
                    HwOperationNode op => op.Operands,
                    HwOutputDriveNode d => new[] { d.Value },
                    HwMuxNode m => new[] { m.Condition, m.WhenTrue, m.WhenFalse },
                    HwRomReadNode rom => new[] { rom.Address },
                    _ => Array.Empty<string>()
                }).Any(id => states.Contains(id) && !signals.ContainsKey(id)))
                return Refuse("HWIR references a state input with no corresponding BIR read.");
            string Fresh(string id)
            {
                string name = "eq" + i.ToString(System.Globalization.CultureInfo.InvariantCulture) + "_" + id;
                while (!names.Add(name)) name += "_";
                return name;
            }
            foreach (HwNode node in module.Nodes)
                if (node is not HwOutputDriveNode) signals.Add(node.Id, Fresh(node.Id));
            foreach (HwNode node in module.Nodes)
            {
                switch (node)
                {
                    case HwConstantNode c:
                        nodes.Add(c with { Id = signals[c.Id] });
                        break;
                    case HwOperationNode op:
                        nodes.Add(op with { Id = signals[op.Id], Operands = op.Operands.Select(v => signals[v]).ToArray() });
                        break;
                    case HwMuxNode mux:
                        nodes.Add(mux with { Id = signals[mux.Id], Condition = signals[mux.Condition],
                            WhenTrue = signals[mux.WhenTrue], WhenFalse = signals[mux.WhenFalse] });
                        break;
                    case HwRomReadNode rom:
                        nodes.Add(rom with { Id = signals[rom.Id], Address = signals[rom.Address] });
                        break;
                    case HwOutputDriveNode drive:
                        staged.Add(new(equation.Binding.BindingId, origin.IdentityDigest, effect.Write.State,
                            effect.Write.Version, effect.Write.Type.ClrType,
                            Array.AsReadOnly(effect.Reads.Select(r => new ClockedStateReadV1(r.State, r.Version,
                                r.Value, r.Type.ClrType, r.Origin.Path, r.Origin.Start, r.Origin.Length)).ToArray()),
                            Array.AsReadOnly(effect.Write.Incoming.Select(s => new ClockedStateInputV1(s.BlockId,
                                s.Value)).ToArray()), signals[drive.Value]));
                        nodes.Add(new HwRegisterNode(state.Name, state.Type, clock.ClockPort,
                            signals[drive.Value], enable, reset, origin, HwRegisterEnablePolicy.ResetDominatesHold));
                        nodes.Add(new HwOutputDriveNode(Fresh(drive.Id), equation.OutputPort, state.Name, origin));
                        ports.Add(output with { Name = equation.OutputPort });
                        break;
                    default:
                        return Refuse("Unsupported node in register equation.");
                }
            }
        }

        HwHardwareContract contract = new HwHardwareContract(transition.SemanticId, HwModuleKind.Clocked, ports,
            new(1, 1, clock.ClockPort), reset);
        HwModule composed = new HwModule(clock.ModuleId, clock.ModuleId, ports, nodes, [], contract, primary,
            ClockDomains: [new(clock.ClockPort, clock.Edge, reset.Signal)]);
        HwDesign candidate = new HwDesign("hwir/v0.1", composed.Id, [composed],
            toolchain! with { HardwareLanguageProfile = "hwp-clocked-sync-enable-v1" }, []);
        if (staged.Count != states.Count || staged.Any(w => w.Version != 1 ||
            w.Reads.Any(r => r.Version != 0 || !states.Contains(r.State))))
            return Refuse("The simultaneous current/next state boundary is incomplete.");
        HwValidationResult validation = new FailClosedHardwareIrValidator().Validate(candidate, cancellationToken);
        if (validation.Accepted && validation.Validated is not null) writes = staged.AsReadOnly();
        return validation;
    }
}
