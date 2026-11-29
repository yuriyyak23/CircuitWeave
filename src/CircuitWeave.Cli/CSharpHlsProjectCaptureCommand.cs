using System.Security.Cryptography;
using System.Text.Json;
using System.Xml;

namespace CircuitWeave.Cli;

internal static class CSharpHlsProjectCaptureCommand
{
    public static int Run(string[] args)
    {
        if (args.Length is not (12 or 14 or 16 or 18))
        {
            Console.Error.WriteLine("Usage: csharp-hls capture-project --project <csproj> --tfm <net10.0|net11.0> --configuration <Debug|Release> --reference-pack <matching-ref-dir> --output <new-json-file> [--dotnet-root <pinned-sdk-root>] [--graph-root <absolute-dir>]");
            return 2;
        }
        try
        {
            Dictionary<string, string> options = new(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
                if (args[i] is not ("--project" or "--tfm" or "--configuration" or "--reference-pack" or "--output" or "--dotnet-root" or "--graph-root") ||
                    !options.TryAdd(args[i], args[i + 1]))
                    throw new ArgumentException("Unknown or duplicated capture-project option.");
            foreach (string required in new[] { "--project", "--tfm", "--configuration", "--reference-pack", "--output" })
                if (!options.ContainsKey(required)) throw new ArgumentException("Missing option " + required + ".");

            CSharpHlsProjectCaptureResultV1 capture = CSharpHlsProjectCaptureV1.Capture(options["--project"],
                options["--tfm"], options["--configuration"], options["--reference-pack"],
                CSharpHlsRequestReaderV2.BuildSdkVersion, options.GetValueOrDefault("--dotnet-root"),
                options.GetValueOrDefault("--graph-root"));
            string output = Path.GetFullPath(options["--output"]);
            if (!Path.IsPathFullyQualified(options["--output"]) || !Directory.Exists(Path.GetDirectoryName(output)) || File.Exists(output))
                throw new InvalidDataException("Capture output must be a new file in an existing directory.");
            var json = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase, WriteIndented = false };
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(capture, json);
            if (bytes.Length > CSharpHlsRequestReaderV2.MaxRequestBytes)
                throw new InvalidDataException("Captured project snapshot exceeds the bounded request size.");
            string temporary = output + ".tmp-" + Guid.NewGuid().ToString("N");
            try
            {
                using (FileStream stream = new(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes);
                    stream.Flush(flushToDisk: true);
                }
                File.Move(temporary, output, overwrite: false);
            }
            finally { if (File.Exists(temporary)) File.Delete(temporary); }

            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = capture.Status,
                code = "CWHLS3000",
                captureSha256 = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant(),
                output,
                targetFramework = capture.TargetFramework,
                configuration = capture.Configuration,
                sdkVersion = capture.SdkVersion,
                coverage = capture.Coverage,
                sourceCount = capture.Snapshot.Sources.Count,
                metadataReferenceCount = capture.Snapshot.MetadataReferences.Count
            }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or XmlException or JsonException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS3001", message = ex.Message }));
            return 2;
        }
    }
}
