using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal static partial class CpuWindowInspectCommand
{
    private static readonly JsonSerializerOptions PinOptions = new()
    {
        AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 8
    };

    internal static int Run(string[] args)
    {
        string[] required = ["--stage-root", "--manifest-sha256", "--pins", "--pins-sha256"];
        bool compare = args[1] == "compare-cpu-window";
        if (compare)
            required = [.. required, "--baseline-manifest-sha256", "--baseline-pins", "--baseline-pins-sha256", "--change"];
        string[] sourceInputs = ["--baseline-request", "--request"];
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length ||
                (!required.Contains(args[i], StringComparer.Ordinal) && args[i] != "--include-calendar" &&
                    !(!compare && args[i] == "--include-retirement-state") &&
                    !(compare && sourceInputs.Contains(args[i], StringComparer.Ordinal))) ||
                string.IsNullOrWhiteSpace(args[i + 1]) || !options.TryAdd(args[i], args[i + 1]))
                throw new InvalidDataException("Expected one value per CPU checkpoint option.");
        }
        bool includeCalendar = options.TryGetValue("--include-calendar", out var calendarOption);
        if (includeCalendar && calendarOption != "true")
            throw new InvalidDataException("Expected --include-calendar true.");
        bool includeState = IncludeRetirementState(options);
        if (required.Any(key => !options.ContainsKey(key)) ||
            !ExternalSimulationDigests.IsSha256(options["--manifest-sha256"]) ||
            !ExternalSimulationDigests.IsSha256(options["--pins-sha256"]))
            throw new InvalidDataException("Expected stage root, pins file and two lowercase SHA-256 pins.");
        string? change = options.GetValueOrDefault("--change");
        bool compilationAxis = change is "source" or "reference" or "options";
        bool physicalAxis = CpuWindowPhysicalAxes.IsPhysicalAxis(change);
        if (compare && (!ExternalSimulationDigests.IsSha256(options["--baseline-manifest-sha256"]) ||
            !ExternalSimulationDigests.IsSha256(options["--baseline-pins-sha256"]) ||
            change is not ("target" or "compilation") && !compilationAxis && !physicalAxis ||
            sourceInputs.Any(key => options.ContainsKey(key) != compilationAxis)))
            throw new InvalidDataException("Expected independent baseline pins and a comparison mode. Source, reference and options require both request paths.");

        using var cancellation = new CancellationTokenSource();
        void Cancel(object? _, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += Cancel;
        try
        {
            CancellationToken token = cancellation.Token;
            var expected = ReadPins(options["--pins"], options["--pins-sha256"], token);
            var baselinePins = compare
                ? ReadPins(options["--baseline-pins"], options["--baseline-pins-sha256"], token)
                : null;
            var compilationRequests = compilationAxis
                ? (Baseline: ReadCompilationRequest(options["--baseline-request"], baselinePins!.RequestSha256, "baseline", token),
                    Candidate: ReadCompilationRequest(options["--request"], expected.RequestSha256, "candidate", token))
                : ((byte[] Baseline, byte[] Candidate)?)null;
            string root = HardwareBuildSessionFactory.RequireCanonicalDirectory(options["--stage-root"]);
            var store = new CompilerStageStore(root);
            string address = options["--manifest-sha256"];
            var snapshot = CSharpHlsCompileService.OpenScheduledCpuWindowCheckpoint(store, address, expected, out var graph, token);
            if (compare)
            {
                string baseline = options["--baseline-manifest-sha256"];
                var previous = CSharpHlsCompileService.OpenScheduledCpuWindowCheckpoint(store, baseline, baselinePins!, out var prior, token);
                object? axisEvidence = null;
                if (compilationRequests is { } requests)
                {
                    CpuWindowPhysicalAxes.RequireSameTarget(previous, snapshot, token);
                    RequireSameRetirements(previous, snapshot, "FG-CPU-WINDOW-COMPILATION", token);
                    axisEvidence = CpuWindowCompilationAxes.Compare(change!, requests.Baseline, requests.Candidate, previous, snapshot, token);
                }
                else if (physicalAxis)
                    axisEvidence = CpuWindowPhysicalAxes.Compare(change!, previous, snapshot, token);
                var comparison = Compare(previous, prior, snapshot, graph, change!, includeCalendar, token, axisEvidence);
                CpuWindowCheckpointStore.Recheck(store, baseline, token);
                CpuWindowCheckpointStore.Recheck(store, address, token);
                token.ThrowIfCancellationRequested();
                Console.WriteLine(comparison);
                return 0;
            }

            object Describe(CpuWindowVariantSnapshot variant, CpuWindowVariantPins pins)
            {
                var schedule = variant.Plan.CertifyDispatch(token);
                var report = new
                {
                    invocation = pins.Invocation,
                    hwirSha256 = pins.HwirSha256,
                    rtlSha256 = pins.RtlSha256,
                    semanticId = variant.Plan.SemanticId,
                    scheduleProblemSha256 = schedule.Certificate.ProblemDigest,
                    clockPeriodPicoseconds = schedule.Problem.ClockPeriodPicoseconds,
                    enabledEdges = schedule.EnabledEdges,
                    gaps = schedule.Gaps
                };
                return WithCalendar(report, schedule, includeCalendar, token);
            }

            var report = new
            {
                schemaVersion = includeCalendar ? "cw.cpu-window-inspection/v2" : "cw.cpu-window-inspection/v1",
                status = "CandidateOnly",
                manifestSha256 = address,
                attemptId = expected.AttemptId,
                bindingSha256 = expected.BindingSha256,
                expectationSha256 = expected.ExpectationSha256,
                sourceSha256 = snapshot.Observations[0].SourceSha256,
                initialImageSha256 = expected.InitialImageSha256,
                finalImageSha256 = snapshot.Observations[^1].ResultImageSha256,
                dedicated = Describe(snapshot.Dedicated, expected.Dedicated),
                shared = Describe(snapshot.Shared, expected.Shared),
                retirements = snapshot.Observations.Select(frame => new
                {
                    ordinal = frame.Ordinal,
                    pc = frame.ProgramCounter,
                    nextPc = frame.NextPc,
                    architecturalCycles = frame.Cycles,
                    reads = frame.Reads,
                    write = frame.Write,
                    resultImageSha256 = frame.ResultImageSha256
                }).ToArray(),
                externalRtl = "NotRun",
                physicalPpa = "NotRun",
                qualification = "NotRun"
            };
            string json;
            if (includeState)
            {
                var detailed = JsonSerializer.SerializeToNode(report)!.AsObject();
                detailed["schemaVersion"] = "cw.cpu-window-inspection/v3";
                detailed["retirementState"] = JsonSerializer.SerializeToNode(new
                {
                    origin = "cold-hwir-replay",
                    memoryScope = "replayed-memory-model",
                    dedicated = DescribeRetirementState(snapshot.Observations, token),
                    shared = DescribeRetirementState(snapshot.SharedObservations, token)
                });
                json = detailed.ToJsonString();
            }
            else json = JsonSerializer.Serialize(report);
            CpuWindowCheckpointStore.Recheck(store, address, token);
            token.ThrowIfCancellationRequested();
            Console.WriteLine(json);
            return 0;
        }
        catch (VerificationRefusal refusal)
        {
            Console.Error.WriteLine($"{refusal.Code}: {refusal.Message}");
            return 2;
        }
        finally
        {
            Console.CancelKeyPress -= Cancel;
        }
    }

    private static object WithCalendar(object report, CpuWindowSchedule schedule, bool include, CancellationToken token)
    {
        if (!include) return report;
        var operations = schedule.Problem.Operations.ToDictionary(op => op.Id, StringComparer.Ordinal);
        var resources = schedule.Problem.Resources.ToDictionary(resource => resource.Id, StringComparer.Ordinal);
        var placements = schedule.Certificate.Assignments.Select(assignment =>
        {
            token.ThrowIfCancellationRequested();
            var op = operations[assignment.OperationId];
            int? ii = assignment.ResourceId is { } resourceId ? resources[resourceId].IssueIntervalCycles : null;
            return new
            {
                operation = op.Id, resourceId = assignment.ResourceId, instance = assignment.ResourceInstance,
                issueCycle = assignment.StartCycle, resultLatencyCycles = op.ResultLatencyCycles,
                completionCycle = assignment.StartCycle + op.ResultLatencyCycles,
                occupancyCycles = op.ResourceOccupancyCycles, issueIntervalCycles = ii,
                earliestReuseCycle = ii is int interval
                    ? (int?)checked(assignment.StartCycle + Math.Max(interval, op.ResourceOccupancyCycles)) : null,
                combinationalDelayPicoseconds = op.CombinationalDelayPicoseconds
            };
        }).ToArray();
        var calendar = new
        {
            cycleOrigin = "first-enabled-opcode-fetch",
            problemSha256 = schedule.Certificate.ProblemDigest,
            enabledEdges = schedule.EnabledEdges, gaps = schedule.Gaps,
            memoryPorts = schedule.Problem.MemoryPorts.Select(port => new
            {
                resourceId = port.ResourceId, readPorts = port.ReadPorts, writePorts = port.WritePorts,
                readLatencyCycles = port.ReadLatencyCycles, writeLatencyCycles = port.WriteLatencyCycles,
                requiresHandshake = port.RequiresHandshake
            }),
            resources = schedule.Problem.Resources.Select(resource => new
            {
                id = resource.Id, capacity = resource.Capacity, issueIntervalCycles = resource.IssueIntervalCycles
            }),
            placements,
            dependencies = schedule.Problem.Dependences.Select(d => new
            {
                producer = d.ProducerId, consumer = d.ConsumerId,
                minimumSeparationCycles = d.MinimumSeparationCycles,
                iterationDistance = d.IterationDistance, kind = d.Kind.ToString()
            })
        };
        return new { summary = report, calendar };
    }

    private static string Compare(CpuWindowCheckpointSnapshot before, CompilerStageGraph prior,
        CpuWindowCheckpointSnapshot after, CompilerStageGraph current, string change, bool includeCalendar, CancellationToken token, object? axisEvidence)
    {
        var a = before.Handle.Pins;
        var b = after.Handle.Pins;
        var changed = prior.InvalidatedBy(current);
        if (change == "target" || CpuWindowPhysicalAxes.IsPhysicalAxis(change))
        {
            // Both readers have already matched every BIR and both hardware traces
            // to their independent expectation. Compare architectural time, not enabled edges.
            if ((change != "target" && a.RequestSha256 != b.RequestSha256) ||
                a.AttemptId != b.AttemptId || a.SnapshotSha256 != b.SnapshotSha256 ||
                a.BindingSha256 != b.BindingSha256 || a.ExpectationSha256 != b.ExpectationSha256 ||
                changed is not [CompilerStep.Architecture, CompilerStep.Schedule, CompilerStep.Hwir, CompilerStep.Rtl] ||
                !before.StepSource.AsSpan().SequenceEqual(after.StepSource.AsSpan()) ||
                before.Frames.Length != after.Frames.Length)
                throw new VerificationRefusal("FG-CPU-WINDOW-TARGET", "Expected one captured trace and changed physical stages.");
            for (int i = 0; i < before.Frames.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                if (!before.Frames[i].CanonicalBir.AsSpan().SequenceEqual(after.Frames[i].CanonicalBir.AsSpan()) ||
                    !before.Frames[i].EffectMap.AsSpan().SequenceEqual(after.Frames[i].EffectMap.AsSpan()))
                    throw new VerificationRefusal("FG-CPU-WINDOW-TARGET", $"BIR or effects changed at retirement {i}.");
            }
            RequireSameRetirements(before, after, "FG-CPU-WINDOW-TARGET", token);
        }
        else if (a.SnapshotSha256 == b.SnapshotSha256 || a.BindingSha256 == b.BindingSha256 ||
            !changed.Contains(CompilerStep.Semantic) || !changed.Contains(CompilerStep.Bir))
            throw new VerificationRefusal("FG-CPU-WINDOW-COMPILATION", "Expected new compiler inputs, binding and early keys.");

        object Physical(CpuWindowPlan plan, CpuWindowVariantPins pins)
        {
            var problem = plan.Schedules[0]!.Problem;
            var report = new
            {
                invocation = pins.Invocation, hwirSha256 = pins.HwirSha256, rtlSha256 = pins.RtlSha256,
                clockDomain = problem.ClockDomain, periodPicoseconds = problem.ClockPeriodPicoseconds,
                resources = problem.Resources.Select(r => new { id = r.Id, capacity = r.Capacity, ii = r.IssueIntervalCycles })
            };
            return includeCalendar ? WithCalendar(report, plan.CertifyDispatch(token), true, token) : report;
        }
        object Describe(CpuWindowCheckpointSnapshot snapshot, CompilerStageGraph graph) => new
        {
            manifestSha256 = snapshot.Handle.ManifestSha256, attemptId = snapshot.Handle.Pins.AttemptId,
            snapshotSha256 = snapshot.Handle.Pins.SnapshotSha256, expectationSha256 = snapshot.Handle.Pins.ExpectationSha256,
            dedicated = Physical(snapshot.Dedicated.Plan, snapshot.Handle.Pins.Dedicated),
            shared = Physical(snapshot.Shared.Plan, snapshot.Handle.Pins.Shared),
            stages = graph.Keys.Select(k => new { step = k.Step.ToString(), digest = k.Digest, dependencies = k.Dependencies })
        };
        var baseline = Describe(before, prior);
        var candidate = Describe(after, current);
        var invalidated = changed.Select(step => step.ToString()).ToArray();
        if (axisEvidence is not null)
            return JsonSerializer.Serialize(new
            {
                schemaVersion = "cw.cpu-window-comparison/v3", status = "CandidateOnly", change, axisEvidence,
                baseline, candidate, invalidated, externalRtl = "NotRun", qualification = "NotRun"
            });
        return JsonSerializer.Serialize(new
        {
            schemaVersion = includeCalendar ? "cw.cpu-window-comparison/v2" : "cw.cpu-window-comparison/v1",
            status = "CandidateOnly", change, baseline, candidate, invalidated, externalRtl = "NotRun", qualification = "NotRun"
        });
    }

    private static void RequireSameRetirements(CpuWindowCheckpointSnapshot before, CpuWindowCheckpointSnapshot after,
        string diagnostic, CancellationToken token)
    {
        if (!before.InitialImage.AsSpan().SequenceEqual(after.InitialImage.AsSpan()))
            throw new VerificationRefusal(diagnostic, "Expected the same initial memory image.");

        CheckSide("dedicated", before.Observations, after.Observations);
        CheckSide("shared", before.SharedObservations, after.SharedObservations);

        void CheckSide(string side, ImmutableArray<CpuWindowFrame> previous, ImmutableArray<CpuWindowFrame> current)
        {
            if (previous.IsDefaultOrEmpty || current.IsDefault || previous.Length != current.Length)
                throw new VerificationRefusal(diagnostic, $"Expected the same {side} retirement count.");
            for (int i = 0; i < previous.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var a = previous[i];
                var b = current[i];
                if (a.Ordinal != b.Ordinal || a.ProgramCounter != b.ProgramCounter || a.NextPc != b.NextPc ||
                    a.Accumulator != b.Accumulator || a.NextAccumulator != b.NextAccumulator ||
                    a.Cycles != b.Cycles || a.Write != b.Write || !a.Reads.SequenceEqual(b.Reads) ||
                    a.InitialImageSha256 != b.InitialImageSha256 || a.ResultImageSha256 != b.ResultImageSha256)
                    throw new VerificationRefusal(diagnostic, $"Architectural effects differ in {side} at retirement {i}.");
            }
        }
    }

    private static Dictionary<string, string> CaptureOptions(string[] args, params string[] captureNames)
        => PinnedFileOptions(args, true, captureNames);

    private static Dictionary<string, string> PinnedFileOptions(string[] args, bool checkpoint, params string[] captureNames)
        => PinnedFileOptions(args, checkpoint, captureNames, Array.Empty<string>());

    internal static Dictionary<string, string> PinnedFileOptions(string[] args, bool checkpoint,
        string[] captureNames, params string[] requiredOptions)
    {
        string[] required = [.. requiredOptions, .. captureNames.SelectMany(name => new[] { name, name + "-sha256" })];
        if (checkpoint) required = ["--stage-root", "--manifest-sha256", "--pins", "--pins-sha256", .. required];
        string[] sourceInputs = ["--baseline-request", "--request"];
        var options = new Dictionary<string, string>(StringComparer.Ordinal);
        for (int i = 2; i < args.Length; i += 2)
        {
            if (i + 1 >= args.Length || !required.Contains(args[i], StringComparer.Ordinal) ||
                string.IsNullOrWhiteSpace(args[i + 1]) || !options.TryAdd(args[i], args[i + 1]))
                throw new InvalidDataException($"Expected one value for each {args[1]} option.");
        }
        if (options.Count != required.Length ||
            checkpoint && (!ExternalSimulationDigests.IsSha256(options["--manifest-sha256"]) ||
                !ExternalSimulationDigests.IsSha256(options["--pins-sha256"])) ||
            captureNames.Any(name => !ExternalSimulationDigests.IsSha256(options[name + "-sha256"])))
            throw new InvalidDataException($"Expected all {args[1]} inputs and lowercase SHA-256 digests.");
        return options;
    }

    private static bool IncludeRetirementState(IReadOnlyDictionary<string, string> options)
    {
        if (!options.TryGetValue("--include-retirement-state", out var value)) return false;
        if (value != "true") throw new InvalidDataException("Expected --include-retirement-state true.");
        return true;
    }

    private static object[] DescribeRetirementState(IEnumerable<CpuWindowFrame> frames, CancellationToken token)
        => frames.Select(frame =>
        {
            token.ThrowIfCancellationRequested();
            return (object)new
            {
                ordinal = frame.Ordinal,
                opcode = frame.Reads[0].Value,
                pc = frame.ProgramCounter,
                nextPc = frame.NextPc,
                accumulator = frame.Accumulator,
                nextAccumulator = frame.NextAccumulator ?? frame.Accumulator,
                architecturalCycles = frame.Cycles,
                reads = frame.Reads,
                write = frame.Write,
                initialImageSha256 = frame.InitialImageSha256,
                resultImageSha256 = frame.ResultImageSha256,
                canonicalBirSha256 = frame.CanonicalBirSha256,
                effectMapSha256 = frame.EffectMapSha256
            };
        }).ToArray();

    internal static async Task<int> RunRtlAsync(string[] args)
    {
        bool hasStateOption = args.Where((_, i) => i >= 2 && i % 2 == 0)
            .Contains("--include-retirement-state", StringComparer.Ordinal);
        var options = PinnedFileOptions(args, true, ["--rtl-capture"], hasStateOption ? ["--include-retirement-state"] : []);
        bool includeState = IncludeRetirementState(options);

        using var cancellation = new CancellationTokenSource();
        void Cancel(object? _, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += Cancel;
        try
        {
            CancellationToken token = cancellation.Token;
            var expected = ReadPins(options["--pins"], options["--pins-sha256"], token);
            byte[] captureBytes = ReadPinnedJson(options["--rtl-capture"], options["--rtl-capture-sha256"],
                CpuWindowRtlCaptureCodec.MaximumBytes, token);
            var capture = CpuWindowRtlCaptureCodec.Decode(captureBytes, token);
            string root = HardwareBuildSessionFactory.RequireCanonicalDirectory(options["--stage-root"]);
            var observation = await CSharpHlsCompileService.InspectRetainedCpuWindowRtlAsync(
                new CompilerStageStore(root), options["--manifest-sha256"], expected, capture, token)
                .ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            object Describe(CpuWindowRtlVariantObservation variant) => new
            {
                status = variant.Status.ToString(),
                diagnosticCode = variant.DiagnosticCode,
                reason = variant.Reason,
                retirementCount = variant.Retirements.Length,
                rawTranscriptPin = variant.Status == ExternalSimulationStatus.Matched
                    ? variant.ToolObservation?.ToolInvocationSha256 : null
            };
            object report = observation.MissingHighResponseProbe ? new
            {
                schemaVersion = "cw.cpu-window-rtl-fault-inspection/v1",
                scope = "CandidateOnly",
                manifestSha256 = options["--manifest-sha256"],
                attemptId = expected.AttemptId,
                profile = "missing-high-response",
                bothFaultResponsesVerified = observation.BothFaultResponsesVerified,
                dedicated = Describe(observation.Dedicated),
                shared = Describe(observation.Shared),
                qualification = "NotRun",
                physicalPpa = "NotRun"
            } : new
            {
                schemaVersion = "cw.cpu-window-rtl-inspection/v1",
                scope = "CandidateOnly",
                manifestSha256 = options["--manifest-sha256"],
                attemptId = expected.AttemptId,
                bothMatched = observation.BothMatched,
                dedicated = Describe(observation.Dedicated),
                shared = Describe(observation.Shared),
                qualification = "NotRun",
                physicalPpa = "NotRun"
            };
            if (includeState)
            {
                var detailed = JsonSerializer.SerializeToNode(report)!.AsObject();
                detailed["schemaVersion"] = observation.MissingHighResponseProbe
                    ? "cw.cpu-window-rtl-fault-inspection/v2" : "cw.cpu-window-rtl-inspection/v2";
                detailed["rtlCaptureSha256"] = options["--rtl-capture-sha256"];
                detailed["retirementState"] = JsonSerializer.SerializeToNode(new
                {
                    origin = "captured-rtl-replay",
                    memoryScope = "replayed-memory-model",
                    dedicatedRtlSha256 = expected.Dedicated.RtlSha256,
                    sharedRtlSha256 = expected.Shared.RtlSha256,
                    dedicated = DescribeRetirementState(observation.Dedicated.Retirements, token),
                    shared = DescribeRetirementState(observation.Shared.Retirements, token)
                });
                token.ThrowIfCancellationRequested();
                Console.WriteLine(detailed.ToJsonString());
            }
            else Console.WriteLine(JsonSerializer.Serialize(report));
            return observation.BothMatched || observation.BothFaultResponsesVerified ? 0 : 2;
        }
        catch (VerificationRefusal refusal)
        {
            Console.Error.WriteLine($"{refusal.Code}: {refusal.Message}");
            return 2;
        }
        finally
        {
            Console.CancelKeyPress -= Cancel;
        }
    }

    internal static byte[] ReadPinnedJson(string path, string expectedSha, int maximumBytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (!ExternalSimulationDigests.IsSha256(expectedSha) || !Path.IsPathFullyQualified(path) ||
            !string.Equals(Path.GetFullPath(path), path,
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("Expected a canonical absolute file path and lowercase SHA-256 pin.");
        HardwareBuildSessionFactory.RequireCanonicalDirectory(Path.GetDirectoryName(path)!);
        if ((File.GetAttributes(path) & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0)
            throw new InvalidDataException("Expected a regular capture file without links.");
        using var input = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long length = input.Length;
        if (length is < 1 || length > maximumBytes)
            throw new InvalidDataException("Capture exceeds its byte budget.");
        byte[] bytes = new byte[checked((int)length)];
        input.ReadExactly(bytes);
        token.ThrowIfCancellationRequested();
        if (input.ReadByte() != -1 || input.Length != length ||
            Convert.ToHexStringLower(SHA256.HashData(bytes)) != expectedSha)
            throw new InvalidDataException("Capture bytes differ from the independently pinned file.");
        return bytes;
    }

    private static byte[] ReadCompilationRequest(string path, string expectedSha, string role, CancellationToken token)
    {
        try
        {
            return ReadPinnedJson(path, expectedSha, CSharpHlsRequestReaderV2.MaxRequestBytes, token);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException
            or ArgumentException or NotSupportedException or InvalidOperationException)
        {
            throw new VerificationRefusal("RW47-COMPILATION-AXIS", $"Cannot read pinned {role} request. {ex.Message}");
        }
    }

    private static CpuWindowCheckpointPins ReadPins(string path, string expectedSha, CancellationToken token)
    {
        byte[] bytes = ReadPinnedJson(path, expectedSha, 16 * 1024, token);
        return JsonSerializer.Deserialize<CpuWindowCheckpointPins>(bytes, PinOptions) ??
            throw new InvalidDataException("Expected CPU checkpoint pins.");
    }
}

