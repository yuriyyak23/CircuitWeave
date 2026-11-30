using System.Text.Json;

namespace CircuitWeave.Contracts;

/// <summary>Shared wire-size and schema contract for bounded Core-to-Studio producer receipts.</summary>
public static class CSharpHlsProducerReceiptContractV1
{
    public const string Schema = "circuitweave.csharp-hls-receipt/v1";
    public const int MaximumBytes = 512 * 1024;

    /// <summary>Serializes a receipt only when the resulting UTF-8 JSON fits Studio's admission bound.</summary>
    public static byte[] SerializeBounded<T>(T receipt)
    {
        ArgumentNullException.ThrowIfNull(receipt);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(receipt);
        if (bytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("CWHLS2003: Producer receipt exceeds Studio's 512 KiB admission bound.");
        return bytes;
    }
}
