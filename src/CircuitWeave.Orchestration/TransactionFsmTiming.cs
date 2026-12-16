using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration;

public enum TransactionTimingKind { BoundedVariable }

/// <summary>One transaction in flight. After completion, the next enabled idle edge launches.</summary>
public enum TransactionLaunchPolicy { WhenIdleOnEnabledEdge }

/// <summary>Valid is registered on the completing edge and clears on the next enabled edge.</summary>
public enum TransactionCompletionProtocol { RegisteredValid }

/// <summary>While enable is low, the FSM, memory, result and valid retain state until reset or re-enable.</summary>
public enum TransactionStallPolicy { HoldUnlessReset }

/// <summary>
/// Conservative bounds count rising edges with enable asserted, including launch and completion.
/// The minimum is a lower bound from the control graph. No fixed latency or initiation interval is implied.
/// Reset aborts the active transaction and has priority over enable.
/// </summary>
public sealed record TransactionFsmTiming(int MinimumEnabledEdges, int MaximumEnabledEdges,
    string ClockPort, string EnablePort, string CompletionPort)
{
    public TransactionTimingKind TimingKind => TransactionTimingKind.BoundedVariable;
    public TransactionLaunchPolicy LaunchPolicy => TransactionLaunchPolicy.WhenIdleOnEnabledEdge;
    public TransactionCompletionProtocol CompletionProtocol => TransactionCompletionProtocol.RegisteredValid;
    public TransactionStallPolicy StallPolicy => TransactionStallPolicy.HoldUnlessReset;

    internal static TransactionFsmTiming From(HwTransactionFsmInterface timing) =>
        new(timing.MinimumEnabledEdges, timing.MaximumEnabledEdges,
            timing.ClockPort, timing.EnablePort, timing.CompletionPort);
}
