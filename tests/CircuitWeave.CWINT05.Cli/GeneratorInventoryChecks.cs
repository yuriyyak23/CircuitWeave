using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Cli;

internal static class GeneratorInventoryChecks
{
    internal static void Run()
    {
        static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        string dir = Path.Combine(Path.GetTempPath(), "cw-inventory-qa-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            byte[] pem = Encoding.UTF8.GetBytes(key.ExportSubjectPublicKeyInfoPem());
            string keyPath = Path.Combine(dir, "public.pem");
            File.WriteAllBytes(keyPath, pem);
            string inventory = Path.Combine(dir, "inventory.json");
            var options = new Dictionary<string, string> {
                ["--generator-attestation-public-key"] = keyPath,
                ["--generator-attestation-public-key-sha256"] = Hash(pem),
                ["--generator-attestation-key-id"] = "synthetic-qa",
                ["--generator-request-pins"] = inventory
            };
            // Synthetic opaque documents exercise inventory loading only, not generator admission.
            byte[] a = Encoding.UTF8.GetBytes("{\"synthetic\":1}");
            byte[] b = Encoding.UTF8.GetBytes("{\"synthetic\":2}");
            object Row(byte[] bytes) => new { sha256 = Hash(bytes), base64 = Convert.ToBase64String(bytes) };
            void Write(params object[] rows)
            {
                byte[] json = JsonSerializer.SerializeToUtf8Bytes(new {
                    schema = "circuitweave.csharp-hls-generator-request-pins/v1", requests = rows });
                File.WriteAllBytes(inventory, json);
                options["--generator-request-pins-sha256"] = Hash(json);
            }
            void Reject()
            {
                if (CSharpHlsGeneratorAttestationTrustReaderV1.TryRead(options, out _, out _))
                    throw new Exception("Invalid synthetic inventory admitted.");
            }
            Write(Row(a), Row(b));
            if (!CSharpHlsGeneratorAttestationTrustReaderV1.TryRead(options, out var trust, out _) ||
                trust?.PinnedSandboxRequests?.Count != 2 ||
                !trust.PinnedSandboxRequests[Hash(a)].Span.SequenceEqual(a))
                throw new Exception("Synthetic inventory not preserved.");
            options.Remove("--generator-request-pins-sha256");
            Reject();
            Write(Row(a), Row(a));
            Reject();
            Write(new { sha256 = Hash(b), base64 = Convert.ToBase64String(a) });
            Reject();
            Write(Row(a));
            options["--generator-request-pins-sha256"] = new string('0', 64);
            Reject();
            using (var stream = File.Open(inventory, FileMode.Create)) stream.SetLength(32L * 1024 * 1024 + 1);
            options["--generator-request-pins-sha256"] = new string('0', 64);
            Reject();
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            try {
                CSharpHlsGeneratorAttestationTrustReaderV1.TryRead(options, out _, out _, cancelled.Token);
                throw new Exception("Cancelled inventory read admitted.");
            } catch (OperationCanceledException) { }
        }
        finally { Directory.Delete(dir, true); }
    }
}
