using System.Collections.Immutable;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using CircuitWeave.Frontend.Roslyn.Bridge;

static void Must(bool value, string message)
{
    if (!value) throw new InvalidOperationException(message);
    Console.WriteLine("PASS " + message);
}

if (!OperatingSystem.IsWindows())
{
    Console.WriteLine("SKIP Windows-only Csc process replay fixture.");
    return 0;
}

string host = Environment.GetEnvironmentVariable("CW_TEST_DOTNET_HOST") ?? @"C:\Program Files\dotnet\dotnet.exe";
string sdk = Environment.GetEnvironmentVariable("CW_TEST_DOTNET_SDK") ?? "11.0.100";
string compiler = Path.Combine(Path.GetDirectoryName(host)!, "sdk", sdk, "Roslyn", "bincore", "csc.dll");
if (!File.Exists(host) || !File.Exists(compiler)) throw new FileNotFoundException("Pinned test SDK host/compiler are missing.");
string hostSha = ShaFile(host), compilerSha = ShaFile(compiler);
Console.WriteLine($"PINNED_TEST_TOOLS compilerPath={compiler} csc={compilerSha} hostPath={host} host={hostSha}");
string temp = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.GetTempPath()));
string fixture = Path.Combine(temp, "cw-csc-replay-fixture-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(fixture);
try
{
    string baseRoot = Path.Combine(fixture, "baseline");
    string sourceRoot = Path.Combine(baseRoot, "source");
    string reference = Path.Combine(Path.GetDirectoryName(host)!, "packs", "Microsoft.NETCore.App.Ref",
        "11.0.0", "ref", "net11.0", "System.Runtime.dll");
    Directory.CreateDirectory(sourceRoot);
    string sourcePath = Path.Combine(sourceRoot, "Fixture.cs");
    byte[] sourceBytes = System.Text.Encoding.UTF8.GetBytes("public static class Fixture { public static int GetValue() => 42; }");
    File.WriteAllBytes(sourcePath, sourceBytes);

    string baseCompile = Path.Combine(baseRoot, "compiled");
    Directory.CreateDirectory(baseCompile);
    string basePe = Path.Combine(baseCompile, "Fixture.dll");
    string baseRef = Path.Combine(baseCompile, "Fixture.refout.dll");
    string pathMap = sourceRoot + "=/_/source";
    string[] command = [
        "/nostdlib+", "/deterministic+", "/unsafe-", "/checked-", "/target:library",
        "/langversion:preview", "/debug:portable",
        "/out:" + basePe, "/refout:" + baseRef, "/pathmap:" + pathMap,
        "/reference:" + reference, sourcePath
    ];
    var baseline = new ProcessStartInfo(host) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    baseline.ArgumentList.Add(compiler);
    foreach (string arg in command) baseline.ArgumentList.Add(arg);
    using (var process = Process.Start(baseline) ?? throw new InvalidOperationException("Could not launch pinned SDK Csc."))
    {
        string stdout = process.StandardOutput.ReadToEnd();
        string stderr = process.StandardError.ReadToEnd();
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException("Baseline Csc failed: " + stdout + stderr);
    }
    string basePdb = Path.ChangeExtension(basePe, ".pdb");
    Must(File.Exists(basePe) && File.Exists(basePdb) && File.Exists(baseRef), "SDK Csc baseline emitted PE, portable PDB, and refout");

    string referenceBytesSha = ShaFile(reference);
    var resolved = ImmutableArray.Create(
        new CscCandidateInputResolverV1.ResolvedInput(8, 0, "reference", "/reference:" + reference,
            "reference", "ref/System.Runtime.dll", reference, "ref/System.Runtime.dll",
            new FileInfo(reference).Length, referenceBytesSha, ImmutableArray.CreateRange(File.ReadAllBytes(reference))),
        new CscCandidateInputResolverV1.ResolvedInput(9, 1, "source", sourcePath,
            "source", "source/Fixture.cs", sourcePath, "source/Fixture.cs",
            sourceBytes.Length, Sha(sourceBytes), ImmutableArray.CreateRange(sourceBytes)));
    var tokens = ImmutableArray.Create(
        new CscCandidateInputResolverV1.CommandToken(0, "/nostdlib+", "option", null),
        new CscCandidateInputResolverV1.CommandToken(1, "/deterministic+", "option", null),
        new CscCandidateInputResolverV1.CommandToken(2, "/target:library", "option", null),
        new CscCandidateInputResolverV1.CommandToken(3, "/langversion:preview", "option", null),
        new CscCandidateInputResolverV1.CommandToken(4, "/debug:portable", "option", null),
        new CscCandidateInputResolverV1.CommandToken(5, "/out:" + basePe, "option", null),
        new CscCandidateInputResolverV1.CommandToken(6, "/refout:" + baseRef, "option", null),
        new CscCandidateInputResolverV1.CommandToken(7, "/pathmap:" + pathMap, "option", null),
        new CscCandidateInputResolverV1.CommandToken(8, "/reference:" + reference, "reference", 0),
        new CscCandidateInputResolverV1.CommandToken(9, sourcePath, "source", 1));
    string indexSha = new('a', 64), closureSha = new('b', 64), cscProfileSha = new('c', 64);
    var candidate = new CscCandidateInputResolverV1.Result(CscCandidateInputResolverV1.Schema,
        "CandidateOnly", "Fixture.Primary", "primary", indexSha, closureSha, cscProfileSha,
        resolved, [], tokens, "NotEstablished", "NotEstablished", "NotAdmitted");
    var options = tokens.Where(token => token.Kind == "option").Select(token =>
    {
        int colon = token.Token.IndexOf(':');
        string name = colon < 0 ? token.Token.ToLowerInvariant() : token.Token[..colon].ToLowerInvariant();
        string value = colon < 0 ? "true" : token.Token[(colon + 1)..];
        string category = name switch { "/out" or "/refout" => "output-path", "/pathmap" => "pathmap", "/debug" => "pdb", "/target" => "compiler-mode", _ => "compiler-mode" };
        return new CscReemitProfileAuditV1.Option(token.Ordinal, token.Token, name, value, category);
    }).ToImmutableArray();
    var inputs = resolved.Select(row => new CscReemitProfileAuditV1.Input(row.TokenOrdinal, row.CoreRowOrdinal,
        row.TokenKind, row.LogicalPath, row.ByteCount, row.Sha256)).ToImmutableArray();
    var profile = new CscReemitProfileAuditV1.Profile(CscReemitProfileAuditV1.Schema, "CandidateOnly",
        candidate.CommandNodeId, indexSha, closureSha, cscProfileSha, options, inputs,
        "NotRun", "NotRun", false, "NotAdmitted", "MappingOnly");
    var outputRows = ImmutableArray.Create(
        Expected("compiler-pe", "compiled/Fixture.dll", basePe),
        Expected("compiler-pdb", "compiled/Fixture.pdb", basePdb),
        Expected("compiler-refout", "compiled/Fixture.refout.dll", baseRef));
    var expected = new CscCandidateReplayRunnerV1.ExpectedOutputSet(
        CscCandidateReplayRunnerV1.ExpectedOutputSchema, outputRows);

    CscCandidateReplayRunnerV1.Result Replay(string suffix, CscCandidateReplayRunnerV1.ExpectedOutputSet set,
        int timeout = 30, string? toolPath = null, string? toolPin = null) => CscCandidateReplayRunnerV1.Run(new(candidate, profile,
            toolPath ?? compiler, toolPin ?? compilerSha, host, hostSha,
            Path.Combine(temp, "cw-csc-replay-" + suffix + "-" + Guid.NewGuid().ToString("N")),
            set, CscCandidateReplayRunnerV1.ComputeExpectedOutputSetSha256(set), timeout));

    var first = Replay("first", expected);
    Console.WriteLine("REPLAY_RESULT " + first.Status + " " + string.Join(";", first.Diagnostics));
    Console.WriteLine("BASE_PDB_DOCS " + string.Join("|", PdbDocuments(basePdb)));
    Console.WriteLine("REPLAY_PDB_DOCS " + string.Join("|", PdbDocuments(Path.Combine(first.OutputDirectory, "compiled", "Fixture.pdb"))));
    Must(first.Status == "Refused" && first.IndependentReplay == "NotPassed" && first.ExitCode == 0 &&
        first.Admission == "NotAdmitted" && first.ComparedOutputs == 2 &&
        first.Diagnostics.Any(value => value.Contains("compiler-pe", StringComparison.Ordinal)) &&
        File.Exists(Path.Combine(first.OutputDirectory, "compiled", "Fixture.dll")),
        "relocated Csc PE mismatch is retained while PDB/refout match and replay stays refused");
    string baselineCodeViewPath = CodeViewPath(basePe);
    string replayCodeViewPath = CodeViewPath(Path.Combine(first.OutputDirectory, "compiled", "Fixture.dll"));
    Must(!string.Equals(baselineCodeViewPath, replayCodeViewPath, StringComparison.OrdinalIgnoreCase),
        "PEReader confirms the CodeView PDB path changes with the relocated output directory");
    var second = Replay("repeat", expected);
    Must(second.Status == "Refused" && second.ExitCode == 0 &&
        second.Diagnostics.Any(value => value.Contains("compiler-pe", StringComparison.Ordinal)),
        "repeated relocated run still refuses byte mismatch");
    var mutatedRows = outputRows.SetItem(0, outputRows[0] with { Sha256 = new string('0', 64) });
    var mutated = Replay("mutated-expected", expected with { Files = mutatedRows });
    Must(mutated.Status == "Refused" && mutated.Admission == "NotAdmitted" && mutated.Diagnostics.Length > 0,
        "altered expected PE pin is refused after replay");
    var badTool = Replay("wrong-tool-pin", expected, toolPin: new string('0', 64));
    Must(badTool.Status == "Refused" && badTool.Diagnostics.Any(value => value.Contains("SHA-256 mismatch", StringComparison.Ordinal)),
        "wrong Csc image pin is rejected before launch");
    string sleepCompiler = CompileSleepHost(host, compiler, fixture, reference);
    var timeout = Replay("timeout", expected, timeout: 1, toolPath: sleepCompiler, toolPin: ShaFile(sleepCompiler));
    Must(timeout.Status == "Refused" && timeout.Diagnostics.Any(value => value.Contains("TimeoutException", StringComparison.Ordinal)),
        "bounded replay timeout kills the candidate compiler process");
    RunExactPathGeneratorFixture(host, compiler, hostSha, compilerSha, temp);
    Console.WriteLine("CSC_CANDIDATE_REPLAY_TESTS PASS status=Refused relocationMismatch=Observed admission=NotAdmitted");
    return 0;
}
finally
{
    // Preserve all new TEMP directories and outputs for audit; no recursive cleanup.
}

static CscCandidateReplayRunnerV1.ExpectedOutput Expected(string role, string relative, string path) =>
    new(role, relative, new FileInfo(path).Length, ShaFile(path));
static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static string ShaFile(string path) { using FileStream s = File.OpenRead(path); return Convert.ToHexStringLower(SHA256.HashData(s)); }
static string[] PdbDocuments(string path)
{
    using FileStream stream = File.OpenRead(path);
    using MetadataReaderProvider provider = MetadataReaderProvider.FromPortablePdbStream(stream);
    MetadataReader reader = provider.GetMetadataReader();
    return reader.Documents.Select(document => reader.GetString(reader.GetDocument(document).Name)).ToArray();
}
static string CodeViewPath(string path)
{
    using FileStream stream = File.OpenRead(path);
    using var pe = new PEReader(stream);
    DebugDirectoryEntry entry = pe.ReadDebugDirectory().Single(row => row.Type == DebugDirectoryEntryType.CodeView);
    return pe.ReadCodeViewDebugDirectoryData(entry).Path;
}

static string CompileSleepHost(string host, string compiler, string root, string reference)
{
    string dir = Path.Combine(root, "sleep-host");
    Directory.CreateDirectory(dir);
    string source = Path.Combine(dir, "Sleep.cs");
    string output = Path.Combine(dir, "Sleep.dll");
    File.WriteAllText(source, "public static class Sleep { public static void Main(string[] args) { System.Threading.Thread.Sleep(10000); } }");
    var start = new ProcessStartInfo(host) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
    start.ArgumentList.Add(compiler);
    string threadReference = Path.Combine(Path.GetDirectoryName(reference)!, "System.Threading.Thread.dll");
    foreach (string argument in new[] { "/nostdlib+", "/target:exe", "/out:" + output,
        "/reference:" + reference, "/reference:" + threadReference, source }) start.ArgumentList.Add(argument);
    using Process process = Process.Start(start) ?? throw new InvalidOperationException("Sleep host compiler did not start.");
    process.WaitForExit();
    if (process.ExitCode != 0) throw new InvalidOperationException(process.StandardError.ReadToEnd());
    File.WriteAllText(Path.Combine(dir, "Sleep.runtimeconfig.json"),
        "{\"runtimeOptions\":{\"tfm\":\"net11.0\",\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"11.0.0\"}}}");
    return output;
}

static void RunExactPathGeneratorFixture(string host, string compiler, string hostSha, string compilerSha, string temp)
{
    string sdkRoot = Path.GetDirectoryName(compiler)!;
    string refRoot = Path.Combine(Path.GetDirectoryName(host)!, "packs", "Microsoft.NETCore.App.Ref", "11.0.0", "ref", "net11.0");
    string runtimeRef = Path.Combine(refRoot, "System.Runtime.dll");
    string immutableRef = Path.Combine(refRoot, "System.Collections.Immutable.dll");
    string codeAnalysisRef = Path.Combine(sdkRoot, "Microsoft.CodeAnalysis.dll");
    string fixtureRoot = Path.Combine(temp, "cw-exact-path-generator-fixture-" + Guid.NewGuid().ToString("N"));
    string output = Path.Combine(temp, "cw-exact-path-replay-" + Guid.NewGuid().ToString("N"));
    string generatorSource = Path.Combine(output, "virtual", "generator-source", "FixtureGenerator.cs");
    string generatorAssembly = Path.Combine(output, "virtual", "analyzers", "FixtureGenerator.dll");
    string mainSource = Path.Combine(output, "virtual", "source", "Main.cs");
    string baselineCwd = Path.Combine(output, "virtual", "cwd");
    Directory.CreateDirectory(Path.GetDirectoryName(generatorSource)!);
    Directory.CreateDirectory(Path.GetDirectoryName(generatorAssembly)!);
    Directory.CreateDirectory(Path.GetDirectoryName(mainSource)!);
    Directory.CreateDirectory(baselineCwd);
    File.WriteAllText(generatorSource,
        "using System.Text; using Microsoft.CodeAnalysis; using Microsoft.CodeAnalysis.Text; " +
        "[Generator] public sealed class FixtureGenerator : ISourceGenerator { " +
        "public void Initialize(GeneratorInitializationContext context) {} " +
        "public void Execute(GeneratorExecutionContext context) => context.AddSource(\"Generated.g.cs\", " +
        "SourceText.From(\"public static class Generated { public static int Value => 42; }\", Encoding.UTF8)); }");
    File.WriteAllText(mainSource, "public static class Entry { public static int GetValue() => Generated.Value; }");

    RunCompiler(host, compiler, Path.Combine(output, "virtual"), [
        "/nostdlib+", "/target:library", "/out:analyzers/FixtureGenerator.dll",
        "/reference:" + runtimeRef, "/reference:" + immutableRef, "/reference:" + codeAnalysisRef,
        "generator-source/FixtureGenerator.cs"]);
    string baseGenerated = Path.Combine(baselineCwd, "generated");
    string baseCompiled = Path.Combine(baselineCwd, "compiled");
    Directory.CreateDirectory(baseGenerated);
    Directory.CreateDirectory(baseCompiled);
    string basePe = Path.Combine(baseCompiled, "Entry.dll");
    string baseRefout = Path.Combine(baseCompiled, "Entry.refout.dll");
    string baseAnalyzer = generatorAssembly;
    RunCompiler(host, compiler, baselineCwd, [
        "/nostdlib+", "/deterministic+", "/unsafe-", "/checked-", "/target:library",
        "/langversion:15.0", "/nullable:enable", "/optimize+", "/debug:portable",
        "/out:compiled/Entry.dll", "/refout:compiled/Entry.refout.dll", "/generatedfilesout:generated",
        "/pathmap:" + Path.Combine(output, "virtual", "source") + "=/_/source",
        "/reference:" + runtimeRef, "/analyzer:" + baseAnalyzer, mainSource]);
    string basePdb = Path.ChangeExtension(basePe, ".pdb");
    string[] generatedFiles = Directory.GetFiles(baseGenerated, "*.cs", SearchOption.AllDirectories);
    Must(generatedFiles.Length == 1, "SDK Csc source generator produced exactly one generated source file");

    string sourceToken = Path.Combine(output, "virtual", "source", "Main.cs");
    string referenceToken = Path.Combine(output, "virtual", "references", "System.Runtime.dll");
    string analyzerToken = Path.Combine(output, "virtual", "analyzers", "FixtureGenerator.dll");
    string pathMapToken = "/pathmap:" + Path.Combine(output, "virtual", "source") + "=/_/source";
    string[] commandOptions = [
        "/nostdlib+", "/deterministic+", "/unsafe-", "/checked-", "/target:library",
        "/langversion:15.0", "/nullable:enable", "/optimize+", "/debug:portable",
        "/out:compiled/Entry.dll", "/refout:compiled/Entry.refout.dll", "/generatedfilesout:generated",
        pathMapToken];
    string[] commandTokens = [.. commandOptions, "/reference:" + referenceToken,
        "/analyzer:" + analyzerToken, sourceToken];
    var candidateInputs = ImmutableArray.Create(
        Resolved(commandOptions.Length, 0, "reference", "/reference:" + referenceToken, "reference", "refs/System.Runtime.dll", referenceToken, "references/System.Runtime.dll", runtimeRef),
        Resolved(commandOptions.Length + 1, 1, "analyzer", "/analyzer:" + analyzerToken, "analyzer", "analyzers/FixtureGenerator.dll", analyzerToken, "analyzers/FixtureGenerator.dll", baseAnalyzer),
        Resolved(commandOptions.Length + 2, 2, "source", sourceToken, "source", "src/Main.cs", sourceToken, "source/Main.cs", mainSource));
    var orderedTokens = ImmutableArray.CreateBuilder<CscCandidateInputResolverV1.CommandToken>();
    for (int ordinal = 0; ordinal < commandTokens.Length; ordinal++)
    {
        string token = commandTokens[ordinal];
        if (ordinal < commandOptions.Length)
        {
            orderedTokens.Add(new(ordinal, token, "option", null));
            int colon = token.IndexOf(':');
            string name = colon < 0 ? token.ToLowerInvariant() : token[..colon].ToLowerInvariant();
            string value = colon < 0 ? "true" : token[(colon + 1)..];
        }
        else
        {
            var row = candidateInputs.Single(input => input.TokenOrdinal == ordinal);
            orderedTokens.Add(new(ordinal, token, row.TokenKind, row.CoreRowOrdinal));
        }
    }
    string indexSha = new('d', 64), closureSha = new('e', 64), profileSha = new('f', 64);
    var candidate = new CscCandidateInputResolverV1.Result(CscCandidateInputResolverV1.Schema,
        "CandidateOnly", "Fixture.GeneratorCsc", "primary", indexSha, closureSha, profileSha,
        candidateInputs, [], orderedTokens.ToImmutable(), "NotEstablished", "NotEstablished", "NotAdmitted");
    CscGeneratorProfileCrosswalkV1.Result generatorCrosswalk = CscGeneratorProfileCrosswalkV1.Derive(candidate);
    Must(generatorCrosswalk.Status == "CandidateProfileDerived" &&
        generatorCrosswalk.PathMapOptions.SequenceEqual([pathMapToken]),
        "generator crosswalk binds pathmap separately from GeneratorDriver settings");
    CscReemitProfileAuditV1.Result reemitAudit = CscReemitProfileAuditV1.Audit(candidate, generatorCrosswalk);
    Must(reemitAudit.Status == CscReemitProfileAuditV1.AuditStatus.CandidateOnly && reemitAudit.Profile is not null,
        "strict reemit audit accepts the captured ordered pathmap");
    CscReemitProfileAuditV1.Profile profile = reemitAudit.Profile!;
    string generatedRelative = Path.GetRelativePath(baseGenerated, generatedFiles[0]);
    string generatedBytesSha = ShaFile(generatedFiles[0]);
    var rows = ImmutableArray.Create(
        OutputRow("compiler-pe", "workspace/cwd/compiled/Entry.dll", basePe),
        OutputRow("compiler-pdb", "workspace/cwd/compiled/Entry.pdb", basePdb),
        OutputRow("compiler-refout", "workspace/cwd/compiled/Entry.refout.dll", baseRefout),
        new CscCandidateReplayRunnerV1.ExpectedOutput("generator-source", generatedRelative,
            new FileInfo(generatedFiles[0]).Length, generatedBytesSha));
    var expected = new CscCandidateReplayRunnerV1.ExpectedOutputSet(CscCandidateReplayRunnerV1.ExpectedOutputSchema, rows);
    var redirects = ImmutableArray.Create(
        new CscCandidateReplayRunnerV1.DirectoryRedirect("virtual/source", "inputs/source"),
        new CscCandidateReplayRunnerV1.DirectoryRedirect("virtual/references", "inputs/references"),
        new CscCandidateReplayRunnerV1.DirectoryRedirect("virtual/analyzers", "inputs/analyzers"),
        new CscCandidateReplayRunnerV1.DirectoryRedirect("virtual/cwd", "workspace/cwd"),
        new CscCandidateReplayRunnerV1.DirectoryRedirect("workspace/cwd/generated", "outputs/generated"));
    CscCandidateReplayRunnerV1.Request ExactRequest(
        CscCandidateReplayRunnerV1.ExpectedOutputSet outputSet, string? compilerPath = null,
        string? compilerPin = null, int timeoutSeconds = 30) => new(candidate, profile,
            compilerPath ?? compiler, compilerPin ?? compilerSha, host, hostSha, output, outputSet,
            CscCandidateReplayRunnerV1.ComputeExpectedOutputSetSha256(outputSet), timeoutSeconds)
        {
            ReplayMode = CscCandidateReplayRunnerV1.ExactSandboxPathMode,
            WorkingDirectoryRelativePath = "virtual/cwd",
            GeneratedOutputDirectoryRelativePath = "outputs/generated",
            DirectoryRedirects = redirects
        };
    // The baseline and replay use the same absolute TEMP-root paths and ordered token strings.
    Directory.Delete(output, recursive: true);
    CscCandidateReplayRunnerV1.Result replay = CscCandidateReplayRunnerV1.Run(ExactRequest(expected));
    Console.WriteLine($"EXACT_RESULT {replay.Status}/{replay.IndependentReplay} compared={replay.ComparedOutputs} cleanup={replay.JunctionCleanupCompleted} diagnostics={string.Join(";", replay.Diagnostics)}");
    Must(replay.Status == "CandidateOnly" && replay.IndependentReplay == "Passed" && replay.ComparedOutputs == 4 &&
        replay.JunctionCleanupCompleted,
        "exact-path replay matches PE/PDB/refout and generated source through five temporary NTFS junctions");
    Must(redirects.All(redirect => !Directory.Exists(Path.Combine(output, redirect.LinkRelativePath.Replace('/', '\\')))),
        "all exact-path junctions are removed after successful replay");

    string badSource = "/bad-option";
    var failingTokens = candidate.CommandTokens.Add(new(candidate.CommandTokens.Length, badSource, "option", null));
    var failingOptions = profile.OrderedOptions.Add(new(candidate.CommandTokens.Length, badSource, badSource, "true", "compiler-mode"));
    var failingCandidate = candidate with { CommandTokens = failingTokens };
    var failingProfile = profile with { OrderedOptions = failingOptions };
    string exceptionOutput = output;
    CscCandidateReplayRunnerV1.Request ExceptionRequest() => ExactRequestFor(exceptionOutput, expected,
        failingCandidate, failingProfile, compiler, compilerSha, host, hostSha, redirects);
    Directory.Delete(output, recursive: true);
    CscCandidateReplayRunnerV1.Result exceptionResult = CscCandidateReplayRunnerV1.Run(ExceptionRequest());
    Must(exceptionResult.Status == "Refused" && exceptionResult.JunctionCleanupCompleted &&
        redirects.All(redirect => !Directory.Exists(Path.Combine(exceptionOutput, redirect.LinkRelativePath.Replace('/', '\\')))),
        "compiler failure restores all exact-path junctions");

    string timeoutOutput = output;
    string sleepHost = CompileSlowCompiler(host, compiler, fixtureRoot, runtimeRef);
    Directory.Delete(output, recursive: true);
    CscCandidateReplayRunnerV1.Result timeout = CscCandidateReplayRunnerV1.Run(
        ExactRequestFor(timeoutOutput, expected, candidate, profile, sleepHost, ShaFile(sleepHost), host, hostSha, redirects, 1));
    Must(timeout.Status == "Refused" && timeout.JunctionCleanupCompleted &&
        timeout.Diagnostics.Any(diagnostic => diagnostic.Contains("TimeoutException", StringComparison.Ordinal)) &&
        redirects.All(redirect => !Directory.Exists(Path.Combine(timeoutOutput, redirect.LinkRelativePath.Replace('/', '\\')))),
        "timeout kills the compiler and restores all exact-path junctions");

    static CscCandidateInputResolverV1.ResolvedInput Resolved(int tokenOrdinal, int rowOrdinal, string kind,
        string token, string role, string logical, string originalPath, string sandboxPath, string bytesPath)
    {
        byte[] bytes = File.ReadAllBytes(bytesPath);
        return new(tokenOrdinal, rowOrdinal, kind, token, role, logical, originalPath, sandboxPath,
            bytes.LongLength, Sha(bytes), ImmutableArray.CreateRange(bytes));
    }
    static CscCandidateReplayRunnerV1.ExpectedOutput OutputRow(string role, string relative, string path) =>
        new(role, relative, new FileInfo(path).Length, ShaFile(path));
}

static void RunCompiler(string host, string compiler, string workingDirectory, string[] arguments)
{
    var start = new ProcessStartInfo(host) { WorkingDirectory = workingDirectory, UseShellExecute = false,
        RedirectStandardOutput = true, RedirectStandardError = true };
    start.ArgumentList.Add(compiler);
    foreach (string argument in arguments) start.ArgumentList.Add(argument);
    using Process process = Process.Start(start) ?? throw new InvalidOperationException("Could not start fixture Csc.");
    string stdout = process.StandardOutput.ReadToEnd();
    string stderr = process.StandardError.ReadToEnd();
    process.WaitForExit();
    if (process.ExitCode != 0) throw new InvalidOperationException("Fixture Csc failed: " + stdout + stderr);
}

static CscCandidateReplayRunnerV1.Request ExactRequestFor(string output,
    CscCandidateReplayRunnerV1.ExpectedOutputSet expected, CscCandidateInputResolverV1.Result candidate,
    CscReemitProfileAuditV1.Profile profile, string compiler, string compilerSha,
    string host, string hostSha, ImmutableArray<CscCandidateReplayRunnerV1.DirectoryRedirect> redirects,
    int timeoutSeconds = 30) => new(candidate, profile, compiler, compilerSha, host, hostSha, output, expected,
        CscCandidateReplayRunnerV1.ComputeExpectedOutputSetSha256(expected), timeoutSeconds)
    {
        ReplayMode = CscCandidateReplayRunnerV1.ExactSandboxPathMode,
        WorkingDirectoryRelativePath = "virtual/cwd",
        GeneratedOutputDirectoryRelativePath = "outputs/generated",
        DirectoryRedirects = redirects
    };

static string CompileSlowCompiler(string host, string compiler, string root, string reference)
{
    string dir = Path.Combine(root, "slow-compiler");
    Directory.CreateDirectory(dir);
    string source = Path.Combine(dir, "Slow.cs");
    string output = Path.Combine(dir, "Slow.dll");
    File.WriteAllText(source, "public static class Slow { public static void Main(string[] args) { System.Threading.Thread.Sleep(10000); } }");
    string threadReference = Path.Combine(Path.GetDirectoryName(reference)!, "System.Threading.Thread.dll");
    RunCompiler(host, compiler, dir, ["/nostdlib+", "/target:exe", "/out:" + output,
        "/reference:" + reference, "/reference:" + threadReference, source]);
    File.WriteAllText(Path.ChangeExtension(output, ".runtimeconfig.json"),
        "{\"runtimeOptions\":{\"tfm\":\"net11.0\",\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"11.0.0\"}}}");
    return output;
}
