// SPDX-License-Identifier: MIT
// EXT-04 isolated regression runner. Fake responses test only admission/protocol, NEVER EDA semantics.
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend.Circt.External;
using CircuitWeave.Backend.Circt.External.Slang;
using CircuitWeave.Backend.Circt.External.Verible;
using CircuitWeave.ToolBridge;

internal static class Program
{
    private static int _pass;
    private static int _fail;
    private static readonly string Sha = new('a', 64);
    private static readonly HdlToolPin Slang = new("slang", Sha, "slang-fixture-version");
    private static readonly HdlToolPin Lint = new("verible-lint", Sha, "lint-fixture-version");
    private static readonly HdlToolPin Format = new("verible-format", Sha, "format-fixture-version");

    public static async Task<int> Main(string[] args)
    {
        var root = Path.Combine(Path.GetTempPath(), "cw-ext04-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        try
        {
            await UnitCases(root);
            if (args.Contains("--real", StringComparer.Ordinal))
                await RealCases(root);
            if (args.Contains("--real-verible", StringComparer.Ordinal))
                await RealVeribleCases(root);
            Console.WriteLine("EXT04 PASS=" + _pass + " FAIL=" + _fail +
                " MODE=" + (args.Contains("--real-verible", StringComparer.Ordinal) ?
                    "real-verible" : args.Contains("--real", StringComparer.Ordinal) ? "real-slang" : "unit"));
            return _fail == 0 ? 0 : 1;
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); }
            catch (IOException) { Console.Error.WriteLine("Fixture cleanup blocked: " + root); }
        }
    }

    private static async Task UnitCases(string root)
    {
        var valid = MakeInput(root, "valid");
        var snapshot = HdlSourceSnapshot.Capture(valid);

        await Test("multifile macro/generate source closure, ordered sources and top", async () =>
        {
            var fake = SlangFake(_ => (0, "[]", ""));
            var result = await new SlangHdlSemanticAnalyzer(fake, Slang, true)
                .AnalyzeAsync(valid, CancellationToken.None);
            Assert(result.Completed && result.ExitCode == 0 &&
                result.ExternalAstDigest is null && result.SourceSetDigest == valid.SourceSetDigest,
                "read-only observation");
            var argv = fake.Calls.Last().Arguments;
            Assert(argv.Contains("--single-unit") && argv.Contains("--disable-local-includes") &&
                argv.Contains("--top") && argv.Contains("top") &&
                argv.Contains(snapshot.Absolute("rtl/top.sv")) &&
                argv.Contains(snapshot.Absolute("rtl/child.sv")) &&
                argv.Contains(snapshot.Absolute("inc/defs.svh")) == false &&
                argv.Contains("WIDTH=8"), "ordered exact CLI arguments");
        });

        await Test("snapshot collections cannot be rewritten after source hash admission", async () =>
        {
            var captured = HdlSourceSnapshot.Capture(valid);
            var originalSource = captured.Input.SourceFiles[0];
            var originalRoot = captured.Input.IncludeRoots[0];
            var originalDefine = captured.Input.Defines["WIDTH"];
            var originalHash = captured.Input.SourceSha256["rtl/top.sv"];
            var originalText = captured.Texts["rtl/top.sv"];

            MustBeReadOnly(() => ((IList<string>)captured.Input.SourceFiles)[0] = "rtl/evil.sv");
            MustBeReadOnly(() => ((IList<string>)captured.Input.IncludeRoots)[0] = "outside");
            MustBeReadOnly(() => ((IDictionary<string, string>)captured.Input.Defines)["WIDTH"] = "99");
            MustBeReadOnly(() => ((IDictionary<string, string>)captured.Input.SourceSha256)["rtl/top.sv"] =
                new string('f', 64));
            MustBeReadOnly(() => ((IDictionary<string, string>)captured.Texts)["rtl/top.sv"] =
                "module evil; endmodule");

            Assert(captured.Input.SourceFiles[0] == originalSource &&
                captured.Input.IncludeRoots[0] == originalRoot &&
                captured.Input.Defines["WIDTH"] == originalDefine &&
                captured.HashOf("rtl/top.sv") == originalHash &&
                captured.Texts["rtl/top.sv"] == originalText,
                "manifest, source and text snapshot remained byte-identical");

            // Mutable original caller collections must also not affect an already-captured copy.
            var sourceInputs = valid.SourceFiles.ToArray();
            var manifestInputs = valid.SourceSha256.ToDictionary(p => p.Key, p => p.Value);
            var copy = valid with { SourceFiles = sourceInputs, SourceSha256 = manifestInputs };
            var stable = HdlSourceSnapshot.Capture(copy);
            sourceInputs[0] = "evil.sv";
            manifestInputs["rtl/top.sv"] = new string('0', 64);
            stable.AssertUnchanged();
            Assert(stable.Input.SourceFiles[0] == originalSource &&
                stable.HashOf("rtl/top.sv") == originalHash, "caller mutations cannot change pins");
            await Task.CompletedTask;
        });

        await Test("no explicit permission: no tool invocation", async () =>
        {
            var fake = SlangFake(_ => (0, "[]", ""));
            await Refuses("CW-HDL-APPROVAL", () => new SlangHdlSemanticAnalyzer(fake, Slang, false)
                .AnalyzeAsync(valid, CancellationToken.None));
            Assert(fake.Calls.Count == 0, "not launched without approval");
        });

        await Test("invalid token produces error diagnostic and non-success outcome", async () =>
        {
            var error = Diagnostics("error", "ExpectedToken",
                "unexpected token", snapshot.Absolute("rtl/top.sv") + ":2:9");
            var fake = SlangFake(_ => (1, error, ""));
            var result = await new SlangHdlSemanticAnalyzer(fake, Slang, true)
                .AnalyzeAsync(valid, CancellationToken.None);
            Assert(!result.Completed && result.ExitCode == 1 &&
                result.Diagnostics.Count == 1 &&
                result.Diagnostics[0].SourceFile == "rtl/top.sv" &&
                result.Diagnostics[0].Line == 2 &&
                result.Diagnostics[0].Column == 9 &&
                result.Diagnostics[0].SourceSha256 == valid.SourceSha256["rtl/top.sv"],
                "bounded native file/line/column mapping");
        });

        await Test("invalid explicit top cannot silently infer another top", async () =>
        {
            var wrongTop = valid with { TopModule = "absent" };
            wrongTop = wrongTop with { SourceSetDigest = HdlSourceSnapshot.ManifestDigest(wrongTop) };
            var fake = SlangFake(_ => (1, Diagnostics("error", "UnknownTop",
                "top module absent does not exist", null), ""));
            var result = await new SlangHdlSemanticAnalyzer(fake, Slang, true)
                .AnalyzeAsync(wrongTop, CancellationToken.None);
            Assert(!result.Completed && fake.Calls.Last().Arguments.Contains("absent"),
                "explicit missing top not accepted");
        });

        await Test("unknown static include refused before running a binary", async () =>
        {
            var bad = MakeInput(root, "missing-include",
                "`include \"unknown.svh\"\nmodule top; endmodule\n");
            var fake = SlangFake(_ => (0, "[]", ""));
            await Refuses("CW-HDL-INCLUDE", () => new SlangHdlSemanticAnalyzer(fake, Slang, true)
                .AnalyzeAsync(bad, CancellationToken.None));
            Assert(fake.Calls.Count == 0, "no native launch");
        });

        await Test("relative include escape and macro-computed include refused", async () =>
        {
            foreach (var (id, source) in new[]
            {
                ("include-traversal", "`include \"../secret.svh\"\nmodule top; endmodule\n"),
                ("include-macro", "`include `HEADER\nmodule top; endmodule\n")
            })
            {
                var bad = MakeInput(root, id, source);
                await Refuses("CW-HDL-INCLUDE", () => new SlangHdlSemanticAnalyzer(
                    SlangFake(_ => (0, "[]", "")), Slang, true)
                    .AnalyzeAsync(bad, CancellationToken.None));
            }
        });

        await Test("commented-out includes and trailing comments do not add active includes", async () =>
        {
            var comments = MakeInput(root, "commented-includes",
                "// \u0060include \"not-real.svh\"\n" +
                "/* \u0060include \"not-real.svh\"\n" +
                " * \u0060line 999 \"foreign.sv\" 0 */\n" +
                "\u0060include \"defs.svh\" // allowed trailing comment\n" +
                "module top; endmodule\n");
            HdlSourceSnapshot.Capture(comments).AssertUnchanged();
            await Task.CompletedTask;
        });

        await Test("oversized pinned source refused before any tool invocation", async () =>
        {
            var oversized = MakeInput(root, "oversized-file");
            var path = Path.Combine(oversized.SnapshotRoot, "rtl", "top.sv");
            File.WriteAllBytes(path, new byte[8 * 1024 * 1024 + 1]);
            var hashes = oversized.SourceSha256.ToDictionary(p => p.Key, p => p.Value);
            hashes["rtl/top.sv"] = HdlSourceSnapshot.Sha256(File.ReadAllBytes(path));
            oversized = oversized with { SourceSha256 = hashes };
            oversized = oversized with { SourceSetDigest = HdlSourceSnapshot.ManifestDigest(oversized) };
            var fake = SlangFake(_ => (0, "[]", ""));
            await Refuses("CW-HDL-SIZE", () => new SlangHdlSemanticAnalyzer(fake, Slang, true)
                .AnalyzeAsync(oversized, CancellationToken.None));
            Assert(fake.Calls.Count == 0, "oversized input never reaches native tool");
        });

        await Test("stale source digest blocks tool launch", async () =>
        {
            var bad = valid with { SourceSetDigest = new string('b', 64) };
            var fake = SlangFake(_ => (0, "[]", ""));
            await Refuses("CW-HDL-STALE", () => new SlangHdlSemanticAnalyzer(fake, Slang, true)
                .AnalyzeAsync(bad, CancellationToken.None));
            Assert(fake.Calls.Count == 0, "no tool invoked");
        });

        await Test("symlinked snapshot root refused before native execution on Linux", async () =>
        {
            if (!OperatingSystem.IsLinux()) return;
            var linkedRoot = Path.Combine(root, "symlinked-snapshot-root");
            Directory.CreateSymbolicLink(linkedRoot, valid.SnapshotRoot);
            var bad = valid with { SnapshotRoot = linkedRoot };
            var fake = SlangFake(_ => (0, "[]", ""));
            await Refuses("CW-HDL-PATH", () => new SlangHdlSemanticAnalyzer(fake, Slang, true)
                .AnalyzeAsync(bad, CancellationToken.None));
            Assert(fake.Calls.Count == 0, "no native tool invoked with symlinked root");
        });

        await Test("stale source bytes detected before execution", async () =>
        {
            var bad = MakeInput(root, "mutate-before");
            File.AppendAllText(Path.Combine(bad.SnapshotRoot, "rtl", "top.sv"), "//changed\n");
            var fake = SlangFake(_ => (0, "[]", ""));
            await Refuses("CW-HDL-STALE", () => new SlangHdlSemanticAnalyzer(fake, Slang, true)
                .AnalyzeAsync(bad, CancellationToken.None));
            Assert(fake.Calls.Count == 0, "no native launch on modified source");
        });

        await Test("stale mapping or external path always refused", async () =>
        {
            var fake = SlangFake(_ => (1, Diagnostics("error", "WrongFile",
                "malicious location", "/elsewhere/not-pinned.sv:1:1"), ""));
            await Refuses("CW-HDL-MAP", () => new SlangHdlSemanticAnalyzer(fake, Slang, true)
                .AnalyzeAsync(valid, CancellationToken.None));
        });

        await Test("malformed JSON and version mismatch fail closed", async () =>
        {
            await Refuses("CW-HDL-PROTOCOL", () => new SlangHdlSemanticAnalyzer(
                SlangFake(_ => (0, "{not-json", "")), Slang, true)
                .AnalyzeAsync(valid, CancellationToken.None));
            await Refuses("CW-HDL-VERSION", () => new SlangHdlSemanticAnalyzer(
                new FakeBridge(inv => Result(inv, 0, "unknown-version", "")), Slang, true)
                .AnalyzeAsync(valid, CancellationToken.None));
        });

        await Test("truncated tool output refused, never success", async () =>
        {
            await Refuses("CW-HDL-TOOLPIN", () => new SlangHdlSemanticAnalyzer(
                new FakeBridge(inv => inv.Arguments.SequenceEqual(["--version"]) ?
                    Result(inv, 0, Slang.ExactVersionStdout, "") :
                    Result(inv, 0, "[]", "", truncated: true)), Slang, true)
                .AnalyzeAsync(valid, CancellationToken.None));
        });

        await Test("missing or contradictory ToolBridge audit cannot yield completed observation", async () =>
        {
            var missing = new FakeBridge(inv => inv.Arguments.SequenceEqual(["--version"]) ?
                Result(inv, 0, Slang.ExactVersionStdout, "") :
                Result(inv, 0, "[]", "") with { Audit = null });
            await Refuses("CW-HDL-AUDIT", () => new SlangHdlSemanticAnalyzer(missing,
                Slang, true).AnalyzeAsync(valid, CancellationToken.None));
            Assert(missing.Calls.Count == 2, "version probe succeeded, missing analysis audit refused");

            var inconsistent = new FakeBridge(inv => inv.Arguments.SequenceEqual(["--version"]) ?
                Result(inv, 0, Slang.ExactVersionStdout, "") :
                Result(inv, 0, "[]", "") with { Audit = new ToolAuditRecord(inv.ToolId, Sha,
                    new string('b', 64), HdlSourceSnapshot.Sha256("[]"),
                    HdlSourceSnapshot.Sha256(""), 29,
                    ToolBridgeDiagnosticCodes.Success, false, 1) });
            await Refuses("CW-HDL-AUDIT", () => new SlangHdlSemanticAnalyzer(inconsistent,
                Slang, true).AnalyzeAsync(valid, CancellationToken.None));
        });

        await Test("changed tool text cannot reuse stale stdout audit SHA", async () =>
        {
            var corrupt = new FakeBridge(inv => inv.Arguments.SequenceEqual(["--version"]) ?
                Result(inv, 0, Slang.ExactVersionStdout, "") :
                Result(inv, 0, "[]", "") with
                {
                    Audit = new ToolAuditRecord(inv.ToolId, Sha, new string('b', 64),
                        HdlSourceSnapshot.Sha256("DIFFERENT"), HdlSourceSnapshot.Sha256(""),
                        0, ToolBridgeDiagnosticCodes.Success, false, 1)
                });
            await Refuses("CW-HDL-AUDIT", () => new SlangHdlSemanticAnalyzer(corrupt,
                Slang, true).AnalyzeAsync(valid, CancellationToken.None));
        });

        await Test("oversized fake capture cannot bypass per-stream output limit", async () =>
        {
            var overflowing = new FakeBridge(inv => Result(inv, 0,
                inv.Arguments.SequenceEqual(["--version"]) ? Slang.ExactVersionStdout :
                    new string('x', 262_145), ""));
            await Refuses("CW-HDL-TOOLPIN", () => new SlangHdlSemanticAnalyzer(overflowing,
                Slang, true).AnalyzeAsync(valid, CancellationToken.None));
        });

        await Test("out of range location denied for pinned source", async () =>
        {
            var fake = SlangFake(_ => (1,
                Diagnostics("error", "InvalidCoordinate", "bad location",
                    snapshot.Absolute("rtl/top.sv") + ":999:999"), ""));
            await Refuses("CW-HDL-MAP", () => new SlangHdlSemanticAnalyzer(fake,
                Slang, true).AnalyzeAsync(valid, CancellationToken.None));
        });

        await Test("source mutation during invocation detected", async () =>
        {
            var bad = MakeInput(root, "mutate-during");
            var fake = new FakeBridge(inv =>
            {
                if (inv.Arguments.SequenceEqual(["--version"]))
                    return Result(inv, 0, Slang.ExactVersionStdout, "");
                File.AppendAllText(Path.Combine(bad.SnapshotRoot, "rtl", "child.sv"), "//mutation\n");
                return Result(inv, 0, "[]", "");
            });
            await Refuses("CW-HDL-STALE", () => new SlangHdlSemanticAnalyzer(fake, Slang, true)
                .AnalyzeAsync(bad, CancellationToken.None));
        });

        await Test("lint diagnostic is advisory, no format on lint error", async () =>
        {
            var fake = VeribleFake(valid, hasLintFinding: true);
            var result = await new VeribleHdlQualityProvider(fake, Lint, Format, true)
                .InspectAsync(new HdlQualityRequest(valid.SourceSetDigest, "default",
                    ["rtl/top.sv"], true) { PinnedInput = valid }, CancellationToken.None);
            Assert(!result.Completed && result.Diagnostics.Count == 1 &&
                result.Diagnostics[0].SourceSha256 == valid.SourceSha256["rtl/top.sv"] &&
                result.Candidates.Count == 0 &&
                result.FormatInvocationDigest is null &&
                fake.Calls.All(c => c.ToolId != "verible-format"), "no formatter on lint errors");
        });

        await Test("format output is in-memory candidate, original source remains immutable", async () =>
        {
            var original = File.ReadAllBytes(snapshot.Absolute("rtl/top.sv"));
            var fake = VeribleFake(valid, hasLintFinding: false);
            var result = await new VeribleHdlQualityProvider(fake, Lint, Format, true)
                .InspectAsync(new HdlQualityRequest(valid.SourceSetDigest, "none",
                    ["rtl/top.sv"], true) { PinnedInput = valid }, CancellationToken.None);
            Assert(result.Completed && result.Candidates.Count == 1 &&
                result.ProposedOutputFiles.Single() == "memory:rtl/top.sv" &&
                result.Candidates[0].SuggestedSha256 ==
                    HdlSourceSnapshot.Sha256(result.Candidates[0].SuggestedText) &&
                result.Candidates[0].OriginalSha256 == valid.SourceSha256["rtl/top.sv"] &&
                result.ArtifactSetDigest is not null &&
                result.FormatInvocationDigest is { Length: 64 } &&
                File.ReadAllBytes(snapshot.Absolute("rtl/top.sv")).SequenceEqual(original) &&
                fake.Calls.All(c => !c.Arguments.Any(a => a.Contains("inplace",
                    StringComparison.OrdinalIgnoreCase) || a.Contains("autofix=patch",
                    StringComparison.OrdinalIgnoreCase))) &&
                !File.Exists(snapshot.Absolute("rtl/top.sv") + ".candidate"),
                "no source writes or autoapply");
        });

        await Test("formatter missing pin and stderr report never turn into success", async () =>
        {
            await Refuses("CW-HDL-QUALITY", () => new VeribleHdlQualityProvider(
                VeribleFake(valid, false), Lint, null, true)
                .InspectAsync(new HdlQualityRequest(valid.SourceSetDigest, "default",
                    ["rtl/top.sv"], true) { PinnedInput = valid }, CancellationToken.None));
            var fake = VeribleFake(valid, false, formatError: true);
            await Refuses("CW-HDL-FORMAT", () => new VeribleHdlQualityProvider(fake, Lint,
                Format, true).InspectAsync(new HdlQualityRequest(valid.SourceSetDigest,
                "none", ["rtl/top.sv"], true) { PinnedInput = valid }, CancellationToken.None));
        });

        await Test("quality request stale digest or unsupported ruleset refuses", async () =>
        {
            var fake = VeribleFake(valid, false);
            await Refuses("CW-HDL-QUALITY", () => new VeribleHdlQualityProvider(fake,
                Lint, Format, true).InspectAsync(new HdlQualityRequest(new string('0',64),
                "default", ["rtl/top.sv"], false) { PinnedInput = valid }, CancellationToken.None));
            await Refuses("CW-HDL-QUALITY", () => new VeribleHdlQualityProvider(fake,
                Lint, Format, true).InspectAsync(new HdlQualityRequest(valid.SourceSetDigest,
                "--autofix=inplace", ["rtl/top.sv"], false) { PinnedInput = valid }, CancellationToken.None));
        });
    }

    private static HdlAnalysisInput MakeInput(string parent, string sub, string? topSource = null)
    {
        var root = Path.GetFullPath(Path.Combine(parent, sub));
        Directory.CreateDirectory(Path.Combine(root, "rtl"));
        Directory.CreateDirectory(Path.Combine(root, "inc"));
        File.WriteAllText(Path.Combine(root, "inc", "defs.svh"), "`define WIDTH 8\n");
        File.WriteAllText(Path.Combine(root, "rtl", "child.sv"), """
            module child #(parameter int W = 8) (
                input logic [W-1:0] a, b,
                output logic [W-1:0] y
            );
                for (genvar i = 0; i < W; i++) begin : g
                    assign y[i] = a[i] ^ b[i];
                end
            endmodule
            """);
        File.WriteAllText(Path.Combine(root, "rtl", "top.sv"), topSource ??
            "`include \"defs.svh\"\nmodule top(input logic [7:0] a,b, output logic [7:0] y);\n" +
            "  child #(.W(`WIDTH)) dut(.a(a),.b(b),.y(y));\nendmodule\n");
        var paths = new[] { "rtl/child.sv", "rtl/top.sv", "inc/defs.svh" };
        var hashes = paths.ToDictionary(p => p, p => HdlSourceSnapshot.Sha256(
            File.ReadAllBytes(Path.Combine(root, p.Replace('/', Path.DirectorySeparatorChar)))),
            StringComparer.Ordinal);
        var input = new HdlAnalysisInput(["rtl/child.sv", "rtl/top.sv"], ["inc"],
            new Dictionary<string, string> { ["WIDTH"] = "8" }, "top", new string('0', 64))
        {
            SnapshotRoot = root,
            SourceSha256 = hashes
        };
        return input with { SourceSetDigest = HdlSourceSnapshot.ManifestDigest(input) };
    }

    private static string Diagnostics(string severity, string code, string message, string? location)
    {
        var entry = new Dictionary<string, object?>
        {
            ["severity"] = severity, ["code"] = code, ["message"] = message
        };
        if (location is not null) entry["location"] = location;
        return JsonSerializer.Serialize(new[] { entry });
    }

    private static FakeBridge SlangFake(Func<ToolInvocation, (int Exit, string Out, string Err)> action) =>
        new(inv => inv.Arguments.SequenceEqual(["--version"]) ?
            Result(inv, 0, Slang.ExactVersionStdout, "") :
            Feed(inv, action));

    private static ToolInvocationResult Feed(ToolInvocation invocation,
        Func<ToolInvocation, (int Exit, string Out, string Err)> action)
    {
        var (code, stdout, stderr) = action(invocation);
        return Result(invocation, code, stdout, stderr);
    }

    private static FakeBridge VeribleFake(HdlAnalysisInput input,
        bool hasLintFinding, bool formatError = false)
    {
        return new FakeBridge(inv =>
        {
            if (inv.Arguments.SequenceEqual(["--version"]))
                return Result(inv, 0, inv.ToolId == "verible-format" ?
                    Format.ExactVersionStdout : Lint.ExactVersionStdout, "");
            if (inv.ToolId == "verible-format")
                return formatError ? Result(inv, 1, "", "formatter error") :
                    Result(inv, 0, "module top;\nendmodule\n", "");
            var error = hasLintFinding ?
                Path.Combine(input.SnapshotRoot, "rtl", "top.sv") +
                    ":3:5: style issue [no-tabs]\n" : "";
            return Result(inv, hasLintFinding ? 1 : 0, "", error);
        });
    }

    private static ToolInvocationResult Result(ToolInvocation invocation,
        int code, string stdout, string stderr, bool truncated = false) =>
        new(invocation.ToolId, Sha, code, stdout, stderr, TimeSpan.FromMilliseconds(1), truncated)
        {
            Audit = new ToolAuditRecord(invocation.ToolId, Sha, new string('b', 64),
                HdlSourceSnapshot.Sha256(stdout), HdlSourceSnapshot.Sha256(stderr),
                code, code == 0 ? ToolBridgeDiagnosticCodes.Success :
                ToolBridgeDiagnosticCodes.NonzeroExit, truncated, 1)
        };

    private static async Task Refuses(string code, Func<Task> action)
    {
        try { await action(); }
        catch (HdlAnalysisRefusalException e) when (e.Code == code) { return; }
        throw new Exception("Expected refusal " + code);
    }

    private static void MustBeReadOnly(Action mutation)
    {
        try { mutation(); }
        catch (NotSupportedException) { return; }
        throw new Exception("Snapshot exposed a mutable backing collection");
    }

    private static void Assert(bool okay, string diagnostic)
    {
        if (!okay) throw new Exception(diagnostic);
    }

    private static async Task Test(string name, Func<Task> action)
    {
        try
        {
            await action();
            ++_pass;
            Console.WriteLine("PASS " + name);
        }
        catch (Exception e)
        {
            ++_fail;
            Console.Error.WriteLine("FAIL " + name + ": " + e);
        }
    }

    private static async Task RealCases(string root)
    {
        var executable = Environment.GetEnvironmentVariable("CW_EXT04_SLANG_PATH");
        var hash = Environment.GetEnvironmentVariable("CW_EXT04_SLANG_SHA256");
        var version = Environment.GetEnvironmentVariable("CW_EXT04_SLANG_VERSION_STDOUT");
        var approved = Environment.GetEnvironmentVariable("CW_EXT04_ALLOW_NATIVE") == "yes";
        if (!approved || string.IsNullOrEmpty(executable) ||
            !HdlSourceSnapshot.ValidHash(hash) || string.IsNullOrEmpty(version))
        {
            Console.Error.WriteLine("BLOCKED: real EDA requires explicit approval, trusted slang path, SHA-256 and exact --version stdout.");
            ++_fail;
            return;
        }
        var pin = new HdlToolPin("slang", hash!, version!);
        var bridge = new PinnedProcessToolBridge([new PinnedTool(pin.ToolId, executable!, hash!)]);
        var valid = MakeInput(root, "native-valid");
        await Test("native slang multifile macro/generate elaboration", async () =>
        {
            var result = await new SlangHdlSemanticAnalyzer(bridge, pin, true)
                .AnalyzeAsync(valid, CancellationToken.None);
            Assert(result.Completed && result.Diagnostics.All(d => d.Severity != "error"),
                "native slang did not successfully elaborate the fixture");
        });
        var invalid = MakeInput(root, "native-invalid", "module top; @@@ endmodule\n");
        await Test("native slang invalid token", async () =>
        {
            var result = await new SlangHdlSemanticAnalyzer(bridge, pin, true)
                .AnalyzeAsync(invalid, CancellationToken.None);
            Assert(!result.Completed && result.Diagnostics.Any(d => d.Severity == "error"),
                "invalid token was not rejected");
        });
        var missingTop = valid with { TopModule = "absent" };
        missingTop = missingTop with { SourceSetDigest = HdlSourceSnapshot.ManifestDigest(missingTop) };
        await Test("native slang unknown top", async () =>
        {
            var result = await new SlangHdlSemanticAnalyzer(bridge, pin, true)
                .AnalyzeAsync(missingTop, CancellationToken.None);
            Assert(!result.Completed, "slang did not reject explicitly missing top");
        });
    }

    private static async Task RealVeribleCases(string root)
    {
        var approved = Environment.GetEnvironmentVariable("CW_EXT04_ALLOW_NATIVE") == "yes";
        var lintPath = Environment.GetEnvironmentVariable("CW_EXT04_VERIBLE_LINT_PATH");
        var lintSha = Environment.GetEnvironmentVariable("CW_EXT04_VERIBLE_LINT_SHA256");
        var lintVersion = Environment.GetEnvironmentVariable("CW_EXT04_VERIBLE_LINT_VERSION_STDOUT");
        var formatPath = Environment.GetEnvironmentVariable("CW_EXT04_VERIBLE_FORMAT_PATH");
        var formatSha = Environment.GetEnvironmentVariable("CW_EXT04_VERIBLE_FORMAT_SHA256");
        var formatVersion = Environment.GetEnvironmentVariable("CW_EXT04_VERIBLE_FORMAT_VERSION_STDOUT");
        if (!approved || string.IsNullOrEmpty(lintPath) ||
            !HdlSourceSnapshot.ValidHash(lintSha) || string.IsNullOrEmpty(lintVersion) ||
            string.IsNullOrEmpty(formatPath) || !HdlSourceSnapshot.ValidHash(formatSha) ||
            string.IsNullOrEmpty(formatVersion))
        {
            Console.Error.WriteLine("BLOCKED: real Verible needs explicitly approved lint/format paths, SHA-256 and exact version stdout.");
            ++_fail;
            return;
        }
        var lint = new HdlToolPin("verible-lint", lintSha!, lintVersion!);
        var format = new HdlToolPin("verible-format", formatSha!, formatVersion!);
        var bridge = new PinnedProcessToolBridge(
        [
            new PinnedTool(lint.ToolId, lintPath!, lintSha!),
            new PinnedTool(format.ToolId, formatPath!, formatSha!)
        ]);
        var valid = MakeInput(root, "native-verible-valid",
            "module top(input logic a, output logic y);\n" +
            "  assign y = a;\nendmodule\n");
        await Test("native Verible formatting candidate never replaces original source", async () =>
        {
            var path = Path.Combine(valid.SnapshotRoot, "rtl", "top.sv");
            var bytes = File.ReadAllBytes(path);
            var observed = await new VeribleHdlQualityProvider(bridge, lint, format, true)
                .InspectAsync(new HdlQualityRequest(valid.SourceSetDigest, "none",
                    ["rtl/top.sv"], true) { PinnedInput = valid }, CancellationToken.None);
            Assert(observed.Completed && observed.Candidates.Count == 1 &&
                observed.Candidates[0].OriginalSha256 == valid.SourceSha256["rtl/top.sv"] &&
                observed.Candidates[0].SuggestedSha256 ==
                    HdlSourceSnapshot.Sha256(observed.Candidates[0].SuggestedText) &&
                File.ReadAllBytes(path).SequenceEqual(bytes),
                "native formatter did not produce a pinned, read-only candidate");
        });
        var invalid = MakeInput(root, "native-verible-invalid",
            "module top; @@@ endmodule\n");
        await Test("native Verible lint catches invalid token", async () =>
        {
            var observed = await new VeribleHdlQualityProvider(bridge, lint, format, true)
                .InspectAsync(new HdlQualityRequest(invalid.SourceSetDigest, "none",
                    ["rtl/top.sv"], false) { PinnedInput = invalid }, CancellationToken.None);
            Assert(!observed.Completed && observed.Diagnostics.Count > 0,
                "native Verible did not report invalid SystemVerilog");
        });
    }

    private sealed class FakeBridge(Func<ToolInvocation, ToolInvocationResult> responder) : IHardwareToolBridge
    {
        public List<ToolInvocation> Calls { get; } = [];
        public Task<ToolInvocationResult> InvokeAsync(ToolInvocation invocation,
            CancellationToken cancellationToken = default)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Calls.Add(invocation);
            return Task.FromResult(responder(invocation));
        }
    }
}
