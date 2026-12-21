using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Cli;

internal static class PolicyRefusalChecks
{
    public static void Run(string? fixtureDirectory)
    {
        string root = Directory.CreateTempSubdirectory("cw-policy-v3-synthetic-").FullName;
        try
        {
            string request = new('a', 64), snapshot = new('b', 64);
            string image = new('c', 64), source = new('d', 64), profile = "scalar-static-root-v1";
            foreach (string mode in new[] { "Prototype", "Engineering", "Qualification" })
            {
                string session = Path.Combine(root, mode + ".json");
                string output = Path.Combine(root, mode + "-result.json");
                byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schemaVersion = "circuitweave.csharp-hls-run-policy/v1",
                    runId = "csharp-hls-produce-v1-" + request,
                    requestedMode = mode, snapshotSha256 = snapshot,
                    producerId = "csharp-hls-produce-v1:" + image + ":" + source, semanticProfile = profile
                });
                File.WriteAllBytes(session, bytes);
                string pin = Convert.ToHexStringLower(SHA256.HashData(bytes));
                var options = new Dictionary<string, string>
                {
                    ["--validation-mode"] = mode, ["--run-policy-session"] = session,
                    ["--run-policy-result"] = output, ["--run-policy-session-sha256"] = pin,
                    ["--run-policy-format"] = "refusal-v3"
                };
                object service = Activator.CreateInstance(typeof(CSharpHlsCompileService),
                    BindingFlags.NonPublic | BindingFlags.Instance, null, [CancellationToken.None], null)!;
                var method = typeof(CSharpHlsCompileService).GetMethod("RefuseUnestablishedPolicyAsync",
                    BindingFlags.NonPublic | BindingFlags.Instance)!;
                void Invoke() => ((Task)method.Invoke(service, [options, request, snapshot, image, source, profile])!)
                    .GetAwaiter().GetResult();
                options["--run-policy-session-sha256"] = new string('e', 64);
                Invoke();
                if (File.Exists(output)) throw new InvalidOperationException("Mismatched session pin wrote a result.");
                options["--run-policy-session-sha256"] = pin;
                Invoke();
                var result = JsonNode.Parse(File.ReadAllBytes(output))!;
                int missing = mode == "Prototype" ? 1 : mode == "Engineering" ? 2 : 3;
                if ((string?)result["schema"] != "circuitweave.csharp-hls-policy-refusal/v3" ||
                    result["effectiveMode"] is not null || (string?)result["publication"] != "NotRun" ||
                    (string?)result["sessionSha256"] != pin || result["checks"]!.AsArray().Count > 128 ||
                    result["missingAuthorities"]!.AsArray().Count != missing ||
                    result["stageResults"]!.AsArray().Any(x => (string?)x!["outcome"] != "NotRun"))
                    throw new InvalidOperationException("Synthetic policy refusal lost its bounds or identity.");
                if (fixtureDirectory is not null)
                {
                    using var fixture = new FileStream(Path.Combine(fixtureDirectory, "synthetic-policy-v3-" + mode + ".json"),
                        FileMode.CreateNew, FileAccess.Write, FileShare.None);
                    fixture.Write(File.ReadAllBytes(output));
                }
            }
        }
        finally { Directory.Delete(root, recursive: true); }
        Console.WriteLine("Policy refusal v3 synthetic modes and session pins PASS");
    }
}
