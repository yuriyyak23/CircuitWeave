using System.Collections.Immutable;
using System.Text;
using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

// Internal draft wire profile. It is not an hwir/v0.1 node or an admitted design.
internal sealed record BankedRamProfileV1(string Id, string Clock, string ReadAddress,
    string ReadEnable, string WriteAddress, string WriteData, string WriteEnable,
    HwReadDuringWrite Collision, ImmutableArray<ImmutableArray<byte>> Banks);

internal static class BankedRamProfileReaderV1
{
    private static ReadOnlySpan<byte> Header => "CW-BANKED-RAM-V1\n"u8;

    // Seven length-prefixed ASCII identifiers, one collision byte, then the image envelope.
    internal static BankedRamProfileV1 Read(ReadOnlySpan<byte> input, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (input.Length < Header.Length || !input[..Header.Length].SequenceEqual(Header))
            throw new InvalidDataException("Unsupported banked RAM profile version.");
        int offset = Header.Length;
        string[] ids = new string[7];
        for (int i = 0; i < ids.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            if (offset >= input.Length) throw new InvalidDataException("Missing RAM identifier.");
            int length = input[offset++];
            if (length is < 1 or > 64 || input.Length - offset < length)
                throw new InvalidDataException("Invalid RAM identifier length.");
            ReadOnlySpan<byte> bytes = input.Slice(offset, length);
            for (int j = 0; j < bytes.Length; j++)
                if (!(bytes[j] is >= (byte)'A' and <= (byte)'Z' or >= (byte)'a' and <= (byte)'z' or (byte)'_' ||
                    j > 0 && bytes[j] is >= (byte)'0' and <= (byte)'9'))
                    throw new InvalidDataException("Invalid RAM identifier.");
            ids[i] = Encoding.ASCII.GetString(bytes);
            offset += length;
        }
        if (ids.Distinct(StringComparer.Ordinal).Count() != ids.Length || offset >= input.Length)
            throw new InvalidDataException("Duplicate RAM identifier or missing collision mode.");
        HwReadDuringWrite collision = input[offset++] switch
        {
            0 => HwReadDuringWrite.OldData,
            1 => HwReadDuringWrite.NewData,
            2 => HwReadDuringWrite.NoChange,
            _ => throw new InvalidDataException("Unsupported read-during-write mode.")
        };
        var banks = BankedRamImageReaderV1.Read(input[offset..], token);
        token.ThrowIfCancellationRequested();
        return new(ids[0], ids[1], ids[2], ids[3], ids[4], ids[5], ids[6], collision, banks);
    }
}
