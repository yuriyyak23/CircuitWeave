sealed record ClassAttempt(int SlotClass, bool Present, bool LegalityAllowed, bool OuterAllowed,
    bool HardPinned = false, int PinnedLane = -1, byte PermittedLanes = byte.MaxValue,
    bool Opportunistic = true, bool HasStableDonor = false, byte StableDonorMask = byte.MaxValue,
    int PreviousLane = -1);

sealed class ClassScenario
{
    public bool TypedSlotEnabled { get; set; } = true;
    public bool TemplateValid { get; set; }
    public bool ReplayActive { get; set; }
    public bool DomainMatches { get; set; }
    public int[] Occupied { get; } = new int[6];
    public int[] TemplateFree { get; } = new int[6];
    public byte InitialLaneOccupancy { get; set; }
    public List<ClassAttempt> Attempts { get; } = [];
}

sealed record ClassAttemptResult(int SlotClass, bool Present, bool TemplateFastPathConsumed, bool ClassCapacityAllowed,
    bool ClassCapacityRejected, bool LegalityRejected, bool OuterRejected, bool LaneRejected, bool Committed,
    string? CapacityRejectKind, int SelectedLane);

sealed record ClassOutcome(bool TemplateHit, int[] FinalOccupied, int[] RemainingTemplateBudget,
    IReadOnlyList<ClassAttemptResult> Attempts);

static class ClassAdmissionModel
{
    // SlotClass values and W=8 fixed-topology capacities from SlotClassDefinitions.cs.
    private static readonly int[] Totals = [4, 2, 1, 1, 1, 1];
    private static readonly int[][] Aliases = [[], [], [5], [4], [3], [2]];

    public static List<ClassScenario> BuildCases()
    {
        List<ClassScenario> cases = [];

        ClassScenario rejectedAfterFastPath = Base(template: true);
        rejectedAfterFastPath.TemplateFree[0] = 1;
        rejectedAfterFastPath.Attempts.Add(new(0, true, false, true));
        rejectedAfterFastPath.Attempts.Add(new(0, true, true, true));
        cases.Add(rejectedAfterFastPath);

        ClassScenario acceptedExhaustsLiveCapacity = Base(template: true);
        acceptedExhaustsLiveCapacity.Occupied[0] = 3;
        acceptedExhaustsLiveCapacity.TemplateFree[0] = 1;
        acceptedExhaustsLiveCapacity.Attempts.Add(new(0, true, true, true));
        acceptedExhaustsLiveCapacity.Attempts.Add(new(0, true, true, true));
        cases.Add(acceptedExhaustsLiveCapacity);

        ClassScenario dmaMatrixAlias = Base(template: true);
        dmaMatrixAlias.TemplateFree[2] = 1;
        dmaMatrixAlias.TemplateFree[5] = 1;
        dmaMatrixAlias.Attempts.Add(new(2, true, true, true));
        dmaMatrixAlias.Attempts.Add(new(5, true, true, true)); // physical lane 6 was committed by DMA.
        cases.Add(dmaMatrixAlias);

        ClassScenario branchSystemAliasFallback = Base(template: false);
        branchSystemAliasFallback.Attempts.Add(new(3, true, true, true));
        branchSystemAliasFallback.Attempts.Add(new(4, true, true, true));
        cases.Add(branchSystemAliasFallback);

        ClassScenario unclassifiedBypassesCapacity = Base(template: true);
        unclassifiedBypassesCapacity.Occupied[0] = 4;
        unclassifiedBypassesCapacity.Attempts.Add(new(7, true, true, true));
        cases.Add(unclassifiedBypassesCapacity);

        ClassScenario typedDisabledLegacy = Base(template: true);
        typedDisabledLegacy.TypedSlotEnabled = false;
        typedDisabledLegacy.Occupied[0] = 4;
        typedDisabledLegacy.Attempts.Add(new(0, true, true, true));
        cases.Add(typedDisabledLegacy);

        ClassScenario templateMismatchFallsBack = Base(template: true);
        templateMismatchFallsBack.Occupied[0] = 3;
        templateMismatchFallsBack.TemplateFree[0] = 2;
        templateMismatchFallsBack.Attempts.Add(new(0, true, true, true));
        cases.Add(templateMismatchFallsBack);

        ClassScenario domainMismatchFallsBack = Base(template: true);
        domainMismatchFallsBack.DomainMatches = false;
        domainMismatchFallsBack.TemplateFree[0] = 1;
        domainMismatchFallsBack.Attempts.Add(new(0, true, true, true));
        cases.Add(domainMismatchFallsBack);

        ClassScenario hardPinned = Base(template: false);
        hardPinned.Attempts.Add(new(0, true, true, true, HardPinned: true, PinnedLane: 5));
        cases.Add(hardPinned);

        ClassScenario replayHint = Base(template: false);
        replayHint.InitialLaneOccupancy = 0b0000_0001;
        replayHint.Attempts.Add(new(0, true, true, true, PreviousLane: 3));
        cases.Add(replayHint);

        ClassScenario donorMask = Base(template: false);
        donorMask.InitialLaneOccupancy = 0b0000_0001;
        donorMask.Attempts.Add(new(0, true, true, true, HasStableDonor: true, StableDonorMask: 0b0000_0010, PreviousLane: 3));
        cases.Add(donorMask);

        Random random = new(0x51_07_2026);
        for (int n = 0; n < 253; n++)
        {
            ClassScenario s = Base(template: random.Next(2) != 0);
            s.TypedSlotEnabled = random.Next(8) != 0;
            s.ReplayActive = random.Next(4) != 0;
            s.DomainMatches = random.Next(8) != 0;
            for (int c = 0; c < 6; c++)
            {
                s.Occupied[c] = random.Next(Totals[c] + 1);
                s.TemplateFree[c] = random.Next(Totals[c] + 1);
            }
            for (int i = 0; i < 4; i++)
                s.Attempts.Add(new(random.Next(8), random.Next(6) != 0, random.Next(7) != 0,
                    random.Next(7) != 0, HardPinned: random.Next(8) == 0, PinnedLane: random.Next(-1, 9),
                    PermittedLanes: (byte)random.Next(256), Opportunistic: random.Next(5) != 0,
                    HasStableDonor: s.ReplayActive && random.Next(4) == 0, StableDonorMask: (byte)random.Next(1, 256),
                    PreviousLane: random.Next(-1, 9)));
            cases.Add(s);
        }
        return cases;
    }

