using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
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

    private async Task<CSharpHlsCompileResponse> ReplayGuardedRamPairAsync(HardwareCompiler domain,
        HardwareMemoryBirRequest memory, CompilerStageStore store, string path, string pin,
        string requestSha256, string snapshotSha256, string? vectorsPath, string? vectorsPin, bool rtlPlan)
    {
        byte[] bytes = CpuWindowInspectCommand.ReadPinnedJson(path, pin, 32 * 1024, _token);
        Require((vectorsPath is null) == (vectorsPin is null), "Guarded trace requires a vectors file and its pin.");
        byte[]? vectors = vectorsPath is null ? null :
            CpuWindowInspectCommand.ReadPinnedJson(vectorsPath, vectorsPin!, GuardedRamTrace.MaximumBytes, _token);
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

        async Task<(MemoryBirCheckpointResult Saved, RamStructuralRow Row, Guid Invocation, RamHwirTrace? Trace, GuardedRamRtlPlan? RtlPlan)> Replay(string selection, GuardedRamSidePins side)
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
            Require(candidate.HwirSha256 == side.HwirSha256 && Sha(candidate.CopyHwir()) == side.HwirSha256 &&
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
            GuardedRamRtlPlan? plan = rtlPlan
                ? new(design.Design.Modules.Single(), rtl!, candidate.TransactionTiming ??
                    throw new InvalidDataException("FG14-GUARDED-PLAN: Missing transaction timing."))
                : null;
            return (saved, row, result.Invocation, vectors is null ? null : new RamHwirTrace(result), plan);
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
            if (rtlPlan)
            {
                using var buffer = new BoundedCaptureStream(GuardedRamRtlInspectCommand.MaximumPlanBytes, _token);
                JsonSerializer.Serialize(buffer, new
                {
                    schema = "circuitweave.ram-guarded-pair-rtl-plan/v1", status = "CandidateOnly",
                    pinsSha256 = pin, vectorsSha256 = vectorsPin, pins.RequestSha256, pins.SnapshotSha256,
                    pins.BirCheckpointSha256, pins.BirSha256, evidence,
                    shared = new { pins = pins.Shared, shared.Invocation, simulation = shared.RtlPlan!.Describe() },
                    separate = new { pins = pins.Separate, separate.Invocation, simulation = separate.RtlPlan!.Describe() },
                    observationScope = "return-valid", rtlSimulation = "NotRun", publication = "NotRun"
                }, JsonSerializerOptions.Web);
                string report = Encoding.UTF8.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length));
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
}
