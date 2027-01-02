using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>Replays retained typed boundaries without issuing source admission authority.</summary>
    public static ImmutableArray<CpuWindowFrame> ReplayRetainedCpuWindowBir(CpuWindowPlan plan,
        ReadOnlyMemory<byte> initialImage, ReadOnlyMemory<byte> stepSource,
        ImmutableArray<ImmutableArray<byte>> canonicalFrames, ImmutableArray<ImmutableArray<byte>> effectMaps,
        string expectedTraceSha256, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            static void Require(bool condition, string reason)
            {
                if (!condition) throw new InvalidDataException("CPU window BIR replay: " + reason);
            }
            static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
            Require(plan is not null && initialImage.Length == 65536 && !stepSource.IsEmpty &&
                stepSource.Length <= 16777216 && !canonicalFrames.IsDefault && !effectMaps.IsDefault &&
                !plan.Frames.IsDefault && plan.Frames.Length is >= 2 and <= 64 &&
                canonicalFrames.Length == plan.Frames.Length && effectMaps.Length == plan.Frames.Length &&
                !plan.Schedules.IsDefault && plan.Schedules.Length == plan.Frames.Length, "invalid input envelope.");
            Require(CpuWindowPlan.ExpectationDigest(plan.AttemptId, plan.Frames) == expectedTraceSha256,
                "independently retained trace pin differs.");
            _ = plan.CertifyDispatch(token);
            byte[] image = initialImage.ToArray();
            byte[] source = stepSource.ToArray();
            string sourceSha = Sha(source);
            string? sourceRegion = null, backingRegion = null, stepSymbol = null, processSymbol = null;
            bool mixed = plan.Frames.Any(frame => frame.IsCma());
            BehavioralMemoryOrigin? staFetch = null;
            var observed = ImmutableArray.CreateBuilder<CpuWindowFrame>(plan.Frames.Length);
            for (int i = 0; i < plan.Frames.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var frame = plan.Frames[i];
                Require(!canonicalFrames[i].IsDefaultOrEmpty && canonicalFrames[i].Length <= 16777216 &&
                    !effectMaps[i].IsDefault && effectMaps[i].Length <= 65536, $"invalid artifacts at {i}.");
                byte[] bir = canonicalFrames[i].ToArray();
                byte[] map = effectMaps[i].ToArray();
                string birSha = Sha(bir), imageSha = Sha(image);
                Require(frame.SourceSha256 == sourceSha && frame.CanonicalBirSha256 == birSha &&
                    frame.InitialImageSha256 == imageSha &&
                    (i == 0 || frame.ProgramCounter == observed[i - 1].NextPc &&
                        frame.Accumulator == (observed[i - 1].NextAccumulator ?? observed[i - 1].Accumulator)),
                    $"artifact, image or accumulator lineage differs at {i}.");
                if (frame.IsCma())
                {
                    Require(i > 0 && stepSymbol is not null && staFetch is not null && plan.Schedules[i] is null && map.Length == 0 &&
                        frame.EffectMapSha256 is null && image[frame.ProgramCounter] == 0x2F &&
                        frame.Reads.Length == 1 && frame.Reads[0] == new StaOracleRead(frame.ProgramCounter, 0x2F) &&
                        frame.Write is null && frame.Cycles == 4 &&
                        frame.NextPc == unchecked((ushort)(frame.ProgramCounter + 1)) &&
                        frame.ResultImageSha256 == imageSha && frame.NextAccumulator is not null,
                        $"invalid CMA at {i}.");
                    var cma = CmaStepBir.ReplayCanonical(bir, stepSymbol, staFetch,
                        frame.ProgramCounter, frame.Accumulator, image, token);
                    Require(frame.NextAccumulator == cma.NextAccumulator && frame.NextPc == cma.NextPc &&
                        frame.Cycles == cma.Cycles && frame.ResultImageSha256 == imageSha,
                        $"typed CMA transition differs at {i}.");
                    observed.Add(frame with { Reads = [new StaOracleRead(frame.ProgramCounter, 0x2F)], Write = null,
                        NextPc = cma.NextPc, NextAccumulator = cma.NextAccumulator, Cycles = cma.Cycles,
                        ResultImageSha256 = imageSha });
                }
                else if (frame.Write is not null)
                {
                    Require(plan.Schedules[i]?.Problem.BirIntent is { }, $"missing STA intent at {i}.");
                    var schedule = plan.Schedules[i]!;
                    var intent = schedule.Problem.BirIntent!;
                    Require(schedule.Problem.MemoryPorts is [var memoryPort] &&
                        schedule.Problem.Resources.SingleOrDefault(r => r.Id == memoryPort.ResourceId) is { } memoryResource &&
                        schedule.CheckMemoryCalendar(intent, memoryPort, memoryResource.IssueIntervalCycles,
                            0, memoryPort.ReadLatencyCycles + 1).Feasible, $"invalid STA calendar at {i}.");
                    stepSymbol ??= intent.ExactSymbol;
                    Require(stepSymbol == intent.ExactSymbol && intent.TypedBodyDigest == birSha &&
                        frame.EffectMapSha256 == Sha(map), $"STA identity differs at {i}.");
                    var boundary = MemoryBoundaryCheckpointCodec.Decode(bir, token);
                    processSymbol ??= boundary.ExactSymbol;
                    Require(boundary.ExactSymbol == processSymbol, $"ProcessOp symbol differs at {i}.");
                    var mapping = MapSharedAddress(boundary, token);
                    Require(mapping.BirSha256 == birSha && boundary.MemoryTargets is [var region] &&
                        region.InitialElements.Length == image.Length &&
                        region.InitialElements.SequenceEqual(image.Select(b => (ulong)b)), $"STA image differs at {i}.");
                    using var json = JsonDocument.Parse(map, new JsonDocumentOptions { MaxDepth = 4 });
                    string? selected = json.RootElement.GetProperty("sourceRegionId").GetString();
                    Require(!string.IsNullOrWhiteSpace(selected), "missing source region.");
                    var projection = ProjectStepMemoryBir(boundary, selected!, frame.ProgramCounter, image);
                    if (mixed)
                    {
                        var origin = boundary.MemoryOperations[0].Origin;
                        staFetch ??= origin;
                        Require(origin is not null && origin == staFetch, $"STA opcode fetch origin differs at {i}.");
                    }
                    Require(StepEffectMapDraftJoin.Matches(map, projection, birSha, token) &&
                        (sourceRegion is null || sourceRegion == projection.SourceRegionId &&
                            backingRegion == projection.BackingRegionId), $"effect map or backing differs at {i}.");
                    sourceRegion ??= projection.SourceRegionId;
                    backingRegion ??= projection.BackingRegionId;
                    Require(TryProducePreparedProcessOpReaderResult(boundary, frame.ProgramCounter, frame.Accumulator,
                        image, bir, birSha, out var result, out _, token) && result is not null, $"ProcessOp refused at {i}.");
                    var r = result!;
                    var retirement = new StepRetirement(r.NextPc, r.Cycles, r.NextMemory, r.Reads, r.Write, projection);
                    Require(ValidateStaRetirement(retirement, frame.ProgramCounter, frame.Accumulator, image, token) is null,
                        $"invalid STA retirement at {i}.");
                    var observation = new PinnedStaObservation(plan.AttemptId, birSha, imageSha,
                        frame.ProgramCounter, frame.Accumulator, r.Reads.Select(v => new StaOracleRead(v.Address, v.Value)).ToImmutableArray(),
                        [new StaOracleWrite(r.Write.Address, r.Write.Value)], r.NextPc, r.Cycles, Sha(r.NextMemory.AsSpan()))
                    { SourceSha256 = sourceSha, EffectMapSha256 = Sha(map) };
                    var oracle = PinnedStaOracle.Evaluate(plan.AttemptId, bir, birSha, image, imageSha,
                        frame.ProgramCounter, frame.Accumulator, source, sourceSha, map, Sha(map), token);
                    if (i == 0) ClockedStaReplay.RequireSemVector(oracle, imageSha);
                    PinnedStaObservationComparer.RequireMatch(oracle, observation, token);
                    observed.Add(frame with { Reads = observation.Reads, Write = observation.Writes[0],
                        NextPc = r.NextPc, NextAccumulator = null, Cycles = r.Cycles,
                        ResultImageSha256 = observation.ResultImageSha256 });
                    image = r.NextMemory.ToArray();
                }
                else
                {
                    Require(i > 0 && stepSymbol is not null && processSymbol is not null &&
                        (!mixed || staFetch is not null) && plan.Schedules[i] is null && map.Length == 0 &&
                        frame.EffectMapSha256 is null && image[frame.ProgramCounter] == 0, $"invalid NOP at {i}.");
                    string text = Encoding.UTF8.GetString(bir);
                    string[] lines = text.Split('\n');
                    Require(Encoding.UTF8.GetBytes(text).AsSpan().SequenceEqual(bir) && !text.Contains('\r') &&
                        lines.Length == 11 && lines[0] == "circuitweave.fetch-only-bir/v1" &&
                        lines[1] == "opcode=0" && lines[2] == "fetch=1" && lines[3] == "write=0" &&
                        lines[4] == "pc_delta=1" && lines[5] == "cycles=4" && lines[6] == "step=" + stepSymbol &&
                        lines[7] == "process=" + processSymbol &&
                        lines[8].StartsWith("nop=M:", StringComparison.Ordinal) && lines[8].Length > "nop=M:".Length &&
                        !lines[8].Any(c => char.IsWhiteSpace(c) || char.IsControl(c)) &&
                        lines[9] == "source=" + sourceSha && lines[10] == "", $"noncanonical NOP at {i}.");
                    observed.Add(frame with { Reads = [new StaOracleRead(frame.ProgramCounter, 0)], Write = null,
                        NextPc = unchecked((ushort)(frame.ProgramCounter + 1)), NextAccumulator = null,
                        Cycles = 4, ResultImageSha256 = imageSha });
                }
            }
            var trace = observed.MoveToImmutable();
            Require(CpuWindowPlan.ExpectationDigest(plan.AttemptId, trace) == expectedTraceSha256,
                "recomputed architectural trace differs.");
            token.ThrowIfCancellationRequested();
            return trace;
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is VerificationRefusal or JsonException or ArgumentException or
            FormatException or InvalidOperationException or OverflowException or KeyNotFoundException)
        { throw new InvalidDataException("CPU window BIR replay refused.", ex); }
    }
}
