namespace CircuitWeave.Orchestration;

/// <summary>Versioned, transport-neutral description of bounded transaction completion.</summary>
public sealed record BoundedTransactionCompletion
{
    public BoundedTransactionCompletion(TransactionFsmTiming timing)
    {
        MinimumCompletionEnabledEdges = timing.MinimumEnabledEdges;
        MaximumCompletionEnabledEdges = timing.MaximumEnabledEdges;
        ClockDomain = timing.ClockPort;
        CompletionSignal = timing.CompletionPort;
        EnableSignal = timing.EnablePort;
    }

    public string Schema => "circuitweave.bounded-transaction-completion/v1";
    public string Kind => "BoundedVariable";
    public int MinimumCompletionEnabledEdges { get; }
    public int MaximumCompletionEnabledEdges { get; }
    public int MaximumReissueEnabledEdges => MaximumCompletionEnabledEdges;
    public string ClockDomain { get; }
    public string StartPolicy => "AutomaticFromIdleOnEnabledEdge";
    public string CompletionSignal { get; }
    public string EnableSignal { get; }
    public string StallSemantics => "HoldWhenDisabledResetDominates";
}