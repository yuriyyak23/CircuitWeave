using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification;
using CircuitWeave.Verification.Formal;

internal static class Program
{
    private static int _passed;
    private static int _failed;
    private static readonly HwSourceOrigin Origin = new(
        "https://example.invalid/fixture", new string('a', 40),
        "fixtures/Add.cs", "P07.Fixture", "Fixture", "Add",
        new string('b', 64), HwSourceRole.Primary);

    public static async Task<int> Main(string[] args)
    {
        var unitOnly = args.Contains("--unit", StringComparer.Ordinal);
        var persist = Environment.GetEnvironmentVariable("CW_P07_EVIDENCE_DIR");
        var root = string.IsNullOrWhiteSpace(persist)
            ? Path.Combine(Path.GetTempPath(), "cw-p07-" + Guid.NewGuid().ToString("N"))
            : Path.GetFullPath(persist);
        Directory.CreateDirectory(root);
        try
        {
            await LocalRefusalCases(root);
            if (!unitOnly)
            {
                var exe = Environment.GetEnvironmentVariable("CW_P07_YOSYS_PATH");
                var hash = Environment.GetEnvironmentVariable("CW_P07_YOSYS_SHA256");
                var version = Environment.GetEnvironmentVariable("CW_P07_YOSYS_VERSION");
                if (string.IsNullOrWhiteSpace(exe) || string.IsNullOrWhiteSpace(hash) ||
                    string.IsNullOrWhiteSpace(version))
                {
                    Console.Error.WriteLine("BLOCKED HWF0707: No externally approved Yosys executable/version/SHA-256 registration.");
                    return 42;
                }
                var pin = new FormalToolPin("yosys", exe, hash, version);
                var tools = new FixedFormalToolRegistry(pin);
                await ActualProofCases(root, tools, pin);
            }
            Console.WriteLine($"P07 PASS={_passed} FAIL={_failed} (unitOnly={unitOnly})");
            return _failed == 0 ? 0 : 1;
        }
        finally
        {
            if (string.IsNullOrWhiteSpace(persist))
            {
                try { Directory.Delete(root, recursive: true); }
                catch (IOException) { /* Evidence remains if cleanup could not complete. */ }
            }
        }
    }

    private static async Task LocalRefusalCases(string root)
    {
        var fixture = MakeFixture(root, "missing-pin", 8, Add(8), false);
        await Test("unregistered tool fails closed", async () =>
        {
            var proof = await Verify(fixture, new FixedFormalToolRegistry(
                new FormalToolPin("not-yosys", "/missing/tool", new string('0', 64), "none")));
            Expect(proof, VerificationDisposition.Blocked, "HWF0707");
        });
        await Test("missing solver fails closed", async () =>
        {
            var proof = await Verify(MakeFixture(root, "missing-exe", 8, Add(8), false),
                new FixedFormalToolRegistry(new FormalToolPin("yosys",
                    "/nonexistent/p07-solver", new string('0', 64), "none")));
            Expect(proof, VerificationDisposition.Blocked, "HWF0707");
        });
        await Test("unsupported X in HWIR", async () =>
        {
            var f = MakeFixture(root, "4state", 8, Add(8), false);
            var m = f.Design.Design.Modules.Single();
            var ports = m.Ports.Select(p => p with
            {
                Type = new HwBitVectorType(8, HwSignedness.Unsigned, FourState: true)
            }).ToArray();
            var modified = new HwValidatedDesign(f.Design.Design with
            {
                Modules = [m with { Ports = ports, Contract = m.Contract! with { Ports = ports } }]
            }, f.Design.CanonicalDigest, []);
            var proof = await new BoundedCombinationalFormalVerifier(
                new FixedFormalToolRegistry(new FormalToolPin("yosys", "/missing",
                    new string('0', 64), "none")))
                .VerifyAsync(modified, f.Directory, f.PropertySet);
            Expect(proof, VerificationDisposition.Blocked, "HWF0701");
        });
        await Test("missing RTL provenance", async () =>
        {
            var f = MakeFixture(root, "stale", 8, Add(8), false);
            File.AppendAllText(Path.Combine(f.Directory, "candidate.sv"), "// mutated\n");
            var proof = await Verify(f, new FixedFormalToolRegistry(new FormalToolPin(
                "yosys", "/missing", new string('0', 64), "none")));
            Expect(proof, VerificationDisposition.Blocked, "HWF0703");
        });
        await Test("missing property set", async () =>
        {
            var proof = await new BoundedCombinationalFormalVerifier(
                new FixedFormalToolRegistry(new FormalToolPin("yosys", "/missing",
                    new string('0', 64), "none"))).VerifyAsync(
                fixture.Design, fixture.Directory, "{}");
            Expect(proof, VerificationDisposition.Blocked, "HWF0700");
        });
        await Test("malformed property JSON has stable HWF0700 refusal", async () =>
        {
            var f = MakeFixture(root, "malformed-json", 8, Add(8), false);
            var result = await new BoundedCombinationalFormalVerifier(null!)
                .VerifyAsync(f.Design, f.Directory, "{not valid json");
            Expect(result, VerificationDisposition.Blocked, "HWF0700");
        });
        await Test("duplicate JSON key is rejected rather than last-one-wins", async () =>
        {
            var f = MakeFixture(root, "duplicate-json", 8, Add(8), false);
            var duplicate = "{" + JsonSerializer.Serialize("SchemaVersion") + ":" + JsonSerializer.Serialize("cw-p07/formal-v1") + "," + f.PropertySet[1..];
            var result = await new BoundedCombinationalFormalVerifier(null!)
                .VerifyAsync(f.Design, f.Directory, duplicate);
            Expect(result, VerificationDisposition.Blocked, "HWF0700");
        });
        await Test("unknown JSON key is rejected", async () =>
        {
            var f = MakeFixture(root, "unknown-json", 8, Add(8), false);
            var unknown = "{" + JsonSerializer.Serialize("Unexpected") + ":true," + f.PropertySet[1..];
            var result = await new BoundedCombinationalFormalVerifier(null!)
                .VerifyAsync(f.Design, f.Directory, unknown);
            Expect(result, VerificationDisposition.Blocked, "HWF0700");
        });
        await Test("incomplete output property coverage rejected", async () =>
        {
            var f = MakeFixture(root, "partial-outputs", 8, Add(8), false);
            var properties = JsonSerializer.Deserialize<BoundedFormalPropertySet>(
                f.PropertySet)! with { OutputPorts = ["not-the-output"] };
            var result = await new BoundedCombinationalFormalVerifier(null!)
                .VerifyAsync(f.Design, f.Directory, JsonSerializer.Serialize(properties));
            Expect(result, VerificationDisposition.Blocked, "HWF0704");
        });
        await Test("malformed solver pin blocked with HWF0707", async () =>
        {
            var f = MakeFixture(root, "malformed-pin", 8, Add(8), false);
            var result = await Verify(f, new FixedFormalToolRegistry(new FormalToolPin(
                "yosys", "/missing/tool", null!, "reviewed-version")));
            Expect(result, VerificationDisposition.Blocked, "HWF0707");
        });
        await Test("null solver registry blocked", async () =>
        {
            var f = MakeFixture(root, "null-registry", 8, Add(8), false);
            var result = await Verify(f, null!);
            Expect(result, VerificationDisposition.Blocked, "HWF0707");
        });
        await Test("mutated source snapshot rejected", async () =>
        {
            var f = MakeFixture(root, "source-mutation", 8, Add(8), false);
            File.AppendAllText(Path.Combine(f.Directory, "source.snapshot"), "tamper");
            var result = await Verify(f, null!);
            Expect(result, VerificationDisposition.Blocked, "HWF0703");
        });
        await Test("sequential RTL is explicitly refused", async () =>
        {
            var seq = "module adder8(input wire [7:0] a,b, output reg [7:0] y);" +
                "always @(posedge a[0]) y <= a+b; endmodule\n";
            var f = MakeFixture(root, "sequential", 8, seq, false);
            var proof = await Verify(f, new FixedFormalToolRegistry(new FormalToolPin(
                "yosys", "/missing", new string('0', 64), "none")));
            Expect(proof, VerificationDisposition.Blocked, "HWF0705");
        });
        await Test("unknown four-state RTL literal refused", async () =>
        {
            var f = MakeFixture(root, "rtl-x", 8,
                "module adder8(input wire [7:0] a,b, output wire [7:0] y); assign y = 8'bxxxxxxxx; endmodule\n",
                false);
            var proof = await Verify(f, new FixedFormalToolRegistry(new FormalToolPin(
                "yosys", "/missing", new string('0', 64), "none")));
            Expect(proof, VerificationDisposition.Blocked, "HWF0705");
        });
    }

