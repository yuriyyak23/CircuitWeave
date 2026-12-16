using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

public sealed record HardwareVariantRequest(HardwareScheduleRequest Constraints,
    string ModuleName, string SemanticContract, string SnapshotSha256, string Target, string Toolchain,
    string Policy, bool EmitRtl, ScheduleCertificate? Certificate, bool DedicatedForwarding = false);

public sealed record ScheduledValueBinding(string LogicalValueId, string OperationId, string HwirNode,
    ImmutableArray<string> ForwardingRegisters, ScheduleAssignment Assignment);

public sealed record HardwareVariantResult(Guid Invocation, string RequestSha256, CompilerStageGraph Stages,
    CompilerOutcome Outcome, ImmutableArray<HwDiagnostic> Diagnostics, ClockedCandidate? Candidate,
    ScheduleCertificate? Certificate, ImmutableArray<ScheduledRootBinding> Roots, ImmutableArray<ScheduledValueBinding> Values)
{
    public string? ArchitectureId => Stages.Keys.SingleOrDefault(k => k.Step == CompilerStep.Architecture)?.Digest;
}

/// <summary>One analyzed root set can feed multiple independent fixed-II physical implementations.</summary>
public sealed class HardwareVariantCompiler(HardwareSchedulingStages scheduling,
    HardwareClockedCompilation clocked,
    Func<ScheduleProblemInput, CancellationToken, Task<ScheduleCertificate>>? solve)
{
    public async Task<HardwareVariantResult> CompileAsync(HardwareSemanticGraph graph,
        HardwareVariantRequest request, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var invocation = Guid.NewGuid();
        var c = request.Constraints;
        var stages = new CompilerStageGraph([]);
        HardwareVariantResult Refused(IEnumerable<HwDiagnostic> errors) =>
            new(invocation, c.RequestSha256, stages, CompilerOutcome.Refused, [.. errors], null, null, [], []);
        try
        {
            static bool Name(string s) => s is { Length: > 0 and <= 128 } &&
                (char.IsAsciiLetter(s[0]) || s[0] == '_') && s.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_');
            static bool Bits(string s) => s is { Length: > 0 and <= 64 } && s.All(ch => ch is '0' or '1');
            static bool Pin(string s) => s is { Length: 64 } && s.All(char.IsAsciiHexDigit);
            if (!Pin(request.SnapshotSha256) || !Pin(c.RequestSha256) ||
                string.IsNullOrWhiteSpace(request.SemanticContract) || string.IsNullOrWhiteSpace(request.ModuleName) ||
                string.IsNullOrWhiteSpace(request.Target) || string.IsNullOrWhiteSpace(request.Toolchain) ||
                string.IsNullOrWhiteSpace(request.Policy) || c.Timing.IsDefaultOrEmpty || c.Resources.IsDefaultOrEmpty ||
                c.Timing.Length > 128 || c.Resources.Length > 32 || c.AdditionalResults.IsDefault ||
                c.AdditionalResults.Length > 15 || c.Timing.Any(t => t is null) || c.Resources.Any(r => r is null) ||
                c.AdditionalResults.Any(r => r is null || !Name(r.OutputPort) || !Bits(r.ResetBits)) ||
                !Name(request.ModuleName) || !Name(c.ClockPort) || !Name(c.ResetPort) || !Name(c.EnablePort) ||
                !Bits(c.OutputResetBits) || c.PeriodPicoseconds <= 0 ||
                (request.Certificate is null) == (solve is null))
                throw new InvalidDataException("Expected pinned inputs, complete variant context and one schedule source.");
            stages = stages.Add(CompilerStep.Semantic, new { graph.InputsId, request.SnapshotSha256, graph.SemanticId,
                request.SemanticContract, request.Toolchain, request.Policy })
                .Add(CompilerStep.Bir, new { graph.BirId, Execution = "pure-straight-line/v1" }, CompilerStep.Semantic);

            var clock = new HwSequentialClockIntent(request.ModuleName, c.ClockPort, HwClockEdge.Rising,
                new(c.ResetPort, HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, c.OutputResetBits), c.EnablePort, null);
            stages = stages.Add(CompilerStep.Architecture, new { request.Target, Model = HwClockedProfiles.FixedPipeline,
                Clock = clock, request.DedicatedForwarding, c.PeriodPicoseconds, c.Timing, c.Resources, c.AdditionalResults, graph.Roots },
                CompilerStep.Bir);
            var prepared = await graph.PrepareAsync(scheduling, c, stages.Keys[^1], token).ConfigureAwait(false);
            var certificate = request.Certificate ?? await solve!(prepared.Problem, token).ConfigureAwait(false);
            if (certificate is null || certificate.Assignments.IsDefaultOrEmpty ||
                certificate.Assignments.Length > 128 || certificate.Assignments.Any(a => a is null))
                throw new InvalidDataException("Missing or oversized schedule certificate.");
            token.ThrowIfCancellationRequested();
            var plan = FixedPipelinePlan.Build(prepared.Design.Modules.Single(), prepared.Projection,
                prepared.Problem, certificate, clock, new(prepared.Names, StringComparer.Ordinal), token, prepared.Resets, request.DedicatedForwarding);
            stages = stages.Add(CompilerStep.Schedule, new { certificate.ProblemDigest, certificate.Assignments },
                CompilerStep.Architecture);
            var validation = FixedPipelinePlan.Emit(plan, prepared.Design, clock, request.SemanticContract, false, token);
            var compiled = await clocked.CompileAsync(new(validation, request.EmitRtl), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (compiled.Candidate is not { } candidate) return Refused(compiled.Diagnostics);
            stages = stages.Add(CompilerStep.Hwir, new { candidate.HwirSha256, plan.LatencyCycles }, CompilerStep.Schedule);
            if (candidate.RtlSha256 is not null)
                stages = stages.Add(CompilerStep.Rtl, new { candidate.RtlSha256, request.Target, request.Toolchain },
                    CompilerStep.Hwir);
            var assignments = certificate.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
            var registers = plan.Registers.ToLookup(r => r.SourceValue, StringComparer.Ordinal);
            var values = prepared.Projection.Operations.Select(op => new ScheduledValueBinding(
                CompilerStageGraph.Hash("logical-value", new { graph.BirId, op.ResultValueId }),
                op.OperationId, op.ResultValueId,
                [.. registers[op.ResultValueId].OrderBy(r => r.Boundary).Select(r => r.Register.Id)],
                assignments[op.OperationId])).ToImmutableArray();
            return new(invocation, c.RequestSha256, stages, CompilerOutcome.CandidateOnly, compiled.Diagnostics,
                candidate, certificate, prepared.Roots, values);
        }
        catch (InvalidDataException error)
        {
            return Refused([new("HWI0304", HwDiagnosticSeverity.Error, error.Message)]);
        }
    }
}
