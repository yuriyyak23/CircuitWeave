using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Sby;

internal static class Program
{
    private static int _passes, _failures;
    private const string GoodRtl =
        "module add8(input [7:0] a,b, output [7:0] y); assign y = a + b; endmodule\n";
    private const string WrongRtl =
        "module add8(input [7:0] a,b, output [7:0] y); assign y = a - b; endmodule\n";
    private const string AssertProperty =
        "module cw_ext05_harness(input [7:0] a,b);\n" +
        "wire [7:0] y; add8 dut(.a(a),.b(b),.y(y));\n" +
        "always @* assert(y == a + b); endmodule\n";
    private const string CoverProperty =
        "module cw_ext05_harness(input [7:0] a,b);\n" +
        "wire [7:0] y; add8 dut(.a(a),.b(b),.y(y));\n" +
        "always @* cover(y == 8'hff); endmodule\n";
    private const string Assumptions = "// explicitly empty assumption source\n";
    private const string Witness =
        "$date\n today\n$end\n$version\n test fixture ONLY\n$end\n" +
        "$timescale 1ns $end\n$enddefinitions $end\n#0\n";

    public static async Task<int> Main(string[] args)
    {
        if (args.Length != 1 || args[0] != "--unit")
        {
            Console.Error.WriteLine("HWE0599: Unit fixture mode only. Native EDA not installed or permitted; NOT RUN.");
            return 42;
        }

        await Test("pure job compilation - pinned single task, no force/PATH", async () =>
        {
            var job = SbyFormalProofProvider.Prepare(Request());
            Need(job.Configuration.Contains("mode bmc\n") &&
                job.Configuration.Contains("depth 8\n") &&
                job.Configuration.Contains("expect PASS\n") &&
                job.ToolPins.Any(p => p.ToolId == "yosys-smtbmc") &&
                job.ExpectedPropertyIds.SequenceEqual(["P_ADD"]) &&
                job.Configuration.Contains("smtbmc z3\n") &&
                job.Configuration.Contains("prep -top cw_ext05_harness\n") &&
                job.Configuration.Contains("design.sv\nproperties.sv\nassumptions.sv\n") &&
                job.Arguments.SequenceEqual(new[] { "-d", "cw-ext05",
                    "--yosys", "/opt/cw-reviewed/yosys", "--smtbmc",
                    "/opt/cw-reviewed/yosys-smtbmc", "job.sby" }) &&
                job.InvocationDigest.Length == 64 &&
                !job.Configuration.Contains("shell", StringComparison.Ordinal) &&
                !job.Arguments.Contains("-f"), "Wrong job surface.");
            await Task.CompletedTask;
        });
        await Test("raw bmc PASS is not independent proof", async () =>
        {
            var request = Request();
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(request, CancellationToken.None);
            Expect(got, ExternalFormalOutcome.RawPass);
            Need(!got.IndependentlyQualified && got.PropertyInventoryMatched &&
                got.Engine == "smtbmc" && got.Solver == "z3" &&
                got.Depth == 8 && got.ExitCode == 0 &&
                got.RtlSetDigest == request.RtlSetDigest &&
                got.PropertySetDigest == request.PropertySetDigest &&
                got.AssumptionsDigest == request.AssumptionsDigest &&
                got.LogDigest?.Length == 64 && got.InvocationDigest?.Length == 64 &&
                got.ToolPins.Count == 4 &&
                got.EngineVersion == "FIXTURE-NOT-A-REAL-PIN",
                "Raw observation provenance missing.");
            var review = SbyLadderReview.Describe(got, new string('e', 64),
                new string('f', 64));
            Need(review.Requirement.Mandatory &&
                review.Requirement.Bound == "bmc:8" &&
                review.Submission.VerificationScopeId.Length == 64,
                "Independent ladder review handoff loses scope.");
        });
        await Test("raw unbounded prove PASS is scoped", async () =>
        {
            var request = Request(mode: "prove");
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(request, CancellationToken.None);
            Expect(got, ExternalFormalOutcome.RawPass);
            Need(got.ProofMode == "prove" && got.Depth == 8,
                "Prove mode was changed.");
        });
        await Test("property FAIL with real-format synthetic witness", async () =>
        {
            var request = Request(rtl: WrongRtl);
            var got = await new SbyFormalProofProvider(new FixtureRunner("FAIL"))
                .CheckAsync(request, CancellationToken.None);
            Expect(got, ExternalFormalOutcome.PropertyFail);
            Need(got.WitnessArtifactDigest?.Length == 64, "Witness digest missing.");
        });
        await Test("property FAIL without witness is not a legitimate counterexample", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("FAIL", witness: false))
                .CheckAsync(Request(rtl: WrongRtl), CancellationToken.None);
            Expect(got, ExternalFormalOutcome.MissingWitness);
            Need(got.DiagnosticCode == "HWE0518", "Wrong missing witness diagnostic.");
        });
        await Test("cover PASS requires trace0 and never asserts equivalence", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(Request(mode: "cover", property: CoverProperty), CancellationToken.None);
            Expect(got, ExternalFormalOutcome.RawPass);
            Need(got.WitnessArtifactDigest?.Length == 64 && !got.IndependentlyQualified,
                "Cover result must have witness and remain raw.");
        });
        await Test("cover unreachable is separate from property FAIL", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("FAIL"))
                .CheckAsync(Request(mode: "cover", property: CoverProperty), CancellationToken.None);
            Expect(got, ExternalFormalOutcome.CoverUnreached);
        });
        await Test("cover PASS missing witness rejected", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS", witness: false))
                .CheckAsync(Request(mode: "cover", property: CoverProperty), CancellationToken.None);
            Expect(got, ExternalFormalOutcome.MissingWitness);
        });
        await Test("UNKNOWN never promotes", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("UNKNOWN"))
                .CheckAsync(Request(mode: "prove"), CancellationToken.None);
            Expect(got, ExternalFormalOutcome.Unknown);
        });
        await Test("TIMEOUT by status is explicit", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("TIMEOUT"))
                .CheckAsync(Request(), CancellationToken.None);
            Expect(got, ExternalFormalOutcome.Timeout);
        });
        await Test("runner timeout overrides forged PASS", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS", timedOut: true))
                .CheckAsync(Request(), CancellationToken.None);
            Expect(got, ExternalFormalOutcome.Timeout);
        });
        await Test("SBY command ERROR has its own status", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("ERROR"))
                .CheckAsync(Request(), CancellationToken.None);
            Expect(got, ExternalFormalOutcome.ToolError);
        });
        await Test("no assert/cover in property source fails closed", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(Request(property: "// no formal property\n"), CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0505" &&
                got.Outcome != ExternalFormalOutcome.RawPass, "Missing property not blocked.");
        });
        await Test("comment-only assertion is not a real property", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(Request(property: "// fake assert(a == b);\nmodule placeholder; endmodule\n"),
                    CancellationToken.None);
            Expect(got, ExternalFormalOutcome.MissingProperty);
        });
        await Test("missing asserted property in multi-ID inventory", async () =>
        {
            var request = Request();
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(request with
                {
                    Sby = request.Sby! with { PropertyIds = ["P_ADD", "P_SECOND"] }
                }, CancellationToken.None);
            Expect(got, ExternalFormalOutcome.MissingProperty);
        });
        await Test("incomplete property inventory refuses even PASS", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS", properties: []))
                .CheckAsync(Request(), CancellationToken.None);
            Expect(got, ExternalFormalOutcome.IncompleteCoverage);
        });
        await Test("unexpected additional property also refuses PASS", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner(
                    "PASS", properties: ["P_ADD", "P_EXTRA"]))
                .CheckAsync(Request(), CancellationToken.None);
            Expect(got, ExternalFormalOutcome.IncompleteCoverage);
        });
        await Test("stale assumption hash", async () =>
        {
            var request = Request() with { AssumptionsDigest = new string('0', 64) };
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(request, CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0506" &&
                got.Outcome != ExternalFormalOutcome.RawPass, "Stale assumption accepted.");
        });
        await Test("modified RTL with original digest", async () =>
        {
            var request = Request() with
            {
                Sby = Request().Sby! with { RtlSource = WrongRtl }
            };
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(request, CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0506", "Mutated RTL was not detected.");
        });
        await Test("bad engine and unsupported mode", async () =>
        {
            var request = Request();
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(request with { Sby = request.Sby! with { Engine = "shell" } },
                    CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0504", "Invalid engine accepted.");
            got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(request with { ProofMode = "live" }, CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0501", "Unsupported mode accepted.");
        });
        await Test("missing/duplicate tool pin", async () =>
        {
            var request = Request();
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(request with { Sby = request.Sby! with
                {
                    ToolPins = request.Sby.ToolPins.Skip(1).ToArray()
                } }, CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0507", "Incomplete pins accepted.");
        });
        await Test("shell-unsafe executable path refused before job construction", async () =>
        {
            var request = Request();
            var pins = request.Sby!.ToolPins.Select(p => p.ToolId == "yosys"
                ? p with { AbsolutePath = "/opt/cw-reviewed/yosys;touch_marker" }
                : p).ToArray();
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(request with { Sby = request.Sby with { ToolPins = pins } },
                    CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0507",
                "Executable path containing a shell separator was not refused.");
        });
        await Test("altered child pin or invocation is refused", async () =>
        {
            var got = await new SbyFormalProofProvider(
                    new FixtureRunner("PASS", changedPin: true))
                .CheckAsync(Request(), CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0513", "Changed pin accepted.");
        });
        await Test("log/status mismatch not PASS", async () =>
        {
            var got = await new SbyFormalProofProvider(
                    new FixtureRunner("PASS", contradictoryLog: true))
                .CheckAsync(Request(), CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0516", "Forged status/log accepted.");
        });
        await Test("upstream SBY status includes exit code and duration", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(Request(), CancellationToken.None);
            Expect(got, ExternalFormalOutcome.RawPass);
            Need(got.ExitCode == 0, "Explicit expect PASS must have SBY rc=0.");
        });
        await Test("bare status token is not an SBY status file", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS", bareStatus: true))
                .CheckAsync(Request(), CancellationToken.None);
            Need(got.Outcome == ExternalFormalOutcome.Blocked && got.DiagnosticCode == "HWE0516",
                "Old fake-only status format was accepted.");
        });
        await Test("trailing status injection not accepted", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS", extraStatus: true))
                .CheckAsync(Request(), CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0516", "Status injection accepted.");
        });
        await Test("PASS when expect was overridden cannot be accepted", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS", unexpectedPassExit: true))
                .CheckAsync(Request(), CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0516", "Expected-result override accepted.");
        });
        await Test("SBY CANCELLED cannot be counted as a property verdict", async () =>
        {
            var got = await new SbyFormalProofProvider(new FixtureRunner("CANCELLED"))
                .CheckAsync(Request(), CancellationToken.None);
            Need(got.Outcome == ExternalFormalOutcome.Blocked && got.DiagnosticCode == "HWE0511",
                "SBY cancellation promoted.");
        });
        await Test("unsupported clock/reset semantics are blocked", async () =>
        {
            var request = Request();
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(request with { Sby = request.Sby! with { Clock = "clk", Reset = "rst" } },
                    CancellationToken.None);
            Need(got.Outcome == ExternalFormalOutcome.Blocked && got.DiagnosticCode == "HWE0524",
                "Unmodeled temporal assumptions were accepted.");
        });
        await Test("abc pdr requires explicitly pinned ABC child executable", async () =>
        {
            var request = Request(mode: "prove");
            var basePins = request.Sby!.ToolPins.Where(p => p.ToolId is "sby" or "yosys").ToArray();
            var missing = request with { Sby = request.Sby with
            {
                Engine = "abc", Solver = "pdr", ToolPins = basePins
            } };
            var blocked = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(missing, CancellationToken.None);
            Need(blocked.DiagnosticCode == "HWE0507", "Unpinned ABC child accepted.");
            var pdr = missing with { Sby = missing.Sby! with
            {
                ToolPins = basePins.Append(new SbyExecutablePin("abc",
                    "/opt/cw-reviewed/yosys-abc", new string('e', 64),
                    "FIXTURE-NOT-A-REAL-PIN")).ToArray()
            } };
            var job = SbyFormalProofProvider.Prepare(pdr);
            Need(job.ToolPins.Any(p => p.ToolId == "abc") &&
                job.Configuration.Contains("abc pdr\n") &&
                job.Arguments.SequenceEqual(new[] { "-d", "cw-ext05",
                    "--yosys", "/opt/cw-reviewed/yosys", "--abc",
                    "/opt/cw-reviewed/yosys-abc", "job.sby" }),
                "ABC child path was not bound to explicit SBY argv.");
        });
        await Test("request property IDs mutated during approved run cannot alter scope", async () =>
        {
            var request = Request();
            var ids = new List<string> { "P_ADD" };
            request = request with { Sby = request.Sby! with { PropertyIds = ids } };
            var got = await new SbyFormalProofProvider(new MutationRunner(() => ids[0] = "P_CHANGED"))
                .CheckAsync(request, CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0513" &&
                got.Outcome != ExternalFormalOutcome.RawPass, "Mutable inventory was accepted.");
        });
        await Test("public Interpret refuses a modified prepared script", async () =>
        {
            var request = Request();
            var job = SbyFormalProofProvider.Prepare(request);
            var raw = await new FixtureRunner("PASS").RunAsync(job, CancellationToken.None);
            var got = SbyFormalProofProvider.Interpret(request,
                job with { Configuration = "[options]\\nmode cover\\n" }, raw);
            Need(got.DiagnosticCode == "HWE0513", "Replaced SBY script accepted.");
        });
        await Test("ladder review scope distinguishes changed RTL source", async () =>
        {
            var provider = new SbyFormalProofProvider(new FixtureRunner("PASS"));
            var a = await provider.CheckAsync(Request(), CancellationToken.None);
            var b = await provider.CheckAsync(Request(rtl: WrongRtl), CancellationToken.None);
            Expect(a, ExternalFormalOutcome.RawPass);
            Expect(b, ExternalFormalOutcome.RawPass);
            var first = SbyLadderReview.Describe(a, new string('e', 64), new string('f', 64));
            var second = SbyLadderReview.Describe(b, new string('e', 64), new string('f', 64));
            Need(first.Submission.VerificationScopeId != second.Submission.VerificationScopeId,
                "Proof scope must commit to tested RTL.");
        });
        await Test("truncated output not PASS", async () =>
        {
            var got = await new SbyFormalProofProvider(
                    new FixtureRunner("PASS", truncated: true))
                .CheckAsync(Request(), CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0514", "Truncated output accepted.");
        });
        await Test("no native runner fails closed", async () =>
        {
            var got = await new SbyFormalProofProvider(null)
                .CheckAsync(Request(), CancellationToken.None);
            Need(got.DiagnosticCode == "HWE0509", "No runner reported success.");
        });
        await Test("cancelled runner fails closed", async () =>
        {
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var got = await new SbyFormalProofProvider(new FixtureRunner("PASS"))
                .CheckAsync(Request(), cts.Token);
            Need(got.DiagnosticCode == "HWE0511", "Cancelled run was accepted.");
        });

        Console.WriteLine("EXT05 unit: PASS=" + _passes + " FAIL=" + _failures +
            "; native SBY/Yosys/Z3/Bitwuzla: NOT RUN");
        return _failures == 0 ? 0 : 1;
    }

    private static ExternalFormalRequest Request(string mode = "bmc",
        string rtl = GoodRtl, string property = AssertProperty)
    {
        SbyExecutablePin[] pins =
        [
            new("sby", "/opt/cw-reviewed/sby", new string('a', 64), "FIXTURE-NOT-A-REAL-PIN"),
            new("yosys", "/opt/cw-reviewed/yosys", new string('b', 64), "FIXTURE-NOT-A-REAL-PIN"),
            new("yosys-smtbmc", "/opt/cw-reviewed/yosys-smtbmc", new string('d', 64), "FIXTURE-NOT-A-REAL-PIN"),
            new("z3", "/opt/cw-reviewed/z3", new string('c', 64), "FIXTURE-NOT-A-REAL-PIN")
        ];
        return new ExternalFormalRequest(SbyFormalProofProvider.Sha(rtl),
            SbyFormalProofProvider.Sha(property),
            SbyFormalProofProvider.Sha(Assumptions), new string('d', 64), mode)
        {
            Sby = new SbyFormalMaterial("cw_ext05_harness", "none", "none", 8,
                "smtbmc", "z3", rtl, property, Assumptions, ["P_ADD"], pins)
        };
    }

    private static void Expect(ExternalFormalObservation got, ExternalFormalOutcome expected)
    {
        if (got.Outcome != expected || got.IndependentlyQualified)
            throw new Exception("Expected " + expected + ", received " + got.Outcome +
                "/" + got.DiagnosticCode + " (" + got.Reason + ")");
    }

    private static void Need(bool check, string message)
    {
        if (!check) throw new Exception(message);
    }

    private static async Task Test(string title, Func<Task> run)
    {
        try
        {
            await run();
            _passes++;
            Console.WriteLine("PASS: " + title);
        }
        catch (Exception e)
        {
            _failures++;
            Console.Error.WriteLine("FAIL: " + title + ": " + e);
        }
    }

    private sealed class MutationRunner(Action onRun) : ISbyApprovedRunner
    {
        public Task<SbyCapturedRun> RunAsync(SbyPreparedJob job,
            CancellationToken cancellationToken)
        {
            onRun();
            return new FixtureRunner("PASS", properties: ["P_CHANGED"])
                .RunAsync(job, cancellationToken);
        }
    }

    private sealed class FixtureRunner(
        string verdict, bool witness = true, bool timedOut = false,
        bool changedPin = false, bool contradictoryLog = false,
        bool truncated = false, IReadOnlyList<string>? properties = null,
        bool bareStatus = false, bool extraStatus = false,
        bool unexpectedPassExit = false)
        : ISbyApprovedRunner
    {
        public Task<SbyCapturedRun> RunAsync(SbyPreparedJob job,
            CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var rc = verdict switch
            {
                "PASS" => unexpectedPassExit ? 1 : 0, "FAIL" => 2, "UNKNOWN" => 4,
                "TIMEOUT" => 8, "ERROR" => 16, "CANCELLED" => 32, _ => 16
            };
            var logVerdict = contradictoryLog ? "FAIL" : verdict;
            var paths = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["cw-ext05/status"] = bareStatus ? verdict + "\n" :
                    verdict + " " + rc + " 0\n" + (extraStatus ? "INJECTED\n" : ""),
                ["cw-ext05/logfile.txt"] = "SBY [cw-ext05] DONE (" +
                    logVerdict + ", rc=" + rc + ")\n"
            };
            if (witness && (verdict == "FAIL" || verdict == "PASS"))
                paths[verdict == "PASS" && job.Configuration.Contains("mode cover\n")
                    ? "cw-ext05/engine_0/trace0.vcd"
                    : "cw-ext05/engine_0/trace.vcd"] = Witness;
            var pins = changedPin ?
                job.ToolPins.Select(p => p.ToolId == "yosys" ?
                    p with { Sha256 = new string('9', 64) } : p).ToArray()
                : job.ToolPins;
            return Task.FromResult(new SbyCapturedRun(rc, "synthetic fixture only", "",
                timedOut, truncated, paths, properties ?? ["P_ADD"],
                job.InvocationDigest, pins));
        }
    }
}
