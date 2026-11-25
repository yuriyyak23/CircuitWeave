using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Frontend.Roslyn.Bridge;

using var fixture = Fixture.Create();
CscAppContainerReplayPlanV1.Result plan = CscAppContainerReplayPlanV1.Plan(fixture.Request);
if (plan.Schema != CscAppContainerReplayPlanV1.Schema || plan.Status != "Blocked" ||
    plan.Execution != "NotEstablished" || plan.Provenance != "NotEstablished" ||
    plan.Admission != "NotAdmitted" || plan.IndependentReplay != "NotRun" || plan.Runnable)
    throw new InvalidOperationException("Planner widened claims or failed to block overlapping output/input layout.");
if (plan.Arguments.Length != 1324 || plan.Arguments.Where((x, i) => x.Ordinal != i).Any())
    throw new InvalidOperationException("Planner lost original argument ordering.");
if (plan.Arguments.Where(x => x.Kind == "source")
    .Any(x => x.LaunchToken != x.OriginalToken || x.RewrittenAbsoluteInput))
    throw new InvalidOperationException("One or more captured relative source operands changed.");
if (plan.Arguments.Where(x => x.RewrittenAbsoluteInput).Count() != 196)
    throw new InvalidOperationException("Planner did not rewrite exactly the 196 absolute file operands.");
if (plan.ExactWorkingDirectoryAlias != fixture.Cwd || plan.WorkspaceFiles.Length != 1300 ||
    plan.Outputs.Length != 4 || plan.ExpectedOutputs.Length != 3 || plan.ExpectedGeneratedOutputs.Length != 50 ||
    plan.OutputJunctions.Length != 1)
    throw new InvalidOperationException("Planner output does not cover the frozen primary path/output layout.");
foreach (int ordinal in fixture.OutputOptionOrdinals)
    if (plan.Arguments[ordinal].LaunchToken != plan.Arguments[ordinal].OriginalToken)
        throw new InvalidOperationException("Captured output path option was rewritten.");
if (plan.Blockers.Count(x => x.StartsWith("CapturedInputOverlapsWritableCompilerOutputJunction:", StringComparison.Ordinal)) != 3 ||
    !plan.Blockers.Any(x => x.StartsWith("ExternalWorkingDirectoryAliasPathAlreadyExists:", StringComparison.Ordinal)) ||
    !plan.Blockers.Contains("WindowsHostConcurrentPathReplacementThreatModelNotQualified"))
    throw new InvalidOperationException("Planner did not report existing alias, obj input/output overlap, and host threat-model gates.");
Console.WriteLine("PASS pinned primary ordinal shape: refs 10–189; outputs 194/196/197; source operands 219–1322; trailing option 1323.");
Console.WriteLine("PASS 1,104 relative sources unchanged; 196 absolute rows SHA-bound; V4 has 3 compiler outputs and V3 has 50 generated outputs.");
Console.WriteLine("PASS exact CWD/output tokens preserved; planner blocks the 3 captured obj source overlaps and makes no runnable claim.");

ExpectRefused("missing rebase", fixture.Request with
    { AbsoluteInputRebases = fixture.Request.AbsoluteInputRebases.RemoveAt(0) });
ExpectRefused("stale input SHA", fixture.Request with
    { AbsoluteInputRebases = fixture.Request.AbsoluteInputRebases.SetItem(0,
        fixture.Request.AbsoluteInputRebases[0] with { Sha256 = new string('0', 64) }) });
ExpectRefused("altered target", fixture.Request with
    { AbsoluteInputRebases = fixture.Request.AbsoluteInputRebases.SetItem(0,
        fixture.Request.AbsoluteInputRebases[0] with { SandboxRelativePath = "../../escape.dll" }) });
ExpectRefused("duplicate rebase", fixture.Request with
    { AbsoluteInputRebases = fixture.Request.AbsoluteInputRebases.Add(fixture.Request.AbsoluteInputRebases[0]) });
ExpectRefused("wrong role", fixture.Request with
    { AbsoluteInputRebases = fixture.Request.AbsoluteInputRebases.SetItem(0,
        fixture.Request.AbsoluteInputRebases[0] with { CoreRole = "generated-source" }) });
ExpectRefused("wrong exact CWD", fixture.Request with { ExactWorkingDirectoryAlias = fixture.Cwd + "\\other" });
ExpectRefused("altered argv/profile pin", fixture.Request with
    { CapturedOutputProfile = fixture.Request.CapturedOutputProfile with { PrimaryArgvSha256 = new string('0', 64) } });
