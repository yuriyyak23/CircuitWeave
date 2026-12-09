using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscTargetInputBundleV2Fixtures
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "cw-hb-target-v2-fixture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            byte[] image = [0x43, 0x57, 0x32, 0x01];
            string captured = "images/analyzer.dll";
            string imagePath = Path.Combine(root, captured.Replace('/', Path.DirectorySeparatorChar));
            Directory.CreateDirectory(Path.GetDirectoryName(imagePath)!);
            File.WriteAllBytes(imagePath, image);
            string sha = Convert.ToHexStringLower(SHA256.HashData(image));
            object pin = new { path = "C:/fixture/analyzer.dll", capturedPath = captured, byteLength = image.Length, sha256 = sha };
            object item = new { itemKind = "Analyzer", itemIdentity = "Fixture.Generator.dll", fullPath = "C:/fixture/analyzer.dll",
                capturedPath = captured, byteLength = image.Length, sha256 = sha, nuGetPackageId = "Fixture.Generator", nuGetPackageVersion = "1.0.0" };
            object receipt = new
            {
                schema = "circuitweave.csharp-hls-csc-target-input-capture/v2", qualification = "DiagnosticOnly", admission = "NotAdmitted",
                captureBoundary = "same-build-invocation", runId = "fixture-run", nodeKey = "fixture-node",
                project = pin, projectAssets = pin, targetFramework = "net11.0", configuration = "Release", sdkVersion = "11.0.100",
                producerIdentity = new { id = "hardwarebridge.csc-launch-probe/v1", path = "C:/fixture/probe.exe", capturedPath = captured,
                    byteLength = image.Length, sha256 = sha },
                targets = new[] { new { name = "BeforeCoreCompile", startSequence = 1, completionSequence = 2,
                    result = "Success", exitCode = 0, outputsComplete = true, items = new[] { item } } },
                analyzerRootCrosswalk = new
                {
                    schema = "circuitweave.hardwarebridge.csc-final-analyzer-root-crosswalk/v1", qualification = "DiagnosticOnly",
                    admission = "NotAdmitted", coverage = "Complete", cscAnalyzerRootCount = 1, finalAnalyzerItemCount = 1,
                    matchedRootCount = 1, missingRootCount = 0, extraFinalAnalyzerItemCount = 0,
                    dependencyClosure = "NotEstablished", sdkClosureComplete = false,
                    rows = new[] { new { cscRootPath = "C:/fixture/analyzer.dll", cscRootByteLength = image.Length,
                        cscRootSha256 = sha, finalAnalyzerItemMatchCount = 1, status = "Complete", finalAnalyzerItem = item } }
                },
                cscInvocation = new { nodeKey = "fixture-node", startSequence = 3, pid = 1234, childExitCode = 0,
                    responseSha256 = sha, analyzerRootCount = 1, analyzerRoots = new[] { new { fullPath = "C:/fixture/analyzer.dll",
                        capturedPath = captured, byteLength = image.Length, sha256 = sha } } }
            };
            string receiptPath = Path.Combine(root, "receipt.json");
            File.WriteAllBytes(receiptPath, JsonSerializer.SerializeToUtf8Bytes(receipt));
            Dictionary<string, ReadOnlyMemory<byte>> images = CscTargetInputBundleV1.Load(receiptPath, out byte[] readReceipt);
            if (images.Count != 1 || !images[captured].Span.SequenceEqual(image) || readReceipt.Length == 0)
                throw new InvalidOperationException("HB v2 bundle positive fixture did not preserve the exact image bytes.");

            File.WriteAllBytes(imagePath, [0x00]);
            try
            {
                _ = CscTargetInputBundleV1.Load(receiptPath, out _);
                throw new InvalidOperationException("HB v2 bundle accepted a mutated captured image.");
            }
            catch (InvalidDataException) { }
            Console.WriteLine("PASS HB target-input bundle v2: crosswalk and optional NuGet metadata loaded; mutated image bytes refused; DiagnosticOnly/NotAdmitted.");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
