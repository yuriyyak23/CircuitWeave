using System.Collections.Immutable;
using System.Security.Cryptography;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>Replays a bounded sequence of pinned normal instructions without resetting the graph.</summary>
public static class ClockedCpuWindowReplay
{
    public static ImmutableArray<ClockedWindowRetirement> Observe(ClockedStateEvaluator graph,
        ImmutableArray<ClockedStaReplayInputs> calendars, CpuWindowPlan plan,
        ReadOnlyMemory<byte> initialImage, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (graph is null || plan is null || plan.AttemptId == Guid.Empty ||
            string.IsNullOrWhiteSpace(plan.SemanticId) || initialImage.Length != 65_536 ||
            plan.Frames.IsDefault || plan.Frames.Length is < 2 or > 64 ||
            plan.Schedules.IsDefault || plan.Schedules.Length != plan.Frames.Length ||
            calendars.IsDefault || calendars.Length != plan.Frames.Length)
            throw Refuse("A window requires one attempt, 2 through 64 explicit frames and matching calendars.");

        _ = plan.SemanticId;
        byte[] image = initialImage.ToArray();
        ImmutableDictionary<string, ulong>? state = null;
        var retirements = ImmutableArray.CreateBuilder<ClockedWindowRetirement>(plan.Frames.Length);
        ClockedStaReplayInputs? first = calendars[0];
        if (first is null) throw Refuse("The first readiness calendar is missing.");

        for (int i = 0; i < plan.Frames.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            CpuWindowFrame frame = plan.Frames[i];
            ClockedStaReplayInputs inputs = calendars[i];
            if (frame is null || inputs is null || frame.AttemptId != plan.AttemptId ||
                inputs.AttemptId != plan.AttemptId || frame.Ordinal != i ||
                inputs.HwirSha256 != graph.HwirSha256 || inputs.HwirSha256 != first.HwirSha256 ||
                inputs.TickSourceSha256 != first.TickSourceSha256 || inputs.Registers != first.Registers ||
                inputs.StackPointer != first.StackPointer || frame.Accumulator != (byte)(inputs.Registers >> 56) ||
                inputs.FetchReady.IsDefault || inputs.MemoryReady.IsDefault ||
                inputs.FetchReady.Length is < 1 or > 256 || inputs.FetchReady.Length != inputs.MemoryReady.Length ||
                frame.InitialImageSha256 != Digest(image) ||
                (i > 0 && frame.ProgramCounter != plan.Frames[i - 1].NextPc))
                throw Refuse($"Frame {i} does not continue the same attempt, state, image and readiness profile.");

            byte opcode = image[frame.ProgramCounter];
            if ((i == 0 && opcode != 0x32) || opcode is not (0x32 or 0x00) ||
                frame.Reads.IsDefaultOrEmpty || frame.Reads[0] != new StaOracleRead(frame.ProgramCounter, opcode))
                throw Refuse($"Frame {i} fetch differs from the approved STA/NOP sequence.");

            ImmutableArray<ClockedStaBusSample> bus;
            int edges;
            if (opcode == 0x32)
            {
                if (plan.Schedules[i] is not { } schedule)
                    throw Refuse($"STA frame {i} has no explicit schedule.");
                ValidateSchedule(schedule);
                var result = state is null
                    ? ClockedStaReplay.Observe(graph, inputs, frame.AsSta(), image, token)
                    : ClockedStaReplay.Continue(graph, inputs, frame.AsSta(), image, state, token);
                state = result.FinalState;
                bus = result.Bus;
                edges = result.EnabledEdges;
            }
            else
            {
                if (plan.Schedules[i] is not null)
                    throw Refuse($"NOP frame {i} must have no STA schedule.");
                var result = ClockedStaReplay.ContinueNop(graph, inputs, frame, image, state, token);
                state = result.FinalState;
                bus = result.Bus;
                edges = result.EnabledEdges;
            }

            // Commit only accepted bus effects to the next version of the private image.
            int reads = 0, writes = 0, previousBusEdge = -1;
            if (bus.IsDefault || state is null || edges < 1 || edges > inputs.FetchReady.Length)
                throw Refuse($"Frame {i} returned an invalid trace.");
            foreach (ClockedStaBusSample sample in bus)
            {
                token.ThrowIfCancellationRequested();
                if (sample is null || sample.Edge < 0 || sample.Edge >= edges || sample.Edge <= previousBusEdge)
                    throw Refuse($"Frame {i} has an invalid or out-of-order bus sample.");
                previousBusEdge = sample.Edge;
                if (!sample.Accepted) continue;
                if (sample.Fetch == sample.Request)
                    throw Refuse($"Frame {i} has ambiguous bus ownership.");
                if (sample.Write)
                {
                    if (sample.Fetch || ++writes != 1 || frame.Write != new StaOracleWrite(sample.Address, sample.Data))
                        throw Refuse($"Frame {i} has an unexpected accepted write.");
                    image[sample.Address] = sample.Data;
                }
                else
                {
                    if (reads >= frame.Reads.Length || frame.Reads[reads] != new StaOracleRead(sample.Address, sample.Data) ||
                        image[sample.Address] != sample.Data)
                        throw Refuse($"Frame {i} has an unexpected accepted read.");
                    reads++;
                }
            }
            if (reads != frame.Reads.Length || writes != (frame.Write is null ? 0 : 1) ||
                Digest(image) != frame.ResultImageSha256)
                throw Refuse($"Frame {i} effects or result image differ from the approved expectation.");
            retirements.Add(new(i, state, bus, edges));
        }
        token.ThrowIfCancellationRequested();
        return retirements.ToImmutable();
    }

    private static void ValidateSchedule(Scheduling.StepStaScheduleV1 schedule)
    {
        if (schedule.Problem is null || schedule.Certificate is null ||
            schedule.Problem.MemoryPorts.IsDefault || schedule.Problem.MemoryPorts.Length != 1 ||
            schedule.Problem.MemoryPorts[0] is not { ResourceId: "memory" } memory ||
            schedule.Problem.Resources.IsDefault)
            throw Refuse("STA schedule lacks its explicit memory profile.");
        var memoryResources = schedule.Problem.Resources.Where(r => r is not null && r.Id == "memory").ToArray();
        if (memoryResources.Length != 1)
            throw Refuse("STA schedule lacks its unique memory issue interval.");
        var check = schedule.CheckMemoryCalendar(schedule.Problem.BirIntent, memory,
            memoryResources[0].IssueIntervalCycles, 0, memory.ReadLatencyCycles + 1);
        if (!check.Feasible)
            throw Refuse("STA schedule is invalid. " + check.Refusal);
    }

    private static string Digest(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
    private static VerificationRefusal Refuse(string reason) => new("HWV1040", reason);
}