ExpectRefused("wrong V4 profile pin", fixture.Request with
    { ExpectedCapturedOutputProfileSha256 = new string('0', 64) });
ExpectRefused("wrong V3 profile pin", fixture.Request with
    { ExpectedCapturedGeneratedOutputProfileSha256 = new string('0', 64) });
ExpectRefused("wrong Golden binding pin", fixture.Request with
    { ExpectedGoldenCaptureBindingSha256 = new string('0', 64) });
ExpectRefused("substituted Golden commit", fixture.Request with
    { GoldenBinding = fixture.Request.GoldenBinding with { GoldenCommit = new string('0', 40) } });
ExpectRefused("substituted capture profile pin", fixture.Request with
    { GoldenBinding = fixture.Request.GoldenBinding with { CaptureIndexSha256 = new string('0', 64) } });
ExpectRefused("wrong rebase manifest pin", fixture.Request with
    { ExpectedAbsoluteInputRebaseManifestSha256 = new string('0', 64) });
Console.WriteLine("PASS missing/stale/altered/duplicate/role-mismatched rebases and wrong CWD/profile/Golden-binding/manifest pins refused.");

static void ExpectRefused(string name, CscAppContainerReplayPlanV1.Request request)
{
    try
    {
        _ = CscAppContainerReplayPlanV1.Plan(request);
        throw new InvalidOperationException("Planner accepted negative case: " + name);
    }
    catch (InvalidDataException) { }
}

sealed class Fixture : IDisposable
{
    public required CscAppContainerReplayPlanV1.Request Request { get; init; }
    public required string Cwd { get; init; }
    public required string CwdParent { get; init; }
    public required int[] OutputOptionOrdinals { get; init; }

    public void Dispose()
    {
        if (Directory.Exists(CwdParent)) Directory.Delete(CwdParent, recursive: true);
    }

