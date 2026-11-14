using System.Text.Json;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>Architectural retire order is distinct from compiler/VLIW scheduling.</summary>
public sealed class OrderedRetireTraceComparator : IHardwareRetireTraceComparator
{
    public const int MaximumEvents = 100_000;

    public VerificationEvidence Compare(IReadOnlyList<RetireTraceEvent> golden,
        IReadOnlyList<RetireTraceEvent> rtl)
    {
        if (!Valid(golden) || !Valid(rtl))
            return Outcome(VerificationDisposition.Blocked, "HWV0612",
                "Missing, oversized or incomplete retire trace; sequence, context, lane and memory effects are mandatory.");
        if (golden.Count != rtl.Count)
            return Outcome(VerificationDisposition.Failed, "HWV0613",
                $"Retire event count mismatch: {golden.Count} vs {rtl.Count}.");
        for (int i = 0; i < golden.Count; i++)
        {
            RetireTraceEvent a = golden[i]; RetireTraceEvent b = rtl[i];
            if (a.Sequence != b.Sequence || a.ContextId != b.ContextId ||
                a.Pc != b.Pc || a.Instruction != b.Instruction ||
                a.Lane != b.Lane || a.SlotClass != b.SlotClass ||
                a.Destination != b.Destination || a.RegisterWrite != b.RegisterWrite ||
                a.Trap != b.Trap || a.MemoryEffects != b.MemoryEffects ||
                !EffectsEqual(a.OrderedMemoryEffects!, b.OrderedMemoryEffects!))
                return Outcome(VerificationDisposition.Failed, "HWV0613",
                    $"First retire mismatch at event index {i}, sequence {a.Sequence}.");
        }
        return Outcome(VerificationDisposition.Passed, null, null,
            ImmutableVerificationEvidence.HashText(JsonSerializer.Serialize(golden)));
    }

    private static bool Valid(IReadOnlyList<RetireTraceEvent>? trace)
    {
        if (trace is null || trace.Count is 0 or > MaximumEvents) return false;
        long previous = -1;
        foreach (RetireTraceEvent? e in trace)
        {
            if (e is null || e.Sequence <= previous || e.ContextId < 0 ||
                e.Lane is null or < 0 || string.IsNullOrWhiteSpace(e.SlotClass) ||
                e.Destination is null || e.RegisterWrite is null ||
                e.MemoryEffects is null || e.Trap is null ||
                e.OrderedMemoryEffects is null ||
                e.OrderedMemoryEffects.Count > 4096)
                return false;
            previous = e.Sequence;
            int expectedOrdinal = 0;
            foreach (RetireMemoryEffect? effect in e.OrderedMemoryEffects)
                if (effect is null || effect.Ordinal != expectedOrdinal++ ||
                    string.IsNullOrWhiteSpace(effect.Kind) ||
                    string.IsNullOrWhiteSpace(effect.Address) ||
                    effect.WidthBits <= 0 || effect.WidthBits > 65536 ||
                    string.IsNullOrWhiteSpace(effect.Value))
                    return false;
        }
        return true;
    }

    private static bool EffectsEqual(IReadOnlyList<RetireMemoryEffect> left,
        IReadOnlyList<RetireMemoryEffect> right) =>
        left.Count == right.Count && left.SequenceEqual(right);

    private static VerificationEvidence Outcome(VerificationDisposition status,
        string? code, string? reason, string? digest = null)
    {
        VerificationEvidence evidence = new VerificationEvidence("", VerificationStage.RetireTraceEquivalence,
            status, "", "", "", "", null, null, digest, reason)
        { DiagnosticCode = code };
        return evidence with { EvidenceId = ImmutableVerificationEvidence.ComputeId(evidence) };
    }
}

/// <summary>Exact clock-domain/cycle/signal comparison; no VLIW instruction rescheduling.</summary>
public sealed class ClockedCycleTraceComparator : IHardwareCycleTraceComparator
{
    public const int MaximumEvents = 100_000;

    public VerificationEvidence Compare(IReadOnlyList<CycleTraceEvent> golden,
        IReadOnlyList<CycleTraceEvent> rtl)
    {
        if (!Valid(golden) || !Valid(rtl))
            return Outcome(VerificationDisposition.Blocked, "HWV0614",
                "Missing, unbounded or invalid clock-domain/cycle trace.");
        if (golden.Count != rtl.Count)
            return Outcome(VerificationDisposition.Failed, "HWV0615", "Cycle trace length mismatch.");
        for (int i = 0; i < golden.Count; i++)
        {
            CycleTraceEvent a = golden[i]; CycleTraceEvent b = rtl[i];
            if (a.Cycle != b.Cycle || a.Domain != b.Domain ||
                !ImmutableVerificationEvidence.SameMap(a.Signals,b.Signals))
                return Outcome(VerificationDisposition.Failed, "HWV0615",
                    $"First clocked cycle mismatch at index {i}, cycle {a.Cycle}, domain {a.Domain}.");
        }
        return Outcome(VerificationDisposition.Passed, null, null,
            ImmutableVerificationEvidence.HashText(JsonSerializer.Serialize(golden)));
    }

    private static bool Valid(IReadOnlyList<CycleTraceEvent>? trace)
    {
        if (trace is null || trace.Count is 0 or > MaximumEvents) return false;
        Dictionary<string, long> lastByDomain = new Dictionary<string,long>(StringComparer.Ordinal);
        foreach (CycleTraceEvent? e in trace)
        {
            if (e is null || e.Cycle < 0 || string.IsNullOrWhiteSpace(e.Domain) ||
                e.Signals is null || e.Signals.Count == 0 ||
                e.Signals.Any(x => string.IsNullOrWhiteSpace(x.Key) || x.Value is null) ||
                lastByDomain.TryGetValue(e.Domain, out long previous) && e.Cycle <= previous)
                return false;
            lastByDomain[e.Domain] = e.Cycle;
        }
        return true;
    }

    private static VerificationEvidence Outcome(VerificationDisposition status,
        string? code, string? reason, string? digest = null)
    {
        VerificationEvidence evidence = new VerificationEvidence("", VerificationStage.CycleEquivalence,
            status, "", "", "", "", null, null, digest, reason)
        { DiagnosticCode = code };
        return evidence with { EvidenceId = ImmutableVerificationEvidence.ComputeId(evidence) };
    }
}