    public static ClassOutcome Evaluate(ClassScenario scenario)
    {
        int[] occupied = (int[])scenario.Occupied.Clone();
        byte laneOccupancy = scenario.InitialLaneOccupancy;
        bool compatible = Enumerable.Range(0, 6).All(c => RawFree(occupied, c) >= scenario.TemplateFree[c]);
        bool templateHit = scenario.TemplateValid && scenario.ReplayActive && scenario.DomainMatches && compatible;
        int[] budget = templateHit ? (int[])scenario.TemplateFree.Clone() : new int[6];
        List<ClassAttemptResult> result = [];
        int committedCount = 0;

        foreach (ClassAttempt attempt in scenario.Attempts)
        {
            bool fast = false, classAllowed = true, classReject = false;
            string? rejectKind = null;
            int cls = attempt.SlotClass;
            bool typedClass = cls != 7;
            if (attempt.Present && scenario.TypedSlotEnabled && typedClass)
            {
                if ((uint)cls < 6 && templateHit && budget[cls] > 0)
                {
                    // Source mutates this before legality and outer gates; a later rejection does not roll it back.
                    budget[cls]--;
                    fast = true;
                }
                else if (!HasFreeCapacity(occupied, cls))
                {
                    classAllowed = false;
                    classReject = true;
                    rejectKind = committedCount == 0 ? "StaticClassOvercommit" : "DynamicClassExhaustion";
                }
            }

            bool legalityReject = attempt.Present && classAllowed && !attempt.LegalityAllowed;
            bool outerReject = attempt.Present && classAllowed && attempt.LegalityAllowed && !attempt.OuterAllowed;
            int selectedLane = -1;
            bool stageA = attempt.Present && classAllowed && attempt.LegalityAllowed && attempt.OuterAllowed;
            bool laneAllowed = !scenario.TypedSlotEnabled || !stageA || TryMaterializeLane(attempt, cls, laneOccupancy,
                scenario.ReplayActive, out selectedLane);
            bool laneReject = stageA && scenario.TypedSlotEnabled && !laneAllowed;
            bool committed = stageA && laneAllowed;
            if (committed && scenario.TypedSlotEnabled && (uint)selectedLane < 8)
                laneOccupancy |= (byte)(1 << selectedLane);
            if (committed && scenario.TypedSlotEnabled && typedClass && (uint)cls < 6)
            {
                // SMT calls IncrementOccupancy only after a successful typed-path commit.
                occupied[cls]++;
                committedCount++;
            }
            else if (committed && scenario.TypedSlotEnabled && !typedClass)
            {
                committedCount++;
            }
            result.Add(new(cls, attempt.Present, fast, classAllowed, classReject, legalityReject,
                outerReject, laneReject, committed, rejectKind, selectedLane));
        }
        return new(templateHit, occupied, budget, result);
    }