    private static async Task ActualProofCases(string root, IFormalToolRegistry registry,
        FormalToolPin pin)
    {
        await Test("8-bit exhaustive add UNSAT", async () =>
        {
            var f = MakeFixture(root, "add8", 8, Add(8), false);
            var result = await Verify(f, registry);
            Expect(result, VerificationDisposition.Passed, null);
            CheckArtifacts(f, result, witness: false);
            if (result.TargetDigest != Hash(Path.Combine(f.Directory, "target.snapshot")) ||
                result.ToolBinarySha256 != pin.Sha256 ||
                result.ToolVersion != pin.ExactVersion ||
                result.InputSha256 != Convert.ToHexString(
                    SHA256.HashData(Encoding.UTF8.GetBytes(f.PropertySet))).ToLowerInvariant() ||
                result.OutputSha256 != Hash(Path.Combine(ProofDirectory(f, result),
                    "yosys.proof.log")) ||
                result.DiagnosticCode is not null)
                throw new Exception("Solver/target/property/output provenance not populated.");
            var repeat = await Verify(f, registry);
            Expect(repeat, VerificationDisposition.Blocked, "HWF0712");
            CheckArtifacts(f, result, witness: false);
        });
        await Test("32-bit exhaustive add UNSAT", async () =>
        {
            var f = MakeFixture(root, "add32", 32, Add(32), false);
            var result = await Verify(f, registry);
            Expect(result, VerificationDisposition.Passed, null);
            CheckArtifacts(f, result, witness: false);
        });
        await Test("8-bit subtraction mutation SAT with witness", async () =>
        {
            var f = MakeFixture(root, "sub8", 8, Add(8).Replace("a + b", "a - b"), false);
            var result = await Verify(f, registry);
            Expect(result, VerificationDisposition.Failed, "HWF0714");
            CheckArtifacts(f, result, witness: true);
        });
        await Test("8-bit sign-bit mutation SAT with witness", async () =>
        {
            var f = MakeFixture(root, "sign8", 8,
                "module adder8(input wire [7:0] a,b, output wire [7:0] y);" +
                "wire [7:0] s; assign s = a + b; assign y = {~s[7], s[6:0]}; endmodule\n",
                false);
            var result = await Verify(f, registry);
            Expect(result, VerificationDisposition.Failed, "HWF0714");
            CheckArtifacts(f, result, witness: true);
        });
        await Test("solver hash mismatch is BLOCKED, never PASSED", async () =>
        {
            var f = MakeFixture(root, "wrong-sha", 8, Add(8), false);
            var result = await Verify(f, new FixedFormalToolRegistry(pin with
            {
                Sha256 = pin.Sha256[0] == 'a' ? "b" + pin.Sha256[1..] :
                    "a" + pin.Sha256[1..]
            }));
            Expect(result, VerificationDisposition.Blocked, "HWF0708");
        });
        await Test("solver version mismatch is BLOCKED, never PASSED", async () =>
        {
            var f = MakeFixture(root, "wrong-version", 8, Add(8), false);
            var result = await Verify(f, new FixedFormalToolRegistry(pin with
            {
                ExactVersion = pin.ExactVersion + " unexpected-version"
            }));
            Expect(result, VerificationDisposition.Blocked, "HWF0708");
        });
        await Test("zero timeout is BLOCKED, never PASSED", async () =>
        {
            var f = MakeFixture(root, "timeout", 8, Add(8), false);
            var result = await new BoundedCombinationalFormalVerifier(registry, TimeSpan.Zero)
                .VerifyAsync(f.Design, f.Directory, f.PropertySet);
            Expect(result, VerificationDisposition.Blocked, "HWF0709");
        });
        await Test("already-cancelled request is BLOCKED", async () =>
        {
            var f = MakeFixture(root, "cancel", 8, Add(8), false);
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var result = await new BoundedCombinationalFormalVerifier(registry)
                .VerifyAsync(f.Design, f.Directory, f.PropertySet, cts.Token);
            Expect(result, VerificationDisposition.Blocked, "HWF0711");
        });
        await Test("deterministic replay: independent workspaces, same identity/reference", async () =>
        {
            var a = MakeFixture(root, "replay-a", 8, Add(8), false);
            var b = MakeFixture(root, "replay-b", 8, Add(8), false);
            var ra = await Verify(a, registry);
            var rb = await Verify(b, registry);
            Expect(ra, VerificationDisposition.Passed, null);
            Expect(rb, VerificationDisposition.Passed, null);
            if (ra.EvidenceId != rb.EvidenceId || ra.SourceDigest != rb.SourceDigest ||
                ra.HwirDigest != rb.HwirDigest || ra.RtlDigest != rb.RtlDigest ||
                ra.ToolchainDigest != rb.ToolchainDigest ||
                Hash(Path.Combine(ProofDirectory(a, ra), "reference.sv")) !=
                Hash(Path.Combine(ProofDirectory(b, rb), "reference.sv")))
                throw new Exception("Replay changed proof inputs, reference or evidence ID.");
        });
    }

