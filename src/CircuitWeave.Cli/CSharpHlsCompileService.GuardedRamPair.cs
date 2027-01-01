using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Nodes;
using CircuitWeave.Backend;
using CircuitWeave.Backend.Circt;
using CircuitWeave.HWIR;
using CircuitWeave.Frontend;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private sealed record GuardedRamSidePins(string ArchitectureCheckpointSha256, string HwirCheckpointSha256,
        string HwirSha256, string RtlSha256);

    private sealed record GuardedRamPairPins(string Schema, string RequestSha256, string SnapshotSha256,
        string BirCheckpointSha256, string BirSha256, GuardedRamSidePins Shared, GuardedRamSidePins Separate);

    private sealed record GuardedRamCirctSide(CompilationResult<ClockedCompilationOutcome> Result,
        ClockedCandidate Candidate, HwValidatedDesign Design, byte[] Hwir, byte[] NativeRtl);

    private async Task<CSharpHlsCompileResponse> ReplayGuardedRamPairAsync(HardwareCompiler domain,
        HardwareMemoryBirRequest memory, CompilerStageStore store, string path, string pin,
        string requestSha256, string snapshotSha256, string? vectorsPath, string? vectorsPin, bool rtlPlan, bool writeProbe, bool circtMlir,
        CSharpHlsRequestV2? exportRequest, string? exportWorkspace, IReadOnlyDictionary<string, string> cliOptions,
        bool stateProbe = false, bool intentProbe = false)
    {
        byte[] bytes = CpuWindowInspectCommand.ReadPinnedJson(path, pin, 32 * 1024, _token);
        Require((vectorsPath is null) == (vectorsPin is null), "Guarded trace requires a vectors file and its pin.");
        byte[]? vectors = vectorsPath is null ? null :
            CpuWindowInspectCommand.ReadPinnedJson(vectorsPath, vectorsPin!, GuardedRamTrace.MaximumBytes, _token);
        string? checkPlanPin = cliOptions.GetValueOrDefault("--ram-pair-check-plan-sha256");
        byte[]? checkPlan = checkPlanPin is null ? null : CpuWindowInspectCommand.ReadPinnedJson(
            cliOptions["--ram-pair-check-plan"], checkPlanPin, GuardedRamRtlInspectCommand.MaximumPlanBytes, _token);
        var options = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true,
            MaxDepth = 8
        };
        var pins = JsonSerializer.Deserialize<GuardedRamPairPins>(bytes, options)
            ?? throw new InvalidDataException("FG11-GUARDED-PAIR: Missing pins.");

        static void Require(bool condition, string reason)
        {
            if (!condition) throw new InvalidDataException("FG11-GUARDED-PAIR: " + reason);
        }

        static string Sha(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));
        static bool Digest(string? value) => ExternalSimulationDigests.IsSha256(value);
        static bool ValidSide(GuardedRamSidePins? side) => side is not null &&
            Digest(side.ArchitectureCheckpointSha256) && Digest(side.HwirCheckpointSha256) &&
            Digest(side.HwirSha256) && Digest(side.RtlSha256);

        Require(pins.Schema == "circuitweave.ram-guarded-pair-pins/v1" &&
            pins.RequestSha256 == requestSha256 && pins.SnapshotSha256 == snapshotSha256 &&
            Digest(requestSha256) && Digest(snapshotSha256) && Digest(pins.BirCheckpointSha256) &&
            Digest(pins.BirSha256) && ValidSide(pins.Shared) && ValidSide(pins.Separate),
            "Incomplete or stale pair pins.");
        Require(pins.Shared.ArchitectureCheckpointSha256 != pins.Separate.ArchitectureCheckpointSha256 &&
            pins.Shared.HwirCheckpointSha256 != pins.Separate.HwirCheckpointSha256 &&
            pins.Shared.HwirSha256 != pins.Separate.HwirSha256 &&
            pins.Shared.RtlSha256 != pins.Separate.RtlSha256, "Physical sides must differ.");

        GuardedRamWriteProbe BuildProbe(CircuitWeave.HWIR.HwModule module, byte[] rtl, RamAllocationPlan allocation, int bank)
        {
            Require(bank >= 0 && bank < allocation.Banks.Length && allocation.Banks[bank].Ordinal == bank &&
                allocation.Banks[bank].Elements is >= 1 and <= 16,
                "The selected write probe bank must contain 1..16 bytes.");
            var probe = GuardedRamWriteProbe.Create(module, rtl, bank, allocation.Banks[bank].Elements, stateProbe, intentProbe);
            Require(probe.Rtl.Length <= GuardedRamRtlInspectCommand.MaximumRtlBytes, "Probe RTL exceeds the EXT03 file budget.");
            return probe;
        }

        int? probeBank = null;
        int? probeCells = null;
        async Task<(MemoryBirCheckpointResult Saved, RamStructuralRow Row, Guid Invocation, RamHwirTrace? Trace, GuardedRamRtlPlan? RtlPlan, byte[]? ProbeHwir, GuardedRamCirctSide? Circt)> Replay(string selection, GuardedRamSidePins side)
        {
            _token.ThrowIfCancellationRequested();
            var policy = RamStagedPolicy.Parse(selection)
                ?? throw new InvalidDataException("FG11-GUARDED-PAIR: Invalid policy.");
            var (saved, result) = await domain.ReplayExactRamHwirAsync(memory, store,
                side.HwirCheckpointSha256, policy, _token).ConfigureAwait(false);
            _token.ThrowIfCancellationRequested();
            Require(saved.BirCheckpointSha256 == pins.BirCheckpointSha256 && saved.BirSha256 == pins.BirSha256 &&
                saved.ArchitectureCheckpointSha256 == side.ArchitectureCheckpointSha256 &&
                saved.CheckpointSha256 == side.HwirCheckpointSha256 && saved.Allocation is { } allocation &&
                allocation.BirSha256 == pins.BirSha256 && saved.Stages.Keys is { Length: > 0 } &&
                saved.Stages.Keys[^1].Step == CompilerStep.Hwir,
                "Reopened BIR or physical lineage differs.");
            var (candidate, design) = result.OpenClockedPublication(requestSha256, snapshotSha256);
            byte[]? rtl = candidate.CopyRtl();
            byte[] hwir = candidate.CopyHwir();
            Require(candidate.HwirSha256 == side.HwirSha256 && Sha(hwir) == side.HwirSha256 &&
                candidate.RtlSha256 == side.RtlSha256 && rtl is not null && Sha(rtl) == side.RtlSha256,
                "Replayed HWIR or RTL differs from the independent pins.");
            var row = RamStructuralComparison.MeasureCandidate(result, requestSha256, snapshotSha256, _token);
            Require(row.Selection == selection && row.Metrics.BirSha256 == pins.BirSha256 &&
                row.Metrics.HwirSha256 == side.HwirSha256, "Physical measurements differ.");
            if (vectors is not null)
                Require(saved.Allocation!.Units.All(unit => unit.Timing is null),
                    "Guarded write observations require the unstaged port-only profile.");
            if (rtlPlan)
                Require(rtl!.Length <= GuardedRamRtlInspectCommand.MaximumRtlBytes, "RTL exceeds the EXT03 file budget.");
            GuardedRamWriteProbe? probe = null;
            if (writeProbe)
            {
                if (probeBank is null)
                {
                    Require(selection == "v1-r1w1", "Expected the shared lane before selecting a probe bank.");
                    var group = saved.Allocation!.MemorySchedule!.Accesses.Where(a => a.OutputVersion.HasValue)
                        .GroupBy(a => (a.Phase, a.Bank)).FirstOrDefault(g => g.Count() > 1)
                        ?? throw new InvalidDataException("FG14-GUARDED-PLAN: Missing common write lane.");
                    probeBank = group.Key.Bank;
                }
                probe = BuildProbe(design.Design.Modules.Single(), rtl!, saved.Allocation!, probeBank.Value);
                probeCells = probe.Cells;
            }
            GuardedRamRtlPlan? plan = rtlPlan
                ? new(design.Design.Modules.Single(), rtl!, candidate.TransactionTiming ??
                    throw new InvalidDataException("FG14-GUARDED-PLAN: Missing transaction timing."), probe)
                : null;
            return (saved, row, result.Invocation, vectors is null ? null : new RamHwirTrace(result), plan,
                writeProbe ? hwir : null, circtMlir ? new GuardedRamCirctSide(result, candidate, design, hwir, rtl!) : null);
        }

        var shared = await Replay("v1-r1w1", pins.Shared).ConfigureAwait(false);
        var separate = await Replay("v1-r1w2", pins.Separate).ConfigureAwait(false);
        Require(shared.Saved.Allocation is not null && separate.Saved.Allocation is not null,
            "Missing replayed allocations.");
        GuardedRamPairComparison.RequireEquivalentAllocations(shared.Saved.Allocation!,
            separate.Saved.Allocation!, _token);
        _token.ThrowIfCancellationRequested();
        if (vectors is not null)
        {
            var evidence = GuardedRamTrace.Compare(vectors, pin, shared.Saved.Allocation!, separate.Saved.Allocation!,
                shared.Trace!, separate.Trace!, shared.RtlPlan, separate.RtlPlan, _token);
            if (exportRequest is not null)
                return await ExportGuardedRamCirctAsync(shared.Circt!, separate.Circt!, exportRequest, exportWorkspace!,
                    cliOptions, bytes, pin, vectorsPin!, requestSha256, snapshotSha256).ConfigureAwait(false);
            if (circtMlir)
            {
                var lowerer = new CirctMlirLowerer();
                var backend = new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>());
                (string Digest, object Payload) Lower(GuardedRamCirctSide input, GuardedRamSidePins side, Guid invocation)
                {
                    var lowered = lowerer.LowerToMlir(input.Design, backend, _token);
                    return (lowered.ContentDigest, new
                    {
                        pins = side, invocation, hwirBytes = input.Hwir, nativeRtlBytes = input.NativeRtl,
                        portOrder = input.Design.Design.Modules.Single().Ports.Select(p => p.Name).ToArray(),
                        canonicalDigest = input.Design.CanonicalDigest, mlirText = lowered.Text, mlirSha256 = lowered.ContentDigest
                    });
                }

                var sharedMlir = Lower(shared.Circt!, pins.Shared, shared.Invocation);
                var separateMlir = Lower(separate.Circt!, pins.Separate, separate.Invocation);
                Require(sharedMlir.Digest != separateMlir.Digest, "The physical variants lowered to identical MLIR.");
                using var buffer = new BoundedCaptureStream(GuardedRamRtlInspectCommand.MaximumPlanBytes, _token);
                JsonSerializer.Serialize(buffer, new
                {
                    schema = "circuitweave.ram-guarded-pair-circt-mlir/v1", status = "CandidateOnly",
                    pinsSha256 = pin, vectorsSha256 = vectorsPin, pins.RequestSha256, pins.SnapshotSha256,
                    pins.BirCheckpointSha256, pins.BirSha256, evidence,
                    shared = sharedMlir.Payload,
                    separate = separateMlir.Payload,
                    circtSv = "NotRun", rtlSimulation = "NotRun", publication = "NotRun"
                }, JsonSerializerOptions.Web);
                _token.ThrowIfCancellationRequested();
                return new(CompilerOutcome.CandidateOnly, Encoding.UTF8.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length)));
            }
            if (rtlPlan)
            {
                using var buffer = new BoundedCaptureStream(GuardedRamRtlInspectCommand.MaximumPlanBytes, _token);
                JsonSerializer.Serialize(buffer, new
                {
                    schema = intentProbe ? "circuitweave.ram-guarded-pair-write-probe-plan/v3" : stateProbe ? "circuitweave.ram-guarded-pair-write-probe-plan/v2" : writeProbe ? "circuitweave.ram-guarded-pair-write-probe-plan/v1" :
                        "circuitweave.ram-guarded-pair-rtl-plan/v1",
                    status = "CandidateOnly", probeBank, probeCells,
                    pinsSha256 = pin, vectorsSha256 = vectorsPin, pins.RequestSha256, pins.SnapshotSha256,
                    pins.BirCheckpointSha256, pins.BirSha256, evidence,
                    shared = new { pins = pins.Shared, shared.Invocation, hwirBytes = shared.ProbeHwir, simulation = shared.RtlPlan!.Describe() },
                    separate = new { pins = pins.Separate, separate.Invocation, hwirBytes = separate.ProbeHwir, simulation = separate.RtlPlan!.Describe() },
                    observationScope = intentProbe ? "return-valid-write-intent-state-probe" : stateProbe ? "return-valid-write-state-probe" : writeProbe ? "return-valid-write-probe" : "return-valid", rtlSimulation = "NotRun", publication = "NotRun"
                }, new JsonSerializerOptions(JsonSerializerOptions.Web)
                {
                    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
                });
                var planBytes = buffer.GetBuffer().AsMemory(0, checked((int)buffer.Length));
                string report = checkPlan is null
                    ? Encoding.UTF8.GetString(planBytes.Span)
                    : GuardedRamProbeTiming.Compare(planBytes, checkPlan, checkPlanPin!,
                        cliOptions["--producer-image-sha256"].ToLowerInvariant(),
                        cliOptions["--producer-source-snapshot-sha256"].ToLowerInvariant(), _token);
                _token.ThrowIfCancellationRequested();
                return new(CompilerOutcome.CandidateOnly, report);
            }
            return new(CompilerOutcome.CandidateOnly, JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-guarded-pair-trace/v1", status = "CandidateOnly",
                pinsSha256 = pin, vectorsSha256 = vectorsPin, pins.RequestSha256, pins.SnapshotSha256,
                pins.BirCheckpointSha256, pins.BirSha256,
                shared = new { pins = pins.Shared, shared.Invocation },
                separate = new { pins = pins.Separate, separate.Invocation },
                evidence, birHwir = "Matched", rtlSimulation = "NotRun", publication = "NotRun", verification = "NotRun"
            }, JsonSerializerOptions.Web));
        }
        return new(CompilerOutcome.CandidateOnly, JsonSerializer.Serialize(new
        {
            schema = "circuitweave.ram-guarded-pair/v1", status = "CandidateOnly", pinsSha256 = pin,
            pins.RequestSha256, pins.SnapshotSha256, pins.BirCheckpointSha256, pins.BirSha256,
            shared = new
            {
                pins = pins.Shared, shared.Invocation, shared.Row,
                accesses = shared.Saved.Allocation!.MemorySchedule!.Accesses
            },
            separate = new
            {
                pins = pins.Separate, separate.Invocation, separate.Row,
                accesses = separate.Saved.Allocation!.MemorySchedule!.Accesses
            },
            dependencies = shared.Saved.Allocation!.MemorySchedule!.Dependencies,
            logicalEffects = "Matched", publication = "NotRun", verification = "NotRun"
        }, JsonSerializerOptions.Web));
    }

    private async Task<CSharpHlsCompileResponse> ExportGuardedRamCirctAsync(
        GuardedRamCirctSide shared, GuardedRamCirctSide separate, CSharpHlsRequestV2 request, string workspace,
        IReadOnlyDictionary<string, string> options, byte[] pairPinsBytes, string pairPin, string vectorsPin,
        string requestPin, string snapshotPin)
    {
        string mlirReportPin = options["--ram-circt-mlir-report-sha256"];
        var reportBytes = CpuWindowInspectCommand.ReadPinnedJson(options["--ram-circt-mlir-report"], mlirReportPin,
            GuardedRamRtlInspectCommand.MaximumPlanBytes, _token);
        var report = GuardedRamCirctInspectCommand.OpenReport(reportBytes, pairPinsBytes, pairPin, vectorsPin, _token);
        if (report.RequestSha256 != requestPin || report.SnapshotSha256 != snapshotPin)
            throw new InvalidDataException("FG14-GUARDED-SV: Request or snapshot differs from the inspected pair.");
        string executable = options["--clocked-firtool"];
        if (!OperatingSystem.IsLinux() || executable == "/" || !ClockedParityObservation.CanonicalLinuxPath(executable) ||
            request.Toolchain.CirctExecutablePath != executable ||
            request.Toolchain.CirctExecutableSha256 != CirctScalarCandidateEmitter.QualifiedExecutableSha256)
            throw new InvalidDataException("FG14-GUARDED-SV: Expected the qualified Linux firtool pinned in the request.");
        workspace = HardwareBuildSessionFactory.RequireCanonicalDirectory(workspace);
        string imagePin = options["--producer-image-sha256"], sourcePin = options["--producer-source-snapshot-sha256"];
        if (!ExternalSimulationDigests.IsSha256(imagePin) || !ExternalSimulationDigests.IsSha256(sourcePin))
            throw new InvalidDataException("FG14-GUARDED-SV: Invalid producer pins.");

        var backend = new HardwareBackendOptions("circt-cli", "", null, new Dictionary<string, string>());
        var lowerer = new CirctMlirLowerer();
        void Check(GuardedRamCirctSide candidate, GuardedRamCirctInspectCommand.Side inspected)
        {
            var mlir = lowerer.LowerToMlir(candidate.Design, backend, _token);
            if (candidate.Candidate.HwirSha256 != inspected.Hwir || candidate.Candidate.RtlSha256 != inspected.Rtl ||
                mlir.ContentDigest != inspected.MlirSha || mlir.Text != inspected.MlirText)
                throw new InvalidDataException("FG14-GUARDED-SV: Current candidate differs from the inspected physical side.");
        }

        // Recreate both candidates before allowing either firtool invocation.
        Check(shared, report.Shared);
        Check(separate, report.Separate);

        async Task<JsonNode> Export(string name, GuardedRamCirctSide side, GuardedRamCirctInspectCommand.Side inspected)
        {
            var expected = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["--clocked-firtool"] = executable,
                ["--expected-hwir-sha256"] = inspected.Hwir,
                ["--expected-mlir-sha256"] = inspected.MlirSha
            };
            void Bind(JsonObject output) => output["guardedRam"] = JsonSerializer.SerializeToNode(new
            {
                schema = "circuitweave.ram-guarded-circt-context/v1", side = name,
                mlirReportSha256 = mlirReportPin, pairPinsSha256 = pairPin, vectorsSha256 = vectorsPin
            }, JsonSerializerOptions.Web);
            string output = await ClockedResultAsync(side.Result, side.Candidate, request, requestPin, snapshotPin,
                imagePin, sourcePin, workspace, expected, true, true, Bind, _token).ConfigureAwait(false);
            return JsonNode.Parse(output) ?? throw new InvalidDataException("FG14-GUARDED-SV: Missing audited clocked export.");
        }

        var sharedExport = await Export("shared", shared, report.Shared).ConfigureAwait(false);
        var separateExport = await Export("separate", separate, report.Separate).ConfigureAwait(false);
        using var buffer = new BoundedCaptureStream(GuardedRamRtlInspectCommand.MaximumPlanBytes, _token);
        JsonSerializer.Serialize(buffer, new
        {
            schema = "circuitweave.ram-guarded-pair-circt-sv/v1", status = "CandidateOnly",
            mlirReportSha256 = mlirReportPin, pinsSha256 = pairPin, vectorsSha256 = vectorsPin,
            requestSha256 = requestPin, snapshotSha256 = snapshotPin,
            producerImageSha256 = imagePin, producerSourceSnapshotSha256 = sourcePin,
            shared = sharedExport, separate = separateExport, rtlSimulation = "NotRun", publication = "NotRun"
        }, JsonSerializerOptions.Web);
        using var bundle = JsonDocument.Parse(buffer.GetBuffer().AsMemory(0, checked((int)buffer.Length)));
        GuardedRamCirctInspectCommand.ValidateSvBundle(bundle.RootElement, report, mlirReportPin, pairPin, vectorsPin, _token);
        _token.ThrowIfCancellationRequested();
        return new(CompilerOutcome.CandidateOnly, Encoding.UTF8.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length)));
    }
}