    public static void AssertDirectedCases(IReadOnlyList<ClassScenario> cases)
    {
        static void Require(bool condition, string name)
        {
            if (!condition) throw new InvalidDataException("Class-admission directed oracle failed: " + name);
        }
        ClassOutcome rejectedFastPath = Evaluate(cases[0]);
        // Debug aid kept in assertion text: all fields describe the explicit source transition.
        Require(rejectedFastPath.TemplateHit && rejectedFastPath.Attempts[0].TemplateFastPathConsumed &&
            rejectedFastPath.Attempts[0].LegalityRejected && !rejectedFastPath.Attempts[0].Committed &&
            !rejectedFastPath.Attempts[1].TemplateFastPathConsumed && rejectedFastPath.Attempts[1].Committed &&
            rejectedFastPath.RemainingTemplateBudget[0] == 0 && rejectedFastPath.FinalOccupied[0] == 1,
            "failed legality consumes template budget without rolling it back; second live-capacity fallback commits");

        ClassOutcome exhausted = Evaluate(cases[1]);
        Require(exhausted.Attempts[0].Committed && exhausted.FinalOccupied[0] == 4 &&
            exhausted.Attempts[1].ClassCapacityRejected && exhausted.Attempts[1].CapacityRejectKind == "DynamicClassExhaustion",
            "commit updates live occupancy and closes class capacity");

        ClassOutcome dmaMatrix = Evaluate(cases[2]);
        Require(dmaMatrix.Attempts[0].Committed && dmaMatrix.Attempts[1].TemplateFastPathConsumed &&
            dmaMatrix.Attempts[1].ClassCapacityAllowed && dmaMatrix.Attempts[1].LaneRejected &&
            !dmaMatrix.Attempts[1].Committed && dmaMatrix.FinalOccupied[2] == 1 && dmaMatrix.FinalOccupied[5] == 0,
            "DMA and MatrixTile share lane 6 after fast-path class admission");

        ClassOutcome branchSystem = Evaluate(cases[3]);
        Require(branchSystem.Attempts[0].Committed && branchSystem.Attempts[1].ClassCapacityRejected &&
            branchSystem.FinalOccupied[3] == 1 && branchSystem.FinalOccupied[4] == 0,
            "Branch and System fallback capacity shares lane 7");

        Require(Evaluate(cases[8]).Attempts[0].Committed && Evaluate(cases[8]).Attempts[0].SelectedLane == 5,
            "HardPinned lane materialization uses the exact pinned lane independent of class mask");
        Require(Evaluate(cases[9]).Attempts[0].SelectedLane == 3,
            "ClassFlexible replay hint reuses the previous lane when it remains free");
        Require(Evaluate(cases[10]).Attempts[0].SelectedLane == 1,
            "opportunistic ClassFlexible lane selection is constrained by the stable donor mask");

        ClassOutcome unclassified = Evaluate(cases[4]);
        Require(unclassified.Attempts[0].ClassCapacityAllowed && !unclassified.Attempts[0].TemplateFastPathConsumed &&
            unclassified.Attempts[0].Committed && unclassified.FinalOccupied[0] == 4,
            "Unclassified bypasses typed class capacity");

        ClassOutcome legacy = Evaluate(cases[5]);
        Require(legacy.Attempts[0].Committed && legacy.FinalOccupied[0] == 4 && !legacy.Attempts[0].TemplateFastPathConsumed,
            "legacy mode does not update typed class state");

        Require(!Evaluate(cases[6]).TemplateHit && Evaluate(cases[6]).Attempts[0].Committed,
            "template capacity mismatch falls back to live capacity");
        Require(!Evaluate(cases[7]).TemplateHit && Evaluate(cases[7]).Attempts[0].Committed,
            "domain mismatch disables template fast path");
    }

    private static ClassScenario Base(bool template)
    {
        ClassScenario s = new() { TemplateValid = template, ReplayActive = true, DomainMatches = true };
        for (int c = 0; c < 6; c++) s.TemplateFree[c] = Totals[c];
        return s;
    }

    private static int RawFree(int[] occupied, int slotClass) => Totals[slotClass] - occupied[slotClass];

    private static bool HasFreeCapacity(int[] occupied, int slotClass)
    {
        if ((uint)slotClass >= 6) return false;
        int free = RawFree(occupied, slotClass);
        if (free <= 0) return false;
        int aliasesOccupied = Aliases[slotClass].Sum(alias => occupied[alias]);
        return free - aliasesOccupied > 0;
    }

    private static bool TryMaterializeLane(ClassAttempt attempt, int slotClass, byte occupancy, bool replayActive,
        out int selectedLane)
    {
        selectedLane = -1;
        if (attempt.HardPinned)
        {
            if ((uint)attempt.PinnedLane >= 8 || (occupancy & (1 << attempt.PinnedLane)) != 0 ||
                (attempt.PermittedLanes & (1 << attempt.PinnedLane)) == 0) return false;
            selectedLane = attempt.PinnedLane;
            return true;
        }

        byte classMask = slotClass switch
        {
            0 => 0b0000_1111, 1 => 0b0011_0000, 2 or 5 => 0b0100_0000,
            3 or 4 => 0b1000_0000, 7 => byte.MaxValue,
            _ => throw new InvalidDataException("Unknown SlotClass cannot be materialized by SlotClassLaneMap.")
        };
        byte free = (byte)(classMask & ~occupancy & attempt.PermittedLanes);
        if (attempt.Opportunistic && attempt.HasStableDonor) free &= attempt.StableDonorMask;
        if (free == 0) return false;
        if (replayActive && (uint)attempt.PreviousLane < 8 && (free & (1 << attempt.PreviousLane)) != 0)
            selectedLane = attempt.PreviousLane;
        else
            selectedLane = System.Numerics.BitOperations.TrailingZeroCount((uint)free);
        return true;
    }
}
