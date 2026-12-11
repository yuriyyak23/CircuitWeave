using System;

internal static class ThreeWayBranchMergeReference
{
    public static byte Evaluate(bool useSum, bool useFold, byte left, byte right)
    {
        byte stable = left;
        byte selected;
        if (useSum)
        {
            selected = unchecked((byte)(left + right));
        }
        else if (useFold)
        {
            selected = unchecked((byte)(right ^ 0xA7));
        }
        else
        {
            selected = unchecked((byte)(left - right));
        }

        if (selected == stable)
        {
            return unchecked((byte)(selected ^ 0x3C));
        }

        return unchecked((byte)(selected + 5));
    }

    private static byte MutatedIncoming(bool useSum, bool useFold, byte left, byte right)
    {
        byte stable = left;
        byte selected;
        if (useSum) selected = unchecked((byte)(left + right));
        else if (useFold) selected = right;
        else selected = unchecked((byte)(left - right));
        return selected == stable ? unchecked((byte)(selected ^ 0x3C)) : unchecked((byte)(selected + 5));
    }

    private static byte CheckedOverflowRefusal(bool useSum, bool useFold, byte left, byte right)
    {
        byte selected;
        if (useSum) selected = checked((byte)(left + right));
        else if (useFold) selected = unchecked((byte)(right ^ 0xA7));
        else selected = unchecked((byte)(left - right));
        return selected;
    }

    public static int Main()
    {
        long cases = 0;
        long mutationMismatches = 0;
        for (int first = 0; first < 2; first++)
        for (int second = 0; second < 2; second++)
        for (int left = 0; left < 256; left++)
        for (int right = 0; right < 256; right++)
        {
            bool useSum = first != 0, useFold = second != 0;
            byte expected = Evaluate(useSum, useFold, (byte)left, (byte)right);
            mutationMismatches += MutatedIncoming(useSum, useFold, (byte)left, (byte)right) != expected ? 1 : 0;
            cases++;
        }
        if (cases != 262_144 || mutationMismatches == 0)
        {
            Console.Error.WriteLine("Three-way reference or incoming-edge mutation gate failed.");
            return 1;
        }
        bool checkedOverflowObserved = false;
        try { _ = CheckedOverflowRefusal(true, false, 255, 1); }
        catch (OverflowException) { checkedOverflowObserved = true; }
        if (!checkedOverflowObserved)
        {
            Console.Error.WriteLine("Explicit checked overflow semantics were not observed.");
            return 1;
        }
        Console.WriteLine($"Reference vectors {cases} passed; same-typed incoming-value mutant mismatches {mutationMismatches}; checked overflow observed.");
        return 0;
    }
}
