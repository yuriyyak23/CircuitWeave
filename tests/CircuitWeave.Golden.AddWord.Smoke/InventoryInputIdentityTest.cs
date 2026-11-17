using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Cli;

internal static class InventoryInputIdentityTest
{
    internal static void Run()
    {
        string dir = Path.Combine(Path.GetTempPath(), "inventory-identity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            string root = Path.Combine(dir, "root.csproj"), reference = Path.Combine(dir, "ref.csproj"), source = Path.Combine(dir, "source.cs");
            File.WriteAllText(root, "root"); File.WriteAllText(reference, "ref"); File.WriteAllText(source, "class C {}");
            static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            string FileHash(string path) => Hash(File.ReadAllBytes(path));
            var file = new { path = source, sha256 = FileHash(source), length = new FileInfo(source).Length, status = "captured" };
            void Check(bool duplicateRoot, bool duplicateReference, bool duplicateProject, string? expected)
            {
                var files = duplicateRoot ? new[] { file, file } : new[] { file };
                byte[] capture = JsonSerializer.SerializeToUtf8Bytes(new { schema = "circuitweave.msbuild-source-byte-inventory.v1", project = root, projectSha256 = FileHash(root), properties = new { Configuration = "Debug" }, files });
                var project = new { project = reference, projectSha256 = FileHash(reference), files = duplicateReference ? new[] { file, file } : new[] { file } };
                byte[] graph = JsonSerializer.SerializeToUtf8Bytes(new { schema = "hardwarebridge.msbuild-project-graph/v1", rootInventorySha256 = Hash(capture), projects = duplicateProject ? new[] { project, project } : new[] { project } });
                byte[] report = JsonSerializer.SerializeToUtf8Bytes(new { schema = "hardwarebridge.semantic-inventory/v1", disposition = "incomplete-unqualified", project = root, sourceInventorySha256 = Hash(capture), projectGraphSha256 = Hash(graph), types = Array.Empty<object>(), files, runtimeMetadataReferences = Array.Empty<object>() });
                byte[] index = JsonSerializer.SerializeToUtf8Bytes(new { schema = "circuitweave.source-coverage-index/v1", disposition = "incomplete-unqualified", project = root, configuration = "Debug", semanticReportSha256 = Hash(report), symbols = Array.Empty<object>() });
                string reportPath = Path.Combine(dir, "report.json"), capturePath = Path.Combine(dir, "capture.json"), graphPath = Path.Combine(dir, "graph.json");
                File.WriteAllBytes(reportPath, report); File.WriteAllBytes(capturePath, capture); File.WriteAllBytes(graphPath, graph);
                try { InventoryEvidenceValidator.ValidateAndAnnotate(index, reportPath, capturePath, graphPath); }
                catch (InvalidDataException ex) when (expected is not null && ex.Message.Contains(expected, StringComparison.Ordinal)) { return; }
                if (expected is not null) throw new Exception("Expected refusal: " + expected);
            }
            Check(false, false, false, null); // One source may belong to more than one project.
            Check(true, false, false, "Duplicate source path in root capture");
            Check(false, true, false, "Duplicate source path in reference graph project");
            Check(false, false, true, "Duplicate project path in graph");
            CheckCscCrosscheck();
            Console.WriteLine("Inventory input identity: valid shared source and duplicate refusals passed.");

            void CheckCscCrosscheck()
            {
                string root = Path.Combine(dir, "root.csproj"), reference = Path.Combine(dir, "ref.csproj"), source = Path.Combine(dir, "source.cs");
                string generated = Path.Combine(dir, "obj", "GlobalUsings.g.cs"); Directory.CreateDirectory(Path.GetDirectoryName(generated)!); File.WriteAllText(generated, "global using System;\n");
                var capturedFile = new { path = source, sha256 = FileHash(source), length = new FileInfo(source).Length, status = "captured" };
                byte[] capture = JsonSerializer.SerializeToUtf8Bytes(new { schema = "circuitweave.msbuild-source-byte-inventory.v1", project = root, projectSha256 = FileHash(root), properties = new { Configuration = "Debug" }, files = new[] { capturedFile } });
                var project = new { project = reference, projectSha256 = FileHash(reference), files = new[] { capturedFile } };
                byte[] graph = JsonSerializer.SerializeToUtf8Bytes(new { schema = "hardwarebridge.msbuild-project-graph/v1", rootInventorySha256 = Hash(capture), projects = new[] { project } });
                byte[] report = JsonSerializer.SerializeToUtf8Bytes(new { schema = "hardwarebridge.semantic-inventory/v1", disposition = "incomplete-unqualified", project = root, sourceInventorySha256 = Hash(capture), projectGraphSha256 = Hash(graph), types = Array.Empty<object>(), files = new[] { capturedFile }, runtimeMetadataReferences = Array.Empty<object>() });
                byte[] index = JsonSerializer.SerializeToUtf8Bytes(new { schema = "circuitweave.source-coverage-index/v1", disposition = "incomplete-unqualified", project = root, configuration = "Debug", semanticReportSha256 = Hash(report), symbols = Array.Empty<object>() });
                string manifestPath = Path.Combine(dir, "build-output-manifest.json");
                byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(new { root = dir, files = new[] { new { path = Path.GetRelativePath(dir, generated), sha256 = FileHash(generated) } } }); File.WriteAllBytes(manifestPath, manifest);
                byte[] csc = JsonSerializer.SerializeToUtf8Bytes(new { schema = "circuitweave.captured-csc-argv-crosscheck/v1", result = "PASS", sourceCaptureSha256 = Hash(capture), rootSourcesMatchedToCsc = true, currentRootSourceByteHashesMatched = 1, csharpSourceArgumentCount = 2, additionalGeneratedSourceCount = 1, generatedSourcesMatchBuildOutputManifest = true, buildOutputManifestPath = manifestPath, buildOutputManifestSha256 = Hash(manifest), sources = new[] { new { path = source, sha256 = FileHash(source), length = new FileInfo(source).Length }, new { path = generated, sha256 = FileHash(generated), length = new FileInfo(generated).Length } } });
                string reportPath = Path.Combine(dir, "report-csc.json"), capturePath = Path.Combine(dir, "capture-csc.json"), graphPath = Path.Combine(dir, "graph-csc.json"), cscPath = Path.Combine(dir, "csc.json");
                File.WriteAllBytes(reportPath, report); File.WriteAllBytes(capturePath, capture); File.WriteAllBytes(graphPath, graph); File.WriteAllBytes(cscPath, csc);
                byte[] annotated = InventoryEvidenceValidator.ValidateAndAnnotate(index, reportPath, capturePath, graphPath, cscCrosscheckPath: cscPath);
                using JsonDocument result = JsonDocument.Parse(annotated);
                if (result.RootElement.GetProperty("captureVerification").GetProperty("checkedCscSources").GetInt32() != 2 ||
                    result.RootElement.GetProperty("captureVerification").GetProperty("checkedCscGeneratedSources").GetInt32() != 1)
                    throw new Exception("Csc source crosscheck was not attached to inventory verification.");
                byte[] staleCrosscheck = System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(csc).Replace(Hash(capture), new string('0', 64), StringComparison.Ordinal));
                File.WriteAllBytes(cscPath, staleCrosscheck);
                try { InventoryEvidenceValidator.ValidateAndAnnotate(index, reportPath, capturePath, graphPath, cscCrosscheckPath: cscPath); }
                catch (InvalidDataException ex) when (ex.Message.Contains("Csc crosscheck identity", StringComparison.Ordinal))
                { Console.WriteLine("Inventory Csc closure: stale capture identity refused."); return; }
                throw new Exception("Expected stale Csc source-capture identity refusal.");
            }
        }
        finally { Directory.Delete(dir, true); }
    }
}
