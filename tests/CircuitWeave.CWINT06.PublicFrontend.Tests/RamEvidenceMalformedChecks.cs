using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Orchestration;

internal static class RamEvidenceMalformedChecks
{
    public static void CheckManifest(CompilationResult<ClockedCompilationOutcome> compilation)
    {
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        foreach (string json in new[] { "{", "{\"schema\":\"a\",\"schema\":\"b\"}", "{\"unknown\":1}", "{}" })
        {
            byte[] manifest = Encoding.UTF8.GetBytes(json);
            string pin = Convert.ToHexStringLower(SHA256.HashData(manifest));
            try
            {
                RamEvidenceImport.Open(compilation, "run", pin, manifest, [1], [1], [new byte[] { 1 }]);
                throw new InvalidOperationException("Malformed RAM evidence manifest was accepted.");
            }
            catch (InvalidDataException error) when (error.Message == "Malformed RAM evidence binding or manifest." &&
                error.InnerException is JsonException) { }
        }
        var (candidate, _) = compilation.OpenClockedPublication(compilation.RequestSha256, compilation.SnapshotSha256);
        if (compilation.Profile is not { Allocation: { } allocation, LoopBound: not null } ||
            candidate is not { RtlSha256: { } rtl })
            throw new InvalidOperationException("V2 test requires an issued RAM RTL candidate.");
        byte[] artifact = new byte[2 * 1024 * 1024 + 17], invocation = [1, 2], constraints = [3, 4];
        artifact[0] = 7;
        var manifestBytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.ram-external-evidence/v1", runId = "synthetic-run", scope = "Target",
            producer = "synthetic-consumer-fixture", requestSha256 = compilation.RequestSha256,
            snapshotSha256 = compilation.SnapshotSha256, birSha256 = allocation.BirSha256,
            selection = allocation.Opcode ?? "dedicated", hwirSha256 = candidate.HwirSha256, rtlSha256 = rtl,
            target = "synthetic-target", toolSha256 = Hash([5]), constraintsSha256 = Hash(constraints),
            invocationSha256 = Hash(invocation), artifacts = new[] { Hash(artifact) },
            measurements = new Dictionary<string, decimal> { ["lut"] = 42 }
        });
        string manifestPin = Hash(manifestBytes);
        var imported = RamEvidenceImport.Open(compilation, "synthetic-run", manifestPin, manifestBytes,
            invocation, constraints, [artifact]);
        if (imported.Measurements["lut"] != 42 || imported.ManifestSha256 != manifestPin || imported.TimedTarget is not null)
            throw new InvalidOperationException("Synthetic target observation changed during import.");
        byte[] changed = artifact.ToArray();
        changed[^1] = 1;
        try
        {
            RamEvidenceImport.Open(compilation, "synthetic-run", manifestPin, manifestBytes, invocation, constraints, [changed]);
            throw new InvalidOperationException("Changed report artifact was accepted.");
        }
        catch (InvalidDataException error) when (error.Message == "External artifact digest or byte budget mismatch.") { }
        using var cancellation = new CancellationTokenSource();
        try
        {
            RamEvidenceImport.Open(compilation, "synthetic-run", manifestPin, manifestBytes, invocation, constraints,
                new CancellingArtifacts(artifact, cancellation), cancellation.Token);
            throw new InvalidOperationException("Cancelled artifact read was accepted.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        Console.WriteLine("V2 malformed manifest with exact digest and issued RAM candidate PASS");
    }

    private sealed class CancellingArtifacts(byte[] artifact, CancellationTokenSource cancellation)
        : IReadOnlyList<ReadOnlyMemory<byte>>
    {
        public int Count => 1;
        public ReadOnlyMemory<byte> this[int index]
        {
            get
            {
                if (index != 0) throw new ArgumentOutOfRangeException(nameof(index));
                cancellation.Cancel();
                return artifact;
            }
        }
        public IEnumerator<ReadOnlyMemory<byte>> GetEnumerator() => throw new NotSupportedException();
        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    public static void Run()
    {
        static string Pin(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        foreach (string json in new[]
        {
            "{", "{\"schema\":\"a\",\"schema\":\"b\"}", "{\"unknown\":1}", "{}",
            new string('[', 20) + new string(']', 20)
        })
        {
            byte[] binding = Encoding.UTF8.GetBytes(json);
            foreach (bool context in new[] { false, true })
            {
                try
                {
                    // Malformed bindings must be rejected before the compilation is accessed.
                    if (context)
                        RamEvidenceImport.OpenBoundContext(null!, "run", Pin(binding), new string('0', 64),
                            binding, [], [], [1], [1], []);
                    else
                        RamEvidenceImport.OpenBound(null!, "run", Pin(binding), binding, [], [], [1], [1], []);
                    throw new InvalidOperationException("Malformed RAM evidence binding was accepted.");
                }
                catch (InvalidDataException error) when (error.Message == "Malformed RAM evidence binding or manifest." &&
                    error.InnerException is JsonException) { }
            }
        }
        byte[] malformed = Encoding.UTF8.GetBytes("{");
        try
        {
            RamEvidenceImport.OpenBound(null!, "run", new string('0', 64), malformed, [], [], [1], [1], []);
            throw new InvalidOperationException("Mismatched binding pin was accepted.");
        }
        catch (InvalidDataException error) when (error.Message == "External review binding pin mismatch.") { }
        using var cancellation = new CancellationTokenSource();
        cancellation.Cancel();
        try
        {
            RamEvidenceImport.OpenBound(null!, "run", Pin(malformed), malformed, [], [], [1], [1], [], cancellation.Token);
            throw new InvalidOperationException("Cancelled evidence import was accepted.");
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { }
        Console.WriteLine("V2 malformed binding, pin mismatch and cancellation PASS");
    }
}
