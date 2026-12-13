using System.Security.Cryptography;
using System.Text;

internal static class AluVectors
{
    private const int VectorCount = 131_072;
    private const int BytesPerLine = 9;
    private const string ExpectedSha256 = "b3848c05c1c8548428ebfd17e126c10d55382ccffba34a5a7e30e7f0061fbf81";

    public static void Validate(byte[] vectors)
    {
        ArgumentNullException.ThrowIfNull(vectors);
        if (vectors.Length != VectorCount * BytesPerLine)
            throw new InvalidDataException($"Expected {VectorCount} fixed-width LF vectors, got {vectors.Length} bytes.");

        for (int index = 0; index < VectorCount; index++)
        {
            int offset = index * BytesPerLine;
            int a = (index >> 9) & 0xff;
            int b = (index >> 1) & 0xff;
            int carryIn = index & 1;
            uint expected = Pack(index, a, b, carryIn);

            uint actual = 0;
            for (int column = 0; column < 8; column++)
            {
                int digit = HexValue(vectors[offset + column]);
                if (digit < 0)
                    throw new InvalidDataException($"Vector {index} contains a non-lowercase-hex byte at column {column}.");
                actual = (actual << 4) | (uint)digit;
            }
            if (vectors[offset + 8] != (byte)'\n')
                throw new InvalidDataException($"Vector {index} is not terminated by one LF byte.");
            if (actual != expected)
                throw new InvalidDataException($"Vector {index} mismatch: expected {expected:x8}, got {actual:x8}.");
        }

        string sha256 = Convert.ToHexStringLower(SHA256.HashData(vectors));
        if (!string.Equals(sha256, ExpectedSha256, StringComparison.Ordinal))
            throw new InvalidDataException($"Vector file SHA-256 mismatch: {sha256}.");
    }

    public static void SelfTest(byte[] vectors)
    {
        Validate(vectors);

        // The output tuple occupies bits [12:0] as result, CY, AC, Z, S, P.
        // Flip every result bit and every individual flag in a known vector.
        for (int bit = 0; bit < 13; bit++)
        {
            byte[] mutation = (byte[])vectors.Clone();
            ToggleNibbleBit(mutation, bit);
            ExpectRefusal(mutation, $"accepted output-bit mutation {bit}");
        }

        byte[] reordered = (byte[])vectors.Clone();
        byte[] first = reordered.AsSpan(0, BytesPerLine).ToArray();
        reordered.AsSpan(BytesPerLine, BytesPerLine).CopyTo(reordered);
        first.CopyTo(reordered.AsSpan(BytesPerLine));
        ExpectRefusal(reordered, "accepted reordered first vectors");

        byte[] truncated = vectors.AsSpan(0, vectors.Length - 1).ToArray();
        ExpectRefusal(truncated, "accepted truncated vector file");

        byte[] wrongLineEnding = (byte[])vectors.Clone();
        wrongLineEnding[BytesPerLine - 1] = (byte)'\r';
        ExpectRefusal(wrongLineEnding, "accepted CRLF/non-LF line ending");

        byte[] nonAscii = (byte[])vectors.Clone();
        nonAscii[0] = 0xff;
        ExpectRefusal(nonAscii, "accepted non-ASCII vector byte");
    }

    private static uint Pack(int index, int a, int b, int carryIn)
    {
        int carry = carryIn;
        int result = 0;
        int carryIntoBitFour = 0;
        int carryOut;

        // Ripple a full adder across all eight bit positions. The carry entering
        // bit four is the auxiliary-carry flag, and the final carry is CY.
        for (int bit = 0; bit < 8; bit++)
        {
            int aBit = (a >> bit) & 1;
            int bBit = (b >> bit) & 1;
            int sumBit = aBit ^ bBit ^ carry;
            int nextCarry = (aBit & bBit) | (aBit & carry) | (bBit & carry);
            result |= sumBit << bit;
            if (bit == 3) carryIntoBitFour = nextCarry;
            carry = nextCarry;
        }
        carryOut = carry;

        int parityReduction = 0;
        for (int bit = 0; bit < 8; bit++)
            parityReduction ^= (result >> bit) & 1;
        int parityEven = parityReduction ^ 1;
        int zero = result == 0 ? 1 : 0;
        int sign = (result >> 7) & 1;

        uint outputs = ((uint)result << 5) | ((uint)carryOut << 4) |
            ((uint)carryIntoBitFour << 3) | ((uint)zero << 2) |
            ((uint)sign << 1) | (uint)parityEven;
        return ((uint)index << 13) | outputs;
    }

    private static void ToggleNibbleBit(byte[] bytes, int outputBit)
    {
        // Mutate the last hexadecimal digit of vector zero. The low four output
        // bits are the last hex digit; higher output bits live in the preceding digit.
        const int hexIndex = 0;
        int nibble = 7 - (outputBit / 4);
        int bitInNibble = outputBit % 4;
        int byteIndex = hexIndex + nibble;
        int value = HexValue(bytes[byteIndex]);
        value ^= 1 << bitInNibble;
        bytes[byteIndex] = (byte)(value < 10 ? '0' + value : 'a' + value - 10);
    }

    private static int HexValue(byte value) => value switch
    {
        >= (byte)'0' and <= (byte)'9' => value - '0',
        >= (byte)'a' and <= (byte)'f' => value - 'a' + 10,
        _ => -1
    };

    private static void ExpectRefusal(byte[] candidate, string message)
    {
        try
        {
            Validate(candidate);
        }
        catch (InvalidDataException)
        {
            return;
        }
        throw new InvalidOperationException(message);
    }
}
