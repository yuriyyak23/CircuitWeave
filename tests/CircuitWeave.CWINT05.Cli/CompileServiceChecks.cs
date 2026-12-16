using CircuitWeave.Cli;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using CircuitWeave.Verification.Scheduling;

internal static class CompileServiceChecks
{
    internal static void Run()
    {
        var input = new CSharpHlsCompileInput("", "", "", new Dictionary<string, string>());
        try
        {
            CSharpHlsCompileService.CompileAsync(input, new CancellationToken(true)).GetAwaiter().GetResult();
            throw new InvalidOperationException("Cancelled input reached request admission.");
        }
        catch (OperationCanceledException) { }

        CheckPublicationIndex();

        var plan = Plan(0, 3);
        if (plan.LatencyCycles != 3 || plan.Outputs.Length != 2 || plan.Registers.Length != 6)
            throw new InvalidOperationException("Early and late results must share the third commit edge.");
        foreach (var output in plan.Outputs)
        {
            string signal = output.Value;
            for (int boundary = 2; boundary >= 0; boundary--)
            {
                var stage = plan.Registers.Single(r => r.Register.Id == signal);
                string expectedReset = output.OutputPort == "slow" && boundary == 2 ? "1" : "0";
                if (stage.Boundary != boundary || stage.Register.Reset?.Value != expectedReset ||
                    stage.Register.Enable != "en")
                    throw new InvalidOperationException("Incorrect forwarding boundary, reset or enable.");
                signal = stage.Register.NextValue;
            }
            if (signal != output.OutputPort + "_value")
                throw new InvalidOperationException("Cross-wired scheduled result.");
        }
        if (Plan(0, 0).LatencyCycles != 1 || Plan(1, 63).LatencyCycles != 64)
            throw new InvalidOperationException("Pipeline commit boundary mismatch.");
        try
        {
            Plan(1, 64);
            throw new InvalidOperationException("A 65-stage pipeline was admitted.");
        }
        catch (InvalidDataException) { }
    }

    private static void CheckPublicationIndex()
    {
        const string designId = "selected-design";
        var type = new HwBitVectorType(1);
        var module = new HwModule("probe", "probe",
            [new("x", HwPortDirection.Input, type), new("y", HwPortDirection.Output, type)],
            [new HwOutputDriveNode("drive", "y", "x")], []);
        var design = new HwDesign("hwir/v0.1", "probe", [module],
            new("11.0.101", "15", "hwp-scalar-v1", "circt-cli"), []);
        var codec = new CanonicalHwirSerializer();
        var hwir = codec.Serialize(new HwValidatedDesign(design, codec.ComputeSha256(design), []));
        string hwirPin = CSharpHlsDesignIndexCodecV1.Sha256(hwir);
        string companion = new('b', 64);
        string snapshot = new('c', 64);
        string request = new('d', 64);
        var index = new CSharpHlsDesignIndexV1(CSharpHlsDesignIndexCodecV1.Schema, snapshot, companion, "root",
            [new("root", "CandidateHwirPublished", "CWHLS0000", "Candidate", null, null, null, null, null,
                module.Name, designId, hwirPin, hwirPin, hwirPin, Diagnostics: [])]);
        var workspace = Directory.CreateTempSubdirectory("cw-result-index-");
        try
        {
            StudioPublicationReceipt Publish(CSharpHlsDesignIndexV1 candidate)
            {
                byte[] bytes = CSharpHlsDesignIndexCodecV1.Serialize(candidate);
                var publication = new StudioCompilerPublicationRequest("probe", "Probe", "build", new(design, hwirPin, []),
                    new("probe", "generic", "circt-cli"),
                    [new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Candidate")],
                    Supplements:
                    [
                        new(designId, StudioArtifactKind.HardwareIr, "selected.hwir.json", hwir, hwirPin),
                        new("csharp-hls-design-index", StudioArtifactKind.CandidateRunProvenance,
                            "index.json", bytes, CSharpHlsDesignIndexCodecV1.Sha256(bytes))
                    ], SourceDigest: snapshot);
                return CSharpHlsPublicationService.PublishAsync(publication, workspace.FullName, request, companion,
                    designId, hwirPin, static result => result.Publication).GetAwaiter().GetResult();
            }

            var receipt = Publish(index);
            var prior = File.ReadAllBytes(receipt.StableManifestPath);
            void Reject(CSharpHlsDesignIndexV1 invalid)
            {
                try
                {
                    Publish(invalid);
                    throw new InvalidOperationException("Inconsistent design index was published.");
                }
                catch (InvalidDataException ex) when (ex.Message.Contains("design index disagree", StringComparison.Ordinal) ||
                                                      ex.Message.Contains("unbound design or RTL", StringComparison.Ordinal))
                {
                    if (!prior.AsSpan().SequenceEqual(File.ReadAllBytes(receipt.StableManifestPath)))
                        throw new InvalidOperationException("A refused candidate changed the current manifest.");
                }
            }

            Reject(index with { CompanionSha256 = request });
            Reject(index with { Roots = [index.Roots[0] with
            {
                RtlStatus = "CandidateOnly", RtlArtifactId = designId, RtlArtifactSha256 = hwirPin
            }] });
            Reject(index with { Roots = [index.Roots[0], index.Roots[0] with
            {
                RootId = "other", DesignArtifactSha256 = request, CanonicalHwirSha256 = request
            }] });
        }
        finally
        {
            workspace.Delete(recursive: true);
        }
    }

    private static ScheduledDatapathV1 Plan(int start, int latency)
    {
        var type = new HwBitVectorType(1);
        var module = new HwModule("joint", "joint",
            [new("x", HwPortDirection.Input, type), new("fast", HwPortDirection.Output, type),
             new("slow", HwPortDirection.Output, type)],
            [new HwOperationNode("fast_value", "not", ["x"], type),
             new HwOperationNode("slow_value", "not", ["x"], type),
             new HwOutputDriveNode("d0", "fast", "fast_value"),
             new HwOutputDriveNode("d1", "slow", "slow_value")], []);
        var projection = new BehavioralScheduleProjectionV1("joint", "symbol", "body", ["x"],
            [new("a", "not", "fast_value", ["x"]), new("b", "not", "slow_value", ["x"])],
            "fast_value") { BehavioralDigest = "joint", ReturnValueIds = ["fast_value", "slow_value"] };
        var problem = new ScheduleProblemInput("clk", 100, null,
            [new("a", 0, 10, true, "alu", 1), new("b", latency, 10, true, "alu", 1)],
            [], [new("alu", 2, 1)]);
        var certificate = new ScheduleCertificate(problem.ComputeDigest(),
            [new("a", 0, "alu", 0), new("b", start, "alu", 1)]);
        return ScheduledDatapathV1.Build(module, projection, problem, certificate,
            new("joint", "clk", HwClockEdge.Rising,
                new("rst", HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "0"), "en", null),
            new(StringComparer.Ordinal), default, new Dictionary<string, string> { ["fast"] = "0", ["slow"] = "1" });
    }
}
