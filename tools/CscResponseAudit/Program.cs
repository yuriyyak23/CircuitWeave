using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Bridge;

// This isolated process must receive independent pins from its caller. It never
// turns a matching inventory into source admission or execution attestation.
try
{
    if (args.Length != 7)
        throw new InvalidDataException("Expected workspace, manifest, manifest SHA, mapping, mapping SHA, Roslyn SHA and CSharp SHA.");
    CscExecutionInventoryV1.SafeAbsolute(args[3], directory: false);
    using var stream = CscExecutionInventoryV1.OpenRegular(args[3]);
    if (stream.Length is < 1 or > 8 * 1024 * 1024)
        throw new InvalidDataException("Mapping byte budget exceeded.");
    byte[] mapping = new byte[(int)stream.Length];
    stream.ReadExactly(mapping);
    if (stream.ReadByte() != -1)
        throw new InvalidDataException("Mapping changed during read.");
    var result = CscResponseInventoryAuditV1.Audit(args[0], args[1], args[2], mapping, args[4], args[5], args[6]);
    Console.WriteLine(JsonSerializer.Serialize(result));
    return 0;
}
catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or ArgumentException or
    InvalidOperationException or JsonException or NotSupportedException or OverflowException)
{
    Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
    return 2;
}
