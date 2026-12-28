using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>Canonical envelope for a single banked RAM node; not a design validator.</summary>
public static class CanonicalBankedRamNodeV2
{
    public const int MaximumEnvelopeBytes = 131072;

    public static byte[] Serialize(HwBankedRam1R1WNode node, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try { return CanonicalHwirCodec.EncodeBankedNodeV2(node, cancellationToken); }
        catch (HwCanonicalException) { throw; }
        catch (Exception e) when (e is ArgumentException or InvalidDataException or InvalidOperationException)
        { throw new HwCanonicalException("HWI0400", "Invalid banked node: " + e.Message); }
    }

    public static HwBankedRam1R1WNode Deserialize(ReadOnlySpan<byte> payload,
        CancellationToken cancellationToken = default) =>
        CanonicalHwirCodec.DecodeBankedNodeV2(payload, cancellationToken);
}

// Node payload primitive only: the enclosing HWIR v0.2 codec must encode and
// authenticate the memory contract and source origin as well as this payload.
internal static class BankedRamNodeCodecV2
{
    internal const int MaximumPayloadBytes = 66032;

    internal static byte[] Encode(HwBankedRam1R1WNode node, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(node);
        token.ThrowIfCancellationRequested();
        byte[] payload = BankedRamProfileReaderV1.Encode(new BankedRamProfileV1(node.Id, node.Clock,
            node.ReadAddress, node.ReadEnable, node.WriteAddress, node.WriteData,
            node.WriteEnable, node.Contract.ReadDuringWrite, node.InitialBanks), token);
        if (payload.Length > MaximumPayloadBytes)
            throw new InvalidDataException("Banked RAM payload exceeds its bound.");
        token.ThrowIfCancellationRequested();
        return payload;
    }

    internal static HwBankedRam1R1WNode Decode(ReadOnlySpan<byte> payload,
        HwMemoryContract contract, HwSourceOrigin? origin, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (payload.Length > MaximumPayloadBytes)
            throw new InvalidDataException("Banked RAM payload exceeds its bound.");
        var profile = BankedRamProfileReaderV1.Read(payload, token);
        if (contract is null || contract.ReadDuringWrite != profile.Collision)
            throw new InvalidDataException("Banked RAM collision contract mismatch.");
        var node = new HwBankedRam1R1WNode(profile.Id, contract, profile.Clock,
            profile.ReadAddress, profile.ReadEnable, profile.WriteAddress, profile.WriteData,
            profile.WriteEnable, profile.Banks, origin);
        if (!payload.SequenceEqual(Encode(node, token)))
            throw new InvalidDataException("Noncanonical banked RAM payload.");
        return node;
    }
}
