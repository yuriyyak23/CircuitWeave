using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CSharpHlsTargetResolvedAnalyzerInventoryV3CurrentRunFixtures
{
    public static void Run(string runRootArgument)
    {
        string runRoot = Path.GetFullPath(runRootArgument);
        string manifestPath = Path.Combine(runRoot, "run-manifest.json");
        if (!File.Exists(manifestPath)) throw new FileNotFoundException("Fresh v7 run manifest is missing.", manifestPath);
        byte[] manifest = File.ReadAllBytes(manifestPath);
        string manifestSha = Convert.ToHexStringLower(SHA256.HashData(manifest));
        string fixtureRoot = Path.Combine(Directory.GetCurrentDirectory(), "TempEnv",
            "target-resolved-analyzer-v3-current-run-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(fixtureRoot);
        try
        {
            string outputPath = Path.Combine(fixtureRoot, "inventory.json");
            int exit = Invoke(manifestPath, manifestSha, outputPath, out string stdout, out string stderr);
            if (exit != 0)
                throw new InvalidDataException("V3 resolver rejected the exact fresh v2 capture: " + stderr);
            using JsonDocument document = JsonDocument.Parse(File.ReadAllBytes(outputPath));
            JsonElement root = document.RootElement;
            JsonElement rows = root.GetProperty("analyzers");
            string[] paths = rows.EnumerateArray().Select(row => row.GetProperty("fullPath").GetString()!).ToArray();
            if (root.GetProperty("qualification").GetString() != "DiagnosticOnly" ||
                root.GetProperty("admission").GetString() != "NotAdmitted" || rows.GetArrayLength() != 10 ||
                paths.Distinct(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal).Count() != 10)
                throw new InvalidDataException("V3 current-run inventory did not retain ten unique analyzer roots as diagnostic-only.");
            using JsonDocument summary = JsonDocument.Parse(stdout);
            if (summary.RootElement.GetProperty("cscAnalyzerRootCount").GetInt32() != 10 ||
                summary.RootElement.GetProperty("cscRootsMatchedByBytes").GetInt32() != 10 ||
                summary.RootElement.GetProperty("finalAnalyzerItemCount").GetInt32() != 10 ||
                summary.RootElement.GetProperty("cscRootsMatchedFinalAnalyzerItems").GetInt32() != 10 ||
                summary.RootElement.GetProperty("finalAnalyzerItemCoverage").GetString() != "Complete" ||
                summary.RootElement.GetProperty("admission").GetString() != "NotAdmitted")
                throw new InvalidDataException("V3 current-run resolver summary does not report exact 10/10 diagnostic coverage.");

            string refusalOutput = Path.Combine(fixtureRoot, "refused.json");
            string wrongSha = new string('0', 64);
            if (wrongSha == manifestSha) wrongSha = new string('1', 64);
            int refusalExit = Invoke(manifestPath, wrongSha, refusalOutput, out string refusalStdout, out string refusalStderr);
            if (refusalExit != 2 || File.Exists(refusalOutput))
                throw new InvalidDataException("V3 resolver did not fail closed without output for a mutated external run pin.");
            if (refusalStdout.Length != 0 || !refusalStderr.Contains("Run manifest does not match the external pin.", StringComparison.Ordinal))
                throw new InvalidDataException("V3 resolver refusal output did not identify the mutated external run pin.");
            string refusalLog = Path.Combine(Directory.GetCurrentDirectory(), "TempEnv",
                "target-resolved-analyzer-inventory-v3-current-run-fixture.log");
            File.WriteAllText(refusalLog,
                "positive=Passed; diagnosticOnly=true; admission=NotAdmitted; analyzerRows=10; cscRoots=10; matchedRoots=10; finalCoverage=Complete" + Environment.NewLine +
                "mutatedManifestSha256=" + wrongSha + Environment.NewLine + "refusalExit=" + refusalExit + Environment.NewLine +
                "refusalStdout=<empty>" + Environment.NewLine + "refusalStderr=" + refusalStderr + Environment.NewLine +
                "refusalOutputExists=" + File.Exists(refusalOutput).ToString().ToLowerInvariant() + Environment.NewLine);
            Console.WriteLine("PASS v3 current v7/v2 target inventory: exact manifest pin, 10 unique rows, 10/10 Csc roots, DiagnosticOnly/NotAdmitted; wrong-pin mutation refused without output; log=" + refusalLog);
        }
        finally
        {
            Directory.Delete(fixtureRoot, recursive: true);
        }
    }

    private static int Invoke(string manifestPath, string manifestSha, string outputPath,
        out string stdout, out string stderr)
    {
        TextWriter priorOut = Console.Out;
        TextWriter priorError = Console.Error;
        using StringWriter capturedOut = new();
        using StringWriter capturedError = new();
        try
        {
            Console.SetOut(capturedOut);
            Console.SetError(capturedError);
            int exit = CSharpHlsTargetResolvedAnalyzerInventoryV1Command.RunV3(
                ["csharp-hls", "resolve-target-analyzers-v3", "--run-manifest", manifestPath,
                 "--run-manifest-sha256", manifestSha, "--output", outputPath]);
            stdout = capturedOut.ToString().Trim();
            stderr = capturedError.ToString().Trim();
            return exit;
        }
        finally
        {
            Console.SetOut(priorOut);
            Console.SetError(priorError);
        }
    }
}
