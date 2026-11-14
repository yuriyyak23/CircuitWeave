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
            Console.WriteLine("Inventory input identity: valid shared source and duplicate refusals passed.");
        }
        finally { Directory.Delete(dir, true); }
    }
}