    private static async Task Test(string title, Func<Task> action)
    {
        try
        {
            await action();
            _passed++;
            Console.WriteLine("PASS " + title);
        }
        catch (Exception e)
        {
            _failed++;
            Console.Error.WriteLine("FAIL " + title + ": " + e);
        }
    }

    private static void Expect(VerificationEvidence proof, VerificationDisposition expected,
        string? diagnostic)
    {
        if (proof.Disposition != expected || proof.Stage != VerificationStage.BoundedFormal ||
            (diagnostic is not null && proof.DiagnosticCode != diagnostic) ||
            (diagnostic is not null && proof.FailureReason?.StartsWith(
                diagnostic + ":", StringComparison.Ordinal) != true) ||
            (diagnostic is null && proof.FailureReason is not null))
            throw new Exception($"Expected {expected}/{diagnostic}; actual {proof.Disposition}/{proof.FailureReason}");
        Console.WriteLine($"  {proof.Disposition}: evidence={proof.EvidenceId} hwir={proof.HwirDigest} artifact={proof.ArtifactDigest}");
    }

    private static void CheckArtifacts(Fixture f, VerificationEvidence proof, bool witness)
    {
        var directory = ProofDirectory(f, proof);
        if (string.IsNullOrWhiteSpace(proof.ArtifactDigest) ||
            Hash(Path.Combine(directory, "evidence.json")) != proof.ArtifactDigest ||
            !File.Exists(Path.Combine(directory, "candidate.json")) ||
            !File.Exists(Path.Combine(directory, "yosys.proof.log")) ||
            !File.Exists(Path.Combine(directory, "reference.sv")))
            throw new Exception("Immutable proof artifacts/manifest not persisted correctly.");
        using var evidence = JsonDocument.Parse(File.ReadAllBytes(
            Path.Combine(directory, "evidence.json")));
        var listed = evidence.RootElement.GetProperty("artifacts").EnumerateArray().ToArray();
        if (listed.Length < 7 || listed.Select(e => e.GetProperty("file").GetString())
                .Distinct(StringComparer.Ordinal).Count() != listed.Length)
            throw new Exception("Artifact ledger has missing or duplicate paths.");
        foreach (var item in listed)
        {
            var file = item.GetProperty("file").GetString()!;
            if (Path.GetFileName(file) != file ||
                Hash(Path.Combine(directory, file)) !=
                item.GetProperty("sha256").GetString())
                throw new Exception("Proof artifact mutated or not covered by ledger SHA-256.");
        }
        if (witness && (!File.Exists(Path.Combine(directory, "counterexample.vcd")) ||
            new FileInfo(Path.Combine(directory, "counterexample.vcd")).Length <= 16))
            throw new Exception("Missing real SAT counterexample VCD.");
    }

