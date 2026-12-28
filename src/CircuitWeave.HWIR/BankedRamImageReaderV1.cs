using System.Collections.Immutable;

namespace CircuitWeave.HWIR;

/// <summary>Reader-only draft for a complete 16-bit byte-addressed initial image.</summary>
internal static class BankedRamImageReaderV1
{
    private static ReadOnlySpan<byte> Header => "CW-RAM-IMAGE-V1\n"u8;
    internal const int BankCount = 16;
    internal const int BankSize = 4096;
    internal const int ImageSize = BankCount * BankSize;

    // Address bits 15..12 select the bank and bits 11..0 select its byte.
    // This reader does not admit a HWIR design or define memory timing.
    internal static ImmutableArray<ImmutableArray<byte>> Read(
        ReadOnlySpan<byte> input, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (input.Length != Header.Length + ImageSize || !input[..Header.Length].SequenceEqual(Header))
            throw new InvalidDataException("Unsupported banked RAM image version or length.");

        var banks = ImmutableArray.CreateBuilder<ImmutableArray<byte>>(BankCount);
        ReadOnlySpan<byte> image = input[Header.Length..];
        for (int bank = 0; bank < BankCount; bank++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            banks.Add(ImmutableArray.CreateRange(image.Slice(bank * BankSize, BankSize).ToArray()));
        }
        cancellationToken.ThrowIfCancellationRequested();
        return banks.MoveToImmutable();
    }
}
