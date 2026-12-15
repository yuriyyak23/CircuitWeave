using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.HWIR;

/// <summary>
/// Immutable bytes for the first bounded ROM lookup payload profile. This value does not
/// establish source intent, source closure, a canonical HWIR node, or producer admission.
/// </summary>
public sealed class RomLookupPayloadV1
{
    /// <summary>Profile ID bound by this payload contract.</summary>
    public const string ProfileId = "hwp-rom-lookup-u8x256-u1-v1";
    private const string DigestDomain = "CircuitWeave/HWIR/rom-lookup-payload/v1";

    private RomLookupPayloadV1(ImmutableArray<byte> entries, string payloadSha256)
    {
        Entries = entries;
        PayloadSha256 = payloadSha256;
    }

    /// <summary>Number of ordered table entries.</summary>
    public int Depth => 256;
    /// <summary>Unsigned input address width.</summary>
    public int AddressWidth => 8;
    /// <summary>Unsigned two-state output word width.</summary>
    public int WordWidth => 1;
    /// <summary>Immutable copy of the ordered table bytes.</summary>
    public ImmutableArray<byte> Entries { get; }
    /// <summary>Domain-separated SHA-256 of the ordered table bytes.</summary>
    public string PayloadSha256 { get; }

    /// <summary>Strictly reads the v1 ROM payload profile and copies its bytes into immutable storage.</summary>
    public static bool TryRead(int version, string? profileId, int addressWidth, bool addressSigned,
        int wordWidth, bool wordSigned, bool wordFourState, int depth, ReadOnlySpan<byte> entries,
        string? expectedPayloadSha256, out RomLookupPayloadV1? payload, out string? refusal)
    {
        payload = null;
        refusal = null;
        if (version != 1)
            return Refuse("ROM payload contract version is unsupported.", out refusal);
        if (!string.Equals(profileId, ProfileId, StringComparison.Ordinal))
            return Refuse("ROM lookup profile ID is unsupported.", out refusal);
        if (addressWidth != 8 || addressSigned || wordWidth != 1 || wordSigned || wordFourState)
            return Refuse("ROM lookup requires an unsigned u8 address and unsigned two-state u1 result.", out refusal);
        if (depth != 256 || entries.Length != 256)
            return Refuse("ROM lookup depth and ordered payload length must both be 256.", out refusal);
        if (entries.ContainsAnyExcept((byte)0, (byte)1))
            return Refuse("ROM lookup entries must be exactly zero or one.", out refusal);
        if (!IsLowercaseSha256(expectedPayloadSha256))
            return Refuse("ROM payload digest must be lowercase SHA-256.", out refusal);

        string actualSha256 = ComputePayloadSha256(entries);
        if (!string.Equals(actualSha256, expectedPayloadSha256, StringComparison.Ordinal))
            return Refuse("ROM payload digest does not match the ordered entry bytes.", out refusal);

        payload = new(ImmutableArray.CreateRange(entries.ToArray()), actualSha256);
        return true;
    }

    /// <summary>Computes the ADR-0021 domain-separated digest over the raw ordered entry bytes.</summary>
    public static string ComputePayloadSha256(ReadOnlySpan<byte> entries)
    {
        byte[] domain = Encoding.ASCII.GetBytes(DigestDomain);
        byte[] preimage = new byte[domain.Length + 1 + entries.Length];
        domain.CopyTo(preimage, 0);
        entries.CopyTo(preimage.AsSpan(domain.Length + 1));
        return Convert.ToHexStringLower(SHA256.HashData(preimage));
    }

    /// <summary>Recomputes the digest from the stored immutable bytes.</summary>
    public bool VerifyPayloadSha256() =>
        Entries.Length == Depth &&
        string.Equals(ComputePayloadSha256(Entries.AsSpan()), PayloadSha256, StringComparison.Ordinal);

    private static bool IsLowercaseSha256(string? value)
    {
        if (value is not { Length: 64 }) return false;
        foreach (char character in value)
            if (character is not (>= '0' and <= '9') and not (>= 'a' and <= 'f'))
                return false;
        return true;
    }

    private static bool Refuse(string reason, out string? refusal)
    {
        refusal = reason;
        return false;
    }
}