    public static Fixture Create()
    {
        const int sourceCount = 1104;
        const int absoluteCount = 196;
        string cwdParent = Path.Combine(Path.GetTempPath(), "cw-captured-cwd-fixture-" + Guid.NewGuid().ToString("N"));
        string cwd = Path.Combine(cwdParent, "HybridCPU_ISE");
        Directory.CreateDirectory(cwd);
        string node = @"C:\Users\Yuriy\AppData\Local\Temp\HybridCPU-Ise-pinned-rawblobs-6946ccab-20261124\HybridCPU_ISE\HybridCPU_ISE.csproj|Configuration=Release;TargetFramework=net11.0";
        string shaIndex = new('c', 64), shaCore = new('d', 64), shaClosureRoot = new('b', 64);
        string[] kinds = ["reference", "analyzer", "analyzer-config", "embedded", "source-link"];
        string[] prefixes = ["/reference:", "/analyzer:", "/analyzerconfig:", "/embed:", "/sourcelink:"];
        string[] roles = ["reference", "analyzer", "analyzer-config", "embedded", "source-link"];
        var tokens = new SortedDictionary<int, CscCandidateInputResolverV1.CommandToken>();
        var inputs = ImmutableArray.CreateBuilder<CscCandidateInputResolverV1.ResolvedInput>(sourceCount + absoluteCount);
        var rebases = ImmutableArray.CreateBuilder<CscAppContainerReplayPlanV1.InputRebase>(absoluteCount);
        void AddOption(int ordinal, string value) => tokens.Add(ordinal,
            new(ordinal, value, "option", null));

        string[] headOptions = ["/unsafe-", "/checked-", "/nowarn:1701,1702", "/fullpaths", "/nostdlib+",
            "/errorreport:prompt", "/warn:11", "/define:RELEASE;NET11_0", "/highentropyva+", "/nullable:enable"];
        for (int i = 0; i < headOptions.Length; i++) AddOption(i, headOptions[i]);
        for (int i = 0; i < 180; i++) AddAbsoluteInput(10 + i, "reference", "reference",
            "/reference:", $@"C:\capture\refs\R{i:D3}.dll");
        AddOption(190, "/features:InterceptorsNamespaces=;Microsoft.Extensions.Validation.Generated");
        AddOption(191, "/debug-");
        AddOption(192, "/debug:portable");
        AddOption(193, "/filealign:512");
        AddOption(194, @"/generatedfilesout:obj\Release\net11.0\/generated");
        AddOption(195, "/optimize+");
        AddOption(196, @"/out:obj\Release\net11.0\HybridCPU_ISE.dll");
        AddOption(197, @"/refout:obj\Release\net11.0\refint\HybridCPU_ISE.dll");
        AddOption(198, "/target:library");
        AddOption(199, "/warnaserror-");
        AddOption(200, "/utf8output");
        AddOption(201, "/deterministic+");
        AddAbsoluteInput(202, "source-link", "source-link", "/sourcelink:",
            cwd + @"\obj\Release\net11.0\HybridCPU_ISE.sourcelink.json");
        AddOption(203, "/langversion:15.0");
        for (int i = 0; i < 3; i++) AddAbsoluteInput(204 + i, "embedded", "embedded", "/embed:",
            cwd + $@"\obj\Release\net11.0\Embedded{i}.cs");
        for (int i = 0; i < 2; i++) AddAbsoluteInput(207 + i, "analyzer-config", "analyzer-config", "/analyzerconfig:",
            cwd + $@"\obj\Release\net11.0\Generated{i}.editorconfig");
        for (int i = 0; i < 10; i++) AddAbsoluteInput(209 + i, "analyzer", "analyzer", "/analyzer:",
            $@"C:\Program Files\dotnet\sdk\11.0.100\analyzers\A{i:D2}.dll");

        var sourceRows = ImmutableArray.CreateBuilder<CscCapturedGeneratedOutputProfileV3.SourceOperand>(sourceCount);
        for (int i = 0; i < sourceCount; i++)
        {
            int ordinal = 219 + i;
            string operand = i switch
            {
                1101 => @"obj\Release\net11.0\HybridCPU_ISE.GlobalUsings.g.cs",
                1102 => @"obj\Release\net11.0\.NETCoreApp,Version=v11.0.AssemblyAttributes.cs",
                1103 => @"obj\Release\net11.0\HybridCPU_ISE.AssemblyInfo.cs",
                _ => $@"Arch\Unit{i:D4}.cs"
            };
            string originalPath = Path.GetFullPath(operand, cwd);
            byte[] bytes = Encoding.UTF8.GetBytes("class U" + i);
            string sha = Hash(bytes);
            int coreRow = 1000 + i;
            tokens.Add(ordinal, new(ordinal, operand, "source", coreRow));
            inputs.Add(new(ordinal, coreRow, "source", operand, "csc-source", operand, originalPath,
                $"source/{i:D4}.cs", bytes.Length, sha, ImmutableArray.CreateRange(bytes)));
            sourceRows.Add(new(i, coreRow, node, operand, $"input/source/{i:D4}.cs", bytes.Length, sha));
        }
        AddOption(1323, "/warnaserror+:NU1605,SYSLIB0011");
        if (tokens.Count != 1324) throw new InvalidOperationException("Synthetic argv must match observed 1324-token shape.");

        var generatedWitnesses = ImmutableArray.CreateBuilder<CscCandidateInputResolverV1.GeneratedWitness>(50);
        var generatedRows = ImmutableArray.CreateBuilder<CscCapturedGeneratedOutputProfileV3.GeneratedOutput>(50);
        var outputRowsV3 = ImmutableArray.CreateBuilder<CscCapturedGeneratedOutputProfileV3.OutputRow>(3);
        var outputRowsV4 = ImmutableArray.CreateBuilder<CscCapturedCompilerOutputProfileV4.OutputRow>(3);
        AddCompilerOutput("compiler-pe", 3001, "outputs/HybridCPU_ISE.dll", 10, '1');
        AddCompilerOutput("compiler-pdb", 3002, "outputs/HybridCPU_ISE.pdb", 10, '2');
        AddCompilerOutput("compiler-refout", 3003, "outputs/refint/HybridCPU_ISE.dll", 10, '3');
        for (int i = 0; i < 50; i++)
        {
            int rowOrdinal = 4000 + i;
            byte[] bytes = [(byte)i];
            string logical = $"Generator/G{i:D2}.g.cs";
            string original = Path.Combine(cwd, "obj", "Release", "net11.0", "generated", logical);
            string sha = Hash(bytes);
            generatedWitnesses.Add(new(rowOrdinal, node, logical, original, bytes.Length, sha,
                ImmutableArray.CreateRange(bytes)));
            generatedRows.Add(new(i, rowOrdinal, node, logical, $"input/generated/{i:D2}.cs", bytes.Length, sha));
        }

        string argvSha = CscAppContainerReplayPlanV1.ComputeArgvSha256(tokens.Values.Select(x => x.Token));
        var command = new CscClosureProfileV1.Command(node, "primary", cwd,
            Path.Combine(cwd, "obj", "Release", "net11.0", "generated"), argvSha,
            tokens.Values.Select(x => new CscClosureProfileV1.CommandToken(x.Ordinal, x.Token, x.Kind, x.CoreRowOrdinal)).ToArray());
        var closureProfile = new CscClosureProfileV1.Profile(CscClosureProfileV1.Schema, "candidate-only",
            shaClosureRoot, shaIndex, shaIndex, shaCore, [command], [], [], [],
            new("NotEstablished", "NotEstablished", "NotAdmitted"));
        byte[] closureBytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(closureProfile);
        string shaClosure = Hash(closureBytes);
        var candidate = new CscCandidateInputResolverV1.Result(CscCandidateInputResolverV1.Schema,
            "CandidateOnly", node, "primary", shaIndex, shaCore, shaClosure, inputs.ToImmutable(),
            generatedWitnesses.ToImmutable(), tokens.Values.ToImmutableArray(), "NotEstablished", "NotEstablished", "NotAdmitted");
        var outputProfile = new CscCapturedCompilerOutputProfileV4.Profile(
            CscCapturedCompilerOutputProfileV4.Schema, "candidate-only", "NotEstablished", "NotEstablished",
            "NotAdmitted", "NotRun", shaClosure, shaIndex, shaCore, shaClosureRoot, shaClosureRoot,
            new string('a', 64), new string('9', 64), new string('8', 64), new string('7', 64), node, argvSha,
            ["compiler-pe", "compiler-pdb", "compiler-refout"], outputRowsV4.ToArray(), "NotPresent", new string('6', 64), new string('5', 64));
        var generatedProfile = new CscCapturedGeneratedOutputProfileV3.Profile(
            CscCapturedGeneratedOutputProfileV3.Schema, "candidate-only", "NotEstablished", "NotEstablished",
            "NotAdmitted", "NotRun", shaClosure, shaIndex, shaCore, shaClosureRoot, node, argvSha,
            ["compiler-pe", "compiler-pdb", "compiler-refout"], "NotPresent", sourceRows.ToArray(),
            generatedRows.ToArray(), outputRowsV3.ToArray());
        string outputManifestSha = CscAppContainerReplayPlanV1.ComputeExpectedOutputManifestSha256(outputProfile, generatedProfile);
        var goldenBinding = new CscAppContainerReplayPlanV1.GoldenCaptureBinding(
            CscAppContainerReplayPlanV1.PinnedGoldenCommit, CscAppContainerReplayPlanV1.PinnedGoldenTree,
            shaIndex, shaClosureRoot, shaIndex, shaCore, shaClosure,
            CscAppContainerReplayPlanV1.ComputeCapturedGeneratedOutputProfileSha256(generatedProfile),
            CscAppContainerReplayPlanV1.ComputeCapturedOutputProfileSha256(outputProfile), outputManifestSha);
        ImmutableArray<CscAppContainerReplayPlanV1.InputRebase> rebaseRows = rebases.ToImmutable();
        var request = new CscAppContainerReplayPlanV1.Request(candidate, closureBytes, outputProfile,
            CscAppContainerReplayPlanV1.ComputeCapturedOutputProfileSha256(outputProfile), generatedProfile,
            CscAppContainerReplayPlanV1.ComputeCapturedGeneratedOutputProfileSha256(generatedProfile),
            goldenBinding, CscAppContainerReplayPlanV1.ComputeGoldenCaptureBindingSha256(goldenBinding),
            cwd, "workspace/HybridCPU_ISE", Path.GetTempPath(), rebaseRows,
            CscAppContainerReplayPlanV1.ComputeAbsoluteInputRebaseManifestSha256(rebaseRows));
        return new Fixture { Request = request, Cwd = cwd, CwdParent = cwdParent, OutputOptionOrdinals = [194, 196, 197] };

        void AddAbsoluteInput(int ordinal, string kind, string role, string prefix, string original)
        {
            byte[] bytes = Encoding.UTF8.GetBytes("frozen input " + ordinal);
            string sha = Hash(bytes);
            int coreRow = 5000 + ordinal;
            string token = prefix + original;
            tokens.Add(ordinal, new(ordinal, token, kind, coreRow));
            inputs.Add(new(ordinal, coreRow, kind, token, role, "input/" + ordinal, original,
                $"candidate/{ordinal:D4}.bin", bytes.Length, sha, ImmutableArray.CreateRange(bytes)));
            rebases.Add(new(ordinal, coreRow, kind, role, original,
                $"inputs/absolute/{ordinal:D4}.bin", bytes.Length, sha));
        }
        void AddCompilerOutput(string role, int row, string relative, long size, char digest)
        {
            string sha = new(digest, 64);
            outputRowsV3.Add(new(role, row, node, relative, relative, size, sha));
            outputRowsV4.Add(new(role, relative, size, sha));
        }
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
}
