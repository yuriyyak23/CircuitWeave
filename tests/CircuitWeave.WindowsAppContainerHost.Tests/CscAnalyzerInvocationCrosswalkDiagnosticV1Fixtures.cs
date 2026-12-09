using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CscAnalyzerInvocationCrosswalkDiagnosticV1Fixtures
{
    private sealed record Root(string Path, byte[] Bytes, string Role);

    public static void Run()
    {
        CompleteRoleCorrectDiagnosticCrosswalk();
        WrongInputSetDoesNotCountAsCoverage();
        MalformedBase64IsARefusal();
        MutatedRoleRowIsARefusal();
        RoleSetV2ExactJoinIsDiagnosticOnly();
        RoleSetV2PartialAndMultiRoleStayIncomplete();
        RoleSetV2WrongShaOrderAndSchemaAreRefused();
    }

    private static void CompleteRoleCorrectDiagnosticCrosswalk()
    {
        using Fixture fixture = new(supportAsAnalyzer: false, malformedBase64: false, mutateRole: false);
        (int exit, JsonDocument report, string stdout, string stderr) = fixture.Execute();
        using (report)
        {
            JsonElement root = report.RootElement;
            Require(exit == 0 && root.GetProperty("status").GetString() == "CompleteDiagnosticCrosswalk", "Role-correct input fixture did not produce a complete diagnostic crosswalk.");
            Require(root.GetProperty("qualification").GetString() == "DiagnosticOnly" && root.GetProperty("admission").GetString() == "NotAdmitted", "Diagnostic reader promoted qualification or admission.");
            Require(root.GetProperty("dependencyClosure").GetString() == "NotEstablished" && !root.GetProperty("sdkClosureComplete").GetBoolean(), "Crosswalk promoted dependency/SDK closure.");
            Require(root.GetProperty("rootsMissingFromRoleCorrectEvaluatedInputs").GetInt32() == 0, "Role-correct fixture reports missing roots.");
        }
        Require(stdout.Contains("status=CompleteDiagnosticCrosswalk", StringComparison.Ordinal), "CLI stdout did not echo the computed diagnostic status.");
        Require(stderr.Length == 0, "Positive diagnostic crosswalk wrote to stderr.");
    }

    private static void WrongInputSetDoesNotCountAsCoverage()
    {
        using Fixture fixture = new(supportAsAnalyzer: true, malformedBase64: false, mutateRole: false);
        (int exit, JsonDocument report, _, _) = fixture.Execute();
        using (report)
        {
            JsonElement root = report.RootElement;
            Require(exit == 0 && root.GetProperty("status").GetString() == "Incomplete", "Support image matched only as an analyzer was counted as complete.");
            Require(root.GetProperty("rootsMissingFromEvaluatedGeneratorInputs").GetInt32() == 0, "Legacy represented-root count changed unexpectedly.");
            Require(root.GetProperty("rootsMissingFromRoleCorrectEvaluatedInputs").GetInt32() == 1, "Role-correct missing-input count did not flag the support image.");
            Require(root.GetProperty("rows")[2].GetProperty("generatorExecutionDisposition").GetString() == "RequiredDependencyMissing", "Wrong input set did not report the required dependency missing.");
        }
    }

    private static void MalformedBase64IsARefusal()
    {
        using Fixture fixture = new(supportAsAnalyzer: false, malformedBase64: true, mutateRole: false);
        (int exit, JsonDocument? report, _, string stderr) = fixture.ExecuteRefusal();
        Require(exit == 2 && report is null && stderr.Contains("Refused", StringComparison.Ordinal), "Malformed base64 did not return a structured refusal.");
        Require(!File.Exists(fixture.OutputPath), "Malformed base64 published an output report.");
    }

    private static void MutatedRoleRowIsARefusal()
    {
        using Fixture fixture = new(supportAsAnalyzer: false, malformedBase64: false, mutateRole: true);
        (int exit, JsonDocument? report, _, string stderr) = fixture.ExecuteRefusal();
        Require(exit == 2 && report is null && stderr.Contains("ordered Csc analyzer byte row", StringComparison.Ordinal), "Mutated role row was not refused against ordered Csc bytes.");
        Require(!File.Exists(fixture.OutputPath), "Mutated role row published an output report.");
    }

    private static void RoleSetV2ExactJoinIsDiagnosticOnly()
    {
        using Fixture fixture = new(supportAsAnalyzer: true, malformedBase64: false, mutateRole: false, roleSetV2: true);
        (int exit, JsonDocument report, string stdout, string stderr) = fixture.ExecuteV2();
        using (report)
        {
            JsonElement root = report.RootElement;
            Require(exit == 0 && root.GetProperty("schema").GetString() == "circuitweave.csharp-hls-csc-analyzer-invocation-crosswalk-diagnostic/v2" &&
                root.GetProperty("status").GetString() == "CompleteDiagnosticCrosswalkV2", "Exact role-set-v2 join did not produce the versioned complete diagnostic result.");
            Require(root.GetProperty("qualification").GetString() == "DiagnosticOnly" && root.GetProperty("admission").GetString() == "NotAdmitted" &&
                root.GetProperty("dependencyClosure").GetString() == "NotEstablished" && !root.GetProperty("sdkClosureComplete").GetBoolean(),
                "Role-set-v2 crosswalk promoted trust or closure.");
            Require(root.GetProperty("roleSetCompleteRootCount").GetInt32() == 3 &&
                root.GetProperty("roleSetRows")[1].GetProperty("roleSet").GetProperty("roles")[0].GetString() == "SourceGenerator",
                "Versioned crosswalk did not preserve the exact role set and complete count.");
        }
        Require(stdout.Contains("status=CompleteDiagnosticCrosswalkV2", StringComparison.Ordinal) && stderr.Length == 0,
            "Positive role-set-v2 command did not echo a clean diagnostic result.");
    }

    private static void RoleSetV2PartialAndMultiRoleStayIncomplete()
    {
        using Fixture fixture = new(supportAsAnalyzer: true, malformedBase64: false, mutateRole: false,
            roleSetV2: true, partialRole: true, dualRole: true);
        (int exit, JsonDocument report, _, _) = fixture.ExecuteV2();
        using (report)
        {
            JsonElement root = report.RootElement;
            Require(exit == 0 && root.GetProperty("status").GetString() == "Incomplete" &&
                root.GetProperty("roleSetCompleteRootCount").GetInt32() == 1 &&
                root.GetProperty("roleSetIncompleteRootCount").GetInt32() == 2 &&
                root.GetProperty("roleSetAmbiguousRootCount").GetInt32() == 1,
                "Partial or multi-role classifications were counted as complete.");
            Require(root.GetProperty("roleSetRows")[1].GetProperty("roleSet").GetProperty("roles").GetArrayLength() == 2,
                "Dual role classification was not preserved in the v2 output.");
        }
    }

    private static void RoleSetV2WrongShaOrderAndSchemaAreRefused()
    {
        using (Fixture fixture = new(supportAsAnalyzer: true, malformedBase64: false, mutateRole: false, roleSetV2: true))
        {
            (int exit, JsonDocument? report, _, string stderr) = fixture.ExecuteV2Refusal(wrongSha: true);
            Require(exit == 2 && report is null && stderr.Contains("SHA", StringComparison.Ordinal) && !File.Exists(fixture.OutputPath),
                "Wrong role-set-v2 external SHA was not refused before output.");
        }
        using (Fixture fixture = new(supportAsAnalyzer: true, malformedBase64: false, mutateRole: false, roleSetV2: true,
            roleSetMutation: "order"))
        {
            (int exit, JsonDocument? report, _, string stderr) = fixture.ExecuteV2Refusal();
            Require(exit == 2 && report is null && stderr.Contains("ordered Csc analyzer byte row", StringComparison.Ordinal) && !File.Exists(fixture.OutputPath),
                "Mutated role-set row order was not refused before output.");
        }
        using (Fixture fixture = new(supportAsAnalyzer: true, malformedBase64: false, mutateRole: false, roleSetV2: true,
            roleSetMutation: "schema"))
        {
            (int exit, JsonDocument? report, _, string stderr) = fixture.ExecuteV2Refusal();
            Require(exit == 2 && report is null && stderr.Contains("Role-set report", StringComparison.Ordinal) && !File.Exists(fixture.OutputPath),
                "Unknown role-set-v2 schema was not refused before output.");
        }
        using (Fixture fixture = new(supportAsAnalyzer: true, malformedBase64: false, mutateRole: false, roleSetV2: true,
            roleSetMutation: "rolejoin"))
        {
            (int exit, JsonDocument? report, _, string stderr) = fixture.ExecuteV2Refusal();
            Require(exit == 2 && report is null && stderr.Contains("not joined", StringComparison.Ordinal) && !File.Exists(fixture.OutputPath),
                "Broken nested roleReportSha256 join was not refused before output.");
        }
        using (Fixture fixture = new(supportAsAnalyzer: true, malformedBase64: false, mutateRole: false, roleSetV2: true,
            roleSetMutation: "promotion"))
        {
            (int exit, JsonDocument? report, _, string stderr) = fixture.ExecuteV2Refusal();
            Require(exit == 2 && report is null && stderr.Contains("admission", StringComparison.Ordinal) && !File.Exists(fixture.OutputPath),
                "Promoted per-row role-set admission was not refused before output.");
        }
        using (Fixture fixture = new(supportAsAnalyzer: true, malformedBase64: false, mutateRole: false, roleSetV2: true,
            roleSetMutation: "refused"))
        {
            (int exit, JsonDocument? report, _, string stderr) = fixture.ExecuteV2Refusal();
            Require(exit == 2 && report is null && stderr.Contains("Top-level PE role-set report", StringComparison.Ordinal) && !File.Exists(fixture.OutputPath),
                "Top-level refused role-set report was not rejected before output.");
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "cw-csc-invocation-crosswalk-" + Guid.NewGuid().ToString("N"));
        private readonly string _manifestPath;
        private readonly string _inventoryPath;
        private readonly string _rolesPath;
        private readonly string _roleSetPath;
        private readonly string _manifestSha;
        private readonly string _inventorySha;
        private readonly string _rolesSha;
        private readonly string? _roleSetSha;
        private readonly bool _roleSetV2;
        private readonly string? _roleSetMutation;
        public string OutputPath { get; }
        private readonly Root[] _roots =
        [
            new("analyzers/diag.dll", [1, 2, 3], "DiagnosticAnalyzer"),
            new("analyzers/gen.dll", [4, 5, 6, 7], "SourceGenerator"),
            new("analyzers/support.dll", [8, 9], "GeneratorSupportDependency")
        ];

        public Fixture(bool supportAsAnalyzer, bool malformedBase64, bool mutateRole, bool roleSetV2 = false,
            bool partialRole = false, bool dualRole = false, string? roleSetMutation = null)
        {
            _roleSetV2 = roleSetV2;
            _roleSetMutation = roleSetMutation;
            Directory.CreateDirectory(_directory);
            OutputPath = Path.Combine(_directory, "report.json");
            string projectPath = Path.Combine(_directory, "project.json");
            string cscPath = Path.Combine(_directory, "csc.json");
            _manifestPath = Path.Combine(_directory, "manifest.json");
            _inventoryPath = Path.Combine(_directory, "inventory.json");
            _rolesPath = Path.Combine(_directory, "roles.json");
            _roleSetPath = Path.Combine(_directory, "role-set.json");

            object ProjectImage(Root image, bool badBase64) => new
            {
                path = image.Path,
                sha256 = Sha(image.Bytes),
                base64 = badBase64 ? "%%%" : Convert.ToBase64String(image.Bytes)
            };
            byte[] projectBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schemaVersion = "circuitweave.csharp-hls-sdk-project-capture/v7",
                status = "CapturedSdkEvaluatedCompileItems",
                snapshot = new
                {
                    generatorInputs = new
                    {
                        analyzers = new[] { ProjectImage(_roots[0], malformedBase64), ProjectImage(_roots[1], false) }
                            .Concat(supportAsAnalyzer ? [ProjectImage(_roots[2], false)] : []).ToArray(),
                        analyzerDependencies = supportAsAnalyzer ? Array.Empty<object>() : [ProjectImage(_roots[2], false)]
                    }
                }
            });
            byte[] cscBytes = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-csc-input-capture/v1",
                analyzers = _roots.Select(x => new { Path = x.Path, bytes = x.Bytes.Length, Sha256 = Sha(x.Bytes) }).ToArray()
            });
            File.WriteAllBytes(projectPath, projectBytes);
            File.WriteAllBytes(cscPath, cscBytes);
            string runId = "fixture-csc-invocation-run";
            byte[] manifest = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.8080-captured-run/v5",
                runId,
                sdkProjectCapture = new { path = "project.json", bytes = projectBytes.Length, sha256 = Sha(projectBytes) },
                cscInputs = new { path = "csc.json", bytes = cscBytes.Length, sha256 = Sha(cscBytes) }
            });
            File.WriteAllBytes(_manifestPath, manifest);
            _manifestSha = Sha(manifest);
            byte[] inventory = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.csharp-hls-target-resolved-analyzer-inventory/v1",
                qualification = "DiagnosticOnly", admission = "NotAdmitted", runId, runManifestSha256 = _manifestSha,
                projectCaptureSha256 = Sha(projectBytes), projectAssetsUnchanged = true,
                restoreRequested = false, coreCompileRequested = false, cscRequested = false,
                analyzers = _roots.Select((x, i) => new { ordinal = i, fullPath = "C:/sdk/" + x.Path, byteLength = x.Bytes.Length, sha256 = Sha(x.Bytes) }).ToArray()
            });
            File.WriteAllBytes(_inventoryPath, inventory);
            _inventorySha = Sha(inventory);
            object[] roleRows = _roots.Select((x, i) => new
            {
                ordinal = i, cscPath = x.Path, byteLength = x.Bytes.Length, sha256 = mutateRole && i == 0 ? Sha([0]) : Sha(x.Bytes),
                roleQualification = "DiagnosticOnly", roleAdmission = "NotAdmitted",
                independentPeRole = x.Role, independentPeReason = "FixtureExactRole"
            }).Cast<object>().ToArray();
            byte[] roles = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.csharp-hls-analyzer-pe-role-classification-researchonly/v2",
                qualification = "DiagnosticOnly", admission = "NotAdmitted", runId, runManifestSha256 = _manifestSha,
                cscInputCaptureSha256 = Sha(cscBytes), targetResolvedAnalyzerInventorySha256 = _inventorySha,
                rows = roleRows
            });
            File.WriteAllBytes(_rolesPath, roles);
            _rolesSha = Sha(roles);
            if (roleSetV2)
            {
                object[] exactRows = _roots.Select((x, i) => new
                {
                    Schema = "circuitweave.csharp-hls-analyzer-pe-role-set-classification/v2",
                    Qualification = "DiagnosticOnly",
                    Admission = roleSetMutation == "promotion" && i == 1 ? "CandidateOnly" : "NotAdmitted",
                    Path = x.Path, Sha256 = Sha(x.Bytes),
                    Roles = dualRole && i == 1 ? new[] { "DiagnosticAnalyzer", "SourceGenerator" } :
                        new[] { x.Role == "GeneratorSupportDependency" ? "SourceGenerator" : x.Role },
                    Classification = partialRole && i == 2 ? "Partial" : "Complete",
                    Reason = partialRole && i == 2 ? "FixturePartialRole" : "FixtureCompleteRole"
                }).Cast<object>().ToArray();
                if (roleSetMutation == "order") Array.Reverse(exactRows);
                byte[] roleSet = JsonSerializer.SerializeToUtf8Bytes(new
                {
                    schema = roleSetMutation == "schema" ? "circuitweave.csharp-hls-analyzer-pe-role-set-run-diagnostic/v999" :
                        "circuitweave.csharp-hls-analyzer-pe-role-set-run-diagnostic/v1",
                    qualification = "DiagnosticOnly", admission = "NotAdmitted", runId,
                    runManifestSha256 = _manifestSha, cscInputCaptureSha256 = Sha(cscBytes),
                    roleReportSha256 = roleSetMutation == "rolejoin" ? Sha([0]) : _rolesSha,
                    status = roleSetMutation == "refused" ? "Refused" : null,
                    refusedCount = roleSetMutation == "refused" ? 1 : 0,
                    rows = exactRows
                });
                File.WriteAllBytes(_roleSetPath, roleSet);
                _roleSetSha = Sha(roleSet);
            }
        }

        public (int Exit, JsonDocument Report, string Stdout, string Stderr) Execute()
        {
            (int exit, JsonDocument? report, string stdout, string stderr) = ExecuteCore();
            return (exit, report ?? throw new InvalidDataException("Crosswalk did not publish its diagnostic report."), stdout, stderr);
        }

        public (int Exit, JsonDocument? Report, string Stdout, string Stderr) ExecuteRefusal() => ExecuteCore();
        public (int Exit, JsonDocument Report, string Stdout, string Stderr) ExecuteV2()
        {
            (int exit, JsonDocument? report, string stdout, string stderr) = ExecuteCore(v2: true);
            return (exit, report ?? throw new InvalidDataException("Crosswalk v2 did not publish its diagnostic report."), stdout, stderr);
        }
        public (int Exit, JsonDocument? Report, string Stdout, string Stderr) ExecuteV2Refusal(bool wrongSha = false) =>
            ExecuteCore(v2: true, wrongRoleSetSha: wrongSha);

        private (int Exit, JsonDocument? Report, string Stdout, string Stderr) ExecuteCore(bool v2 = false,
            bool wrongRoleSetSha = false)
        {
            string[] args = v2
                ? [
                    "csharp-hls", "csc-analyzer-invocation-crosswalk-v2",
                    "--run-manifest", _manifestPath, "--run-manifest-sha256", _manifestSha,
                    "--target-inventory", _inventoryPath, "--target-inventory-sha256", _inventorySha,
                    "--role-report", _rolesPath, "--role-report-sha256", _rolesSha,
                    "--role-set-report", _roleSetPath, "--role-set-report-sha256",
                    wrongRoleSetSha ? new string('0', 64) : _roleSetSha ?? throw new InvalidOperationException("Missing role-set fixture."),
                    "--output", OutputPath
                ]
                : [
                    "csharp-hls", "csc-analyzer-invocation-crosswalk",
                    "--run-manifest", _manifestPath, "--run-manifest-sha256", _manifestSha,
                    "--target-inventory", _inventoryPath, "--target-inventory-sha256", _inventorySha,
                    "--role-report", _rolesPath, "--role-report-sha256", _rolesSha,
                    "--output", OutputPath
                ];
            TextWriter originalOut = Console.Out, originalError = Console.Error;
            using StringWriter stdout = new(), stderr = new();
            try
            {
                Console.SetOut(stdout);
                Console.SetError(stderr);
                int exit = v2 ? CSharpHlsCscAnalyzerInvocationCrosswalkDiagnosticV2.Run(args) :
                    CSharpHlsCscAnalyzerInvocationCrosswalkDiagnosticV1.Run(args);
                JsonDocument? report = File.Exists(OutputPath) ? JsonDocument.Parse(File.ReadAllBytes(OutputPath)) : null;
                return (exit, report, stdout.ToString(), stderr.ToString());
            }
            finally
            {
                Console.SetOut(originalOut);
                Console.SetError(originalError);
            }
        }

        public void Dispose() => Directory.Delete(_directory, recursive: true);
    }

    private static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
