using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

internal static class CSharpHlsCompanionBindCommand
{
    public static int Run(string[] args)
    {
        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
            {
                if (i + 1 >= args.Length || args[i] is not ("--capture" or "--capture-sha256" or "--context" or "--output" or
                    "--generator-attestation-public-key" or "--generator-attestation-public-key-sha256" or "--generator-attestation-key-id" or
                    "--generator-request-pins" or "--generator-request-pins-sha256") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown, duplicated or valueless companion-bind option.");
            }
            foreach (string required in new[] { "--capture", "--capture-sha256", "--context", "--output" })
                if (!options.ContainsKey(required)) throw new ArgumentException("Missing option " + required + ".");
            if (!CSharpHlsGeneratorAttestationTrustReaderV1.TryRead(options, out CSharpHlsGeneratorAttestationTrustV1? generatorTrust, out string? trustError))
            {
                Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS1017", message = trustError }));
                return 2;
            }
            if (new[] { "--capture", "--context", "--output" }.Any(name => !Path.IsPathFullyQualified(options[name])))
                throw new ArgumentException("Capture, context and output paths must be absolute.");

            byte[] capture = ReadBounded(options["--capture"], CSharpHlsRequestReaderV2.MaxRequestBytes, "capture");
            byte[] context = ReadBounded(options["--context"], CSharpHlsSemanticRequestFactoryV1.MaxSemanticContextBytes,
                "semantic context");
            CSharpHlsSemanticContextBindingResultV1 result = CSharpHlsSemanticRequestFactoryV1.BindCompanionToCapture(
                capture, options["--capture-sha256"], context, generatorTrust);
            if (result.Status != "Ready" || result.ContextBytes is null)
            {
                Console.Error.WriteLine(JsonSerializer.Serialize(new { status = result.Status, code = result.Code, message = result.Message }));
                return 2;
            }
            string output = Path.GetFullPath(options["--output"]);
            if (!Directory.Exists(Path.GetDirectoryName(output)) || File.Exists(output) || Directory.Exists(output))
                throw new InvalidDataException("Bound context output must be a new file in an existing directory.");
            WriteNew(output, result.ContextBytes);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = result.Status, code = result.Code, contextSha256 = result.ContextSha256, output
            }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or
            ArgumentException or JsonException or CryptographicException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS2011", message = ex.Message }));
            return 2;
        }
    }

    private static byte[] ReadBounded(string path, int maximumBytes, string label)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 || stream.Length > maximumBytes)
            throw new InvalidDataException("The " + label + " is outside its byte bound.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1) throw new InvalidDataException("The " + label + " changed while being read.");
        return bytes;
    }

    private static void WriteNew(string path, byte[] bytes)
    {
        string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            { stream.Write(bytes); stream.Flush(flushToDisk: true); }
            File.Move(temporary, path, overwrite: false);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }
}
