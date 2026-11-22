using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Bridge;

try
{
    if (args.Length != 10)
        throw new InvalidDataException("Expected workspace, inventory, inventory SHA, mapping, mapping SHA, Roslyn SHA, CSharp SHA, set manifest, set SHA and generated snapshot root.");
    byte[] mapping = ReadBounded(args[3]);
    var result = CscGeneratedOutputPreflightV1.Audit(args[0], args[1], args[2], mapping,
        args[4], args[5], args[6], args[7], args[8], args[9]);
    Console.WriteLine(JsonSerializer.Serialize(result));
    return 0;
}
catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException or
    ArgumentException or InvalidOperationException or JsonException or NotSupportedException or OverflowException)
{
    Console.Error.WriteLine(ex.GetType().Name + ": " + ex.Message);
    return 2;
}

static byte[] ReadBounded(string path)
{
    CscExecutionInventoryV1.SafeAbsolute(path, directory: false);
    using var stream = CscExecutionInventoryV1.OpenRegular(path);
    if (stream.Length is < 1 or > 8 * 1024 * 1024) throw new InvalidDataException("Mapping byte budget exceeded.");
    byte[] bytes = new byte[(int)stream.Length];
    stream.ReadExactly(bytes);
    if (stream.ReadByte() != -1) throw new InvalidDataException("Mapping changed during read.");
    return bytes;
}
