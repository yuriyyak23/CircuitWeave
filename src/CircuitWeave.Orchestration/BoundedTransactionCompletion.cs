using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

/// <summary>Enabled-edge bounds for the source-derived transaction FSM candidate.</summary>
public sealed record BoundedTransactionCompletion
{
    private BoundedTransactionCompletion(int maximumCompletion, int maximumReissue, string clock)
    {
        MaximumCompletionEnabledEdges = maximumCompletion;
        MaximumReissueEnabledEdges = maximumReissue;
        ClockDomain = clock;
    }

    public string Schema => "circuitweave.bounded-transaction-completion/v1";
    public string Kind => "BoundedVariable";
    public int MaximumCompletionEnabledEdges { get; }
    public int MaximumReissueEnabledEdges { get; }
    public string ClockDomain { get; }
    public string StartPolicy => "AutomaticFromIdleOnEnabledEdge";
    public string CompletionSignal => HwClockedProfiles.ValidOutput;
    public string EnableSignal => "enable";
    public string StallSemantics => "HoldWhenDisabledResetDominates";

    internal static BoundedTransactionCompletion FromValidated(HwValidatedDesign validated)
    {
        var bit = new HwBitVectorType(1);
        if (validated.Design.Modules is not [var module] ||
            module.Contract?.Timing is not { LatencyCycles: >= 2 and <= 65536, ClockDomain: { Length: > 0 } clock } timing ||
            timing.InitiationInterval != timing.LatencyCycles ||
            !module.Ports.Any(p => p.Name == clock && p.Kind == HwSignalKind.Clock &&
                p.Direction == HwPortDirection.Input && p.Type == bit) ||
            !module.Ports.Any(p => p.Name == "enable" && p.Direction == HwPortDirection.Input && p.Type == bit) ||
            !module.Ports.Any(p => p.Name == HwClockedProfiles.ValidOutput && p.Direction == HwPortDirection.Output &&
                p.Type == bit && p.ClockDomain == clock) ||
            !module.Nodes.OfType<HwRegisterNode>().Any() ||
            module.Nodes.OfType<HwRegisterNode>().Any(r => r.Enable != "enable" ||
                r.EnablePolicy != HwRegisterEnablePolicy.ResetDominatesHold))
            throw new InvalidDataException("Transaction FSM has incompatible enabled-edge bounds or completion interface.");
        return new(timing.LatencyCycles, timing.InitiationInterval, clock);
    }
}