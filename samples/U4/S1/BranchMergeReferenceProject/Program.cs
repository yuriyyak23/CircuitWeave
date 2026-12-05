using System;

internal static class BranchMergeReference
{
    private static byte Evaluate(sbyte condition, byte left, byte right)
    {
        byte merged;
        if (condition < 0)
        {
            merged = unchecked((byte)(left + right));
        }
        else
        {
            merged = unchecked((byte)(left - right));
        }

        return merged;
    }

    private static byte MutatedEdges(sbyte condition, byte left, byte right) =>
        condition < 0
            ? unchecked((byte)(left - right))
            : unchecked((byte)(left + right));

    private static byte MutatedSignedness(byte conditionBits, byte left, byte right) =>
        (int)conditionBits < 0
            ? unchecked((byte)(left + right))
            : unchecked((byte)(left - right));

    public static int Main()
    {
        long swapped = 0;
        long signedness = 0;

        for (int conditionBits = 0; conditionBits < 256; conditionBits++)
        {
            var condition = unchecked((sbyte)conditionBits);
            for (int left = 0; left < 256; left++)
            for (int right = 0; right < 256; right++)
            {
                byte expected = Evaluate(condition, (byte)left, (byte)right);
                swapped += MutatedEdges(condition, (byte)left, (byte)right) != expected ? 1 : 0;
                signedness += MutatedSignedness((byte)conditionBits, (byte)left, (byte)right) != expected ? 1 : 0;
            }
        }

        const long vectorCount = 256L * 256 * 256;
        if (swapped == 0 || signedness == 0)
        {
            Console.Error.WriteLine("A branch merge mutation survived.");
            return 1;
        }

        Console.WriteLine($"Reference vectors {vectorCount} passed.");
        Console.WriteLine($"Swapped-edge mutant mismatches {swapped}.");
        Console.WriteLine($"Unsigned-condition mutant mismatches {signedness}.");
        return 0;
    }
}