    private static string ProofDirectory(Fixture f, VerificationEvidence proof) =>
        Path.Combine(f.Directory, "cw-p07-artifacts", proof.EvidenceId);

    private static Task<VerificationEvidence> Verify(Fixture f, IFormalToolRegistry registry) =>
        new BoundedCombinationalFormalVerifier(registry).VerifyAsync(
            f.Design, f.Directory, f.PropertySet);

    private static Fixture MakeFixture(string root, string id, int width,
        string rtl, bool signed)
    {
        var dir = Path.Combine(root, id);
        Directory.CreateDirectory(dir);
        var ty = new HwBitVectorType(width, signed ? HwSignedness.Signed : HwSignedness.Unsigned);
        HwPortContract[] ports =
        [
            new("a", HwPortDirection.Input, ty),
            new("b", HwPortDirection.Input, ty),
            new("y", HwPortDirection.Output, ty)
        ];
        HwNode[] nodes =
        [
            new HwOperationNode("sum", "add", ["a", "b"], ty,
                HwOverflowMode.Wrap, HwFaultSemantics.None, Origin),
            new HwOutputDriveNode("out", "y", "sum", Origin)
        ];
        var name = "adder" + width;
        var contract = new HwHardwareContract("fixture.add.wrap", HwModuleKind.Combinational,
            ports, new HwTimingContract(0, 1));
        var module = new HwModule(name, name, ports, nodes, [], contract, Origin);
        var design = new HwDesign("hwir/v0.1", module.Id, [module],
            new HwToolchainIdentity("11.0.100-rc.2.26504.105", "15.0", "hwp-scalar-v1", "circt"), []);
        var validation = new ScalarCombinationalHardwareIrValidator().Validate(design);
        if (!validation.Accepted || validation.Validated is null)
            throw new Exception("Fixture HWIR was not admitted: " +
                string.Join(",", validation.Diagnostics.Select(d => d.Code)));
        File.WriteAllText(Path.Combine(dir, "candidate.sv"), rtl);
        File.WriteAllText(Path.Combine(dir, "source.snapshot"), "P07 independent demo source: Add(a,b)");
        File.WriteAllText(Path.Combine(dir, "target.snapshot"), "P07 generic demo target / no silicon qualification");
        var set = new BoundedFormalPropertySet("cw-p07/formal-v1",
            Hash(Path.Combine(dir, "source.snapshot")), Origin.IdentityDigest,
            validation.Validated.CanonicalDigest, Hash(Path.Combine(dir, "candidate.sv")),
            Hash(Path.Combine(dir, "target.snapshot")), ["y"]);
        return new Fixture(dir, validation.Validated, JsonSerializer.Serialize(set));
    }

    private static string Add(int width) =>
        $"module adder{width}(input wire [{width-1}:0] a,b, output wire [{width-1}:0] y); assign y = a + b; endmodule\n";

    private static string Hash(string path) =>
        Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))).ToLowerInvariant();

    private sealed record Fixture(string Directory, HwValidatedDesign Design, string PropertySet);
}
