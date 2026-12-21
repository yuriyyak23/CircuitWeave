using CircuitWeave.Contracts;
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
                if (i + 1 >= args.Length || args[i] is not ("--capture" or "--capture-sha256" or "--context" or "--output" or "--transition" or
                    "--generator-attestation-public-key" or "--generator-attestation-public-key-sha256" or "--generator-attestation-key-id" or
                    "--generator-request-pins" or "--generator-request-pins-sha256") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown, duplicated or valueless request-from-capture option.");
            }
            foreach (string required in new[] { "--capture", "--capture-sha256", "--context", "--output" })
                if (!options.ContainsKey(required)) throw new ArgumentException("Missing option " + required + ".");
            if (!CSharpHlsGeneratorAttestationTrustReaderV1.TryRead(options, out CSharpHlsGeneratorAttestationTrustV1? generatorTrust, out string? trustError))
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
            using JsonDocument contextDocument = JsonDocument.Parse(contextBytes, new JsonDocumentOptions { MaxDepth = 16 });
            bool direct = contextDocument.RootElement.ValueKind == JsonValueKind.Object &&
                contextDocument.RootElement.TryGetProperty("packedTransition", out _);
            bool ram = contextDocument.RootElement.ValueKind == JsonValueKind.Object &&
                contextDocument.RootElement.TryGetProperty("ramTransition", out _);
            if ((direct && ram) || ((direct || ram) && options.ContainsKey("--transition")))
                throw new InvalidDataException("A direct hardware context must declare exactly one transition source.");
            CSharpHlsSemanticRequestContextV1 context = (ram
                ? JsonSerializer.Deserialize<CSharpHlsRamContextV1>(contextBytes, StrictJson)?.ToContext(StrictJson)
                : direct
                    ? JsonSerializer.Deserialize<CSharpHlsPackedContextV1>(contextBytes, CSharpHlsPackedTransitionV1.Wire)?.ToContext()
                    : JsonSerializer.Deserialize<CSharpHlsSemanticRequestContextV1>(contextBytes, StrictJson))
                ?? throw new InvalidDataException("Semantic context is empty.");
            CSharpHlsSemanticRequestFactoryResultV1 result;
            if (options.TryGetValue("--transition", out string? path))
            {
                if (!Path.IsPathFullyQualified(path))
                    throw new ArgumentException("Transition path must be absolute.");
                byte[] contract = ReadBoundedFile(path, 16384, "transition");
                CSharpHlsSemanticRequestFactoryV1.RejectDuplicateProperties(contract);
                CSharpHlsTransitionV1 transition = JsonSerializer.Deserialize<CSharpHlsTransitionV1>(contract, StrictJson)
                    ?? throw new InvalidDataException("Missing transition contract.");
                result = CSharpHlsSemanticRequestFactoryV1.CreateTransition(capture, options["--capture-sha256"],
                    context, transition, generatorTrust);
            }
            else result = CSharpHlsSemanticRequestFactoryV1.Create(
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
            Utf8JsonReader header = new Utf8JsonReader(result.RequestBytes);
            if (!header.Read() || !header.Read() || !header.ValueTextEquals("schemaVersion") || !header.Read())
                throw new InvalidDataException("Missing generated request schema.");
            string? schemaVersion = header.GetString();
            WriteNewFile(output, result.RequestBytes);
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = result.Status,
                code = result.Code,
                requestSha256 = result.RequestSha256,
                output,
                schemaVersion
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
