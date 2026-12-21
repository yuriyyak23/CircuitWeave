using System.Text.Json;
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
        var cancelledResponse = CSharpHlsCompileService.CompileAsync(input, new CancellationToken(true)).GetAwaiter().GetResult();
        if (cancelledResponse.Outcome != CompilerOutcome.Cancelled)
            throw new InvalidOperationException("Cancelled input reached request admission.");

        bool invalidRequestCancelled = false;
        try
        {
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            _ = CSharpHlsRequestReaderV2.ReadForProduction("not-json"u8, "invalid", out _, cancelled.Token);
        }
        catch (OperationCanceledException) { invalidRequestCancelled = true; }
        if (!invalidRequestCancelled)
            throw new InvalidOperationException("Pre-cancelled production request parsing did not take precedence over malformed input.");
        CSharpHlsRequestResultV2 invalidRequest = CSharpHlsRequestReaderV2.ReadForProduction(
            "not-json"u8, "invalid", out _);
        if (invalidRequest.Status == "Ready")
            throw new InvalidOperationException("Uncancelled malformed production request was accepted.");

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
        RefusePlan(0);
        RefusePlan(1);
        AcceptCopyRoot();
        RefuseNonOperationRoot(false);
        RefuseNonOperationRoot(true);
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
            var requestFile = Path.Combine(workspace.FullName, "request.json");
            byte[] malformed = "{"u8.ToArray();
            File.WriteAllBytes(requestFile, malformed);
            var rejected = CSharpHlsCompileService.CompileAsync(new(requestFile,
                CSharpHlsDesignIndexCodecV1.Sha256(malformed), workspace.FullName,
                new Dictionary<string, string> { ["--result-format"] = "compilation-v1" }), default).GetAwaiter().GetResult();
            if (rejected.Outcome != CompilerOutcome.Refused || rejected.Payload is null || workspace.GetDirectories().Length != 0)
                throw new InvalidOperationException("Malformed async request reached publication.");

            StudioPublicationReceipt Publish(CSharpHlsDesignIndexV1 candidate,
                CancellationTokenSource? cancelBeforeCommit = null)
            {
                byte[] bytes = CSharpHlsDesignIndexCodecV1.Serialize(candidate);
                byte[] evidence = "{}"u8.ToArray();
                byte[] atomic = "{\"id\":1}"u8.ToArray();
                var publication = new StudioCompilerPublicationRequest("probe", "Probe",
                    cancelBeforeCommit is null ? "build" : "cancelled-build", new(design, hwirPin, []),
                    new("probe", "generic", "circt-cli"),
                    [new(CompilationStage.HardwareIrValidation, CompilationStageStatus.Completed, "Candidate")],
                    Supplements:
                    [
                        new(designId, StudioArtifactKind.HardwareIr, "selected.hwir.json", hwir, hwirPin),
                        new(CSharpHlsPublicationEvidenceCodecV3.ArtifactId, StudioArtifactKind.CandidateRunProvenance,
                            "evidence.json", evidence, CSharpHlsDesignIndexCodecV1.Sha256(evidence)),
                        new(CSharpHlsAtomicProducerReceiptCodecV5.ArtifactId, StudioArtifactKind.CandidateRunProvenance,
                            "atomic.json", atomic, CSharpHlsDesignIndexCodecV1.Sha256(atomic)),
                        new("csharp-hls-design-index", StudioArtifactKind.CandidateRunProvenance,
                            "index.json", bytes, CSharpHlsDesignIndexCodecV1.Sha256(bytes))
                    ], SourceDigest: snapshot);
                StudioPublicationReceipt? receipt = null;
                var published = CSharpHlsPublicationService.PublishAsync(publication, workspace.FullName, request, companion,
                    designId, hwirPin, new ScalarProfileResult("hwp-scalar-v1"), Guid.NewGuid(), result =>
                    {
                        receipt = result.Publication;
                        const string profile = "hwp-scalar-v1";
                        var input = new CSharpHlsRequestV2(CSharpHlsRequestReaderV2.Schema, profile, "Release",
                            new("ExplicitFilesOnly", "probe", "probe.cs", [], [], [], workspace.FullName),
                            new("Probe", "Identity", ["System.Boolean"], "System.Boolean"),
                            new("probe", "probe", 1, "unsigned"), new("probe", "generic"),
                            new("11.0.101", "15", "5.12.0.0"), new("probe", new string('a', 40)), new(companion, ""));
                        var payload = JsonSerializer.SerializeToElement(new { manifestSha256 = result.Publication.ManifestSha256 });
                        using var response = JsonDocument.Parse(result.SerializeV1(input,
                            request, snapshot, producerReceipt: payload));
                        var root = response.RootElement;
                        var pointer = root.GetProperty("atomicReceipt");
                        if (pointer.GetProperty("schema").GetString() != CSharpHlsAtomicProducerReceiptCodecV5.Schema ||
                            pointer.GetProperty("artifactId").GetString() != CSharpHlsAtomicProducerReceiptCodecV5.ArtifactId ||
                            pointer.GetProperty("sha256").GetString() != CSharpHlsDesignIndexCodecV1.Sha256(atomic) ||
                            root.GetProperty("publicationEvidence").GetProperty("sha256").GetString() != CSharpHlsDesignIndexCodecV1.Sha256(evidence) ||
                            root.GetProperty("producerReceipt").GetProperty("manifestSha256").GetString() != result.Publication.ManifestSha256)
                            throw new InvalidOperationException("Compilation result lost its publication pins.");
                        cancelBeforeCommit?.Cancel();
                        return response.RootElement.GetRawText();
                    }, cancelBeforeCommit?.Token ?? default).GetAwaiter().GetResult();
                if (published.Publication == PublicationOutcome.Cancelled && cancelBeforeCommit?.IsCancellationRequested == true)
                    throw new OperationCanceledException(cancelBeforeCommit.Token);
                if (published.Publication == PublicationOutcome.Failed && published.Payload is { } failure)
                {
                    using var failureJson = JsonDocument.Parse(failure);
                    if (failureJson.RootElement.GetProperty("code").GetString() == "CWHLS2003")
                        throw new InvalidDataException(failureJson.RootElement.GetProperty("message").GetString());
                }
                if (published.Publication != PublicationOutcome.Committed || receipt is null)
                    throw new InvalidOperationException("Publication did not commit: " + published.Payload);
                return receipt;
            }

            var receipt = Publish(index);
            var prior = File.ReadAllBytes(receipt.StableManifestPath);
            using var cancel = new CancellationTokenSource();
            try
            {
                Publish(index, cancel);
                throw new InvalidOperationException("Cancelled result committed its manifest.");
            }
            catch (OperationCanceledException) when (cancel.IsCancellationRequested)
            {
                if (!prior.AsSpan().SequenceEqual(File.ReadAllBytes(receipt.StableManifestPath)))
                    throw new InvalidOperationException("Cancellation changed the current manifest.");
            }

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

    private static void RefusePlan(int mutation)
    {
        bool refusedForExpectedReason = false;
        var type = new HwBitVectorType(1);
        var module = new HwModule("joint", "joint",
            [new("x", HwPortDirection.Input, type), new("fast", HwPortDirection.Output, type),
             new("slow", HwPortDirection.Output, type)],
            [new HwOperationNode("fast_value", "not", [mutation == 1 ? "slow_value" : "x"], type),
             new HwOperationNode("slow_value", "not", ["x"], type),
             new HwOutputDriveNode("d0", "fast", mutation == 0 ? "slow_value" : "fast_value"),
             new HwOutputDriveNode("d1", "slow", "slow_value")], []);
        var projection = new BehavioralScheduleProjectionV1("joint", "symbol", "body", ["x"],
            [new("a", "not", "fast_value", ["x"]), new("b", "not", "slow_value", ["x"])],
            "fast_value") { BehavioralDigest = "joint", ReturnValueIds = ["fast_value", "slow_value"] };
        var problem = new ScheduleProblemInput("clk", 100, null,
            [new("a", 0, 10, true, "alu", 1), new("b", 1, 10, true, "alu", 1)],
            [],
            [new("alu", 2, 1)]);
        var certificate = new ScheduleCertificate(problem.ComputeDigest(),
            [new("a", 0, "alu", 0), new("b", 0, "alu", 1)]);
        try
        {
            ScheduledDatapathV1.Build(module, projection, problem, certificate,
                new("joint", "clk", HwClockEdge.Rising,
                    new("rst", HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "0"), "en", null),
                new(StringComparer.Ordinal), default);
            throw new InvalidOperationException("ScheduledDatapath accepted the physical return or operand mismatch.");
        }
        catch (InvalidDataException ex) when (mutation == 0 && ex.Message.Contains("different operation result", StringComparison.Ordinal) ||
                                               mutation == 1 && ex.Message.Contains("used before its scheduled result is ready", StringComparison.Ordinal))
        {
            refusedForExpectedReason = true;
        }
        if (!refusedForExpectedReason)
            throw new InvalidOperationException("ScheduledDatapath refused for an unrelated reason.");
    }

    private static void AcceptCopyRoot()
    {
        var type = new HwBitVectorType(1);
        var module = new HwModule("copy", "copy",
            [new("x", HwPortDirection.Input, type), new("y", HwPortDirection.Output, type),
             new("other", HwPortDirection.Output, type)],
            [new HwOperationNode("dummy", "not", ["x"], type),
             new HwOutputDriveNode("copy_drive", "y", "x"),
             new HwOutputDriveNode("other_drive", "other", "dummy")], []);
        var projection = new BehavioralScheduleProjectionV1("copy", "symbol", "body", ["arg0"],
            [new("dummy_op", "not", "dummy", ["x"])], "arg0")
        {
            BehavioralDigest = "copy",
            ReturnValueIds = ["arg0", "dummy"],
            InputArgumentOrdinals = System.Collections.Immutable.ImmutableDictionary<string, int>.Empty.Add("arg0", 0)
        };
        var problem = new ScheduleProblemInput("clk", 100, null,
            [new("dummy_op", 0, 10, true, "alu", 1)], [], [new("alu", 1, 1)]);
        var certificate = new ScheduleCertificate(problem.ComputeDigest(), [new("dummy_op", 0, "alu", 0)]);
        _ = ScheduledDatapathV1.Build(module, projection, problem, certificate,
            new("copy", "clk", HwClockEdge.Rising,
                new("rst", HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "0"), "en", null),
            new(StringComparer.Ordinal), default);
    }

    private static void RefuseNonOperationRoot(bool constantRoot)
    {
        var type = new HwBitVectorType(1);
        var module = new HwModule("copy", "copy",
            [new("x", HwPortDirection.Input, type), new("z", HwPortDirection.Input, type),
             new("y", HwPortDirection.Output, type)],
            constantRoot
                ? [new HwOperationNode("dummy", "not", ["x"], type), new HwConstantNode("zero", type, "0"), new HwOutputDriveNode("drive", "y", "zero")]
                : [new HwOperationNode("dummy", "not", ["x"], type), new HwOutputDriveNode("drive", "y", "z")], []);
        var projection = new BehavioralScheduleProjectionV1("copy", "symbol", "body", ["arg0"],
            [new("dummy_op", "not", "dummy", ["x"])], "arg0")
        {
            BehavioralDigest = "copy",
            ReturnValueIds = ["arg0"],
            InputArgumentOrdinals = System.Collections.Immutable.ImmutableDictionary<string, int>.Empty.Add("arg0", 0)
        };
        var problem = new ScheduleProblemInput("clk", 100, null,
            [new("dummy_op", 0, 10, true, "alu", 1)], [], [new("alu", 1, 1)]);
        var certificate = new ScheduleCertificate(problem.ComputeDigest(), [new("dummy_op", 0, "alu", 0)]);
        try
        {
            ScheduledDatapathV1.Build(module, projection, problem, certificate,
                new("copy", "clk", HwClockEdge.Rising,
                    new("rst", HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, "0"), "en", null),
                new(StringComparer.Ordinal), default);
            throw new InvalidOperationException("ScheduledDatapath accepted a root return/drive mismatch.");
        }
        catch (InvalidDataException ex) when (ex.Message.Contains("different operation result", StringComparison.Ordinal))
        {
        }
    }
}
