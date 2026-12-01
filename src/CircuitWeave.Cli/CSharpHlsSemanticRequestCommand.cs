using System.Text.Json;
using System.Text.Json.Serialization;

namespace CircuitWeave.Cli;

internal static class CSharpHlsSemanticRequestCommand
{
    private static readonly JsonSerializerOptions StrictJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 16
    };

    public static int Run(string[] args)
    {
        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
            {
                if (i + 1 >= args.Length || args[i] is not ("--capture" or "--capture-sha256" or "--context" or "--output" or
                    "--generator-attestation-public-key" or "--generator-attestation-public-key-sha256" or "--generator-attestation-key-id") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown, duplicated or valueless request-from-capture option.");
            }
            foreach (string required in new[] { "--capture", "--capture-sha256", "--context", "--output" })
                if (!options.ContainsKey(required)) throw new ArgumentException("Missing option " + required + ".");
            if (!CSharpHlsGeneratorAttestationTrustReaderV1.TryRead(options, out var generatorTrust, out string? trustError))
            {
                Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS1017", message = trustError }));
                return 2;
            }
            if (!Path.IsPathFullyQualified(options["--capture"]) || !Path.IsPathFullyQualified(options["--context"]) ||
                !Path.IsPathFullyQualified(options["--output"]))
                throw new ArgumentException("Capture, context and output paths must be absolute.");

            byte[] capture = ReadBoundedFile(options["--capture"], CSharpHlsRequestReaderV2.MaxRequestBytes,
                "capture");
            byte[] contextBytes = ReadBoundedFile(options["--context"],
                CSharpHlsSemanticRequestFactoryV1.MaxSemanticContextBytes, "semantic context");
            if (contextBytes.Length is < 1 or > CSharpHlsSemanticRequestFactoryV1.MaxSemanticContextBytes)
                throw new InvalidDataException("Semantic context must be between 1 byte and 12 MiB.");
            CSharpHlsSemanticRequestFactoryV1.RejectDuplicateProperties(contextBytes);
            CSharpHlsSemanticRequestContextV1 context = JsonSerializer.Deserialize<CSharpHlsSemanticRequestContextV1>(contextBytes, StrictJson)
                ?? throw new InvalidDataException("Semantic context is empty.");
            CSharpHlsSemanticRequestFactoryResultV1 result = CSharpHlsSemanticRequestFactoryV1.Create(
                capture, options["--capture-sha256"], context, generatorTrust);
            if (result.Status != "Ready" || result.RequestBytes is null)
            {
                Console.Error.WriteLine(JsonSerializer.Serialize(new { status = result.Status, code = result.Code, message = result.Message }));
                return 2;
            }

            string output = Path.GetFullPath(options["--output"]);
            string? directory = Path.GetDirectoryName(output);
            if (directory is null || !Directory.Exists(directory) || File.Exists(output))
                throw new InvalidDataException("Request output must be a new file in an existing directory.");
            WriteNewFile(output, result.RequestBytes);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = result.Status,
                code = result.Code,
                requestSha256 = result.RequestSha256,
                output,
                schemaVersion = JsonDocument.Parse(result.RequestBytes).RootElement.GetProperty("schemaVersion").GetString()
            }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or JsonException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS1002", message = ex.Message }));
            return 2;
        }
    }

    private static void WriteNewFile(string path, byte[] bytes)
    {
        string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporary, path, overwrite: false);
        }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    private static byte[] ReadBoundedFile(string path, int maximumBytes, string label)
    {
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length is < 1 || stream.Length > maximumBytes)
            throw new InvalidDataException("The " + label + " is outside its byte bound.");
        byte[] bytes = new byte[checked((int)stream.Length)];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("The " + label + " changed while being read.");
        return bytes;
    }
}
