using System.Collections.Immutable;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

public sealed record HardwareVariantRequest(HardwareScheduleRequest Constraints,
    string ModuleName, string SemanticContract, string SnapshotSha256, HwTargetDescription Target,
    string ProducerImageSha256, string ProducerSourceSnapshotSha256,
    string Policy, bool EmitRtl, ScheduleCertificate? Certificate, bool DedicatedForwarding = false, CompilerStep? StopAfter = null);

public sealed record ScheduledValueBinding(string LogicalValueId, string OperationId, string HwirNode,
    ImmutableArray<string> ForwardingRegisters, ScheduleAssignment Assignment, HwSourceOrigin? LogicalOrigin);

public sealed record HardwareVariantResult(CompilerStageGraph Stages,
    ClockedCandidate? Candidate,
    ScheduleCertificate? Certificate, ImmutableArray<ScheduledRootBinding> Roots, ImmutableArray<ScheduledValueBinding> Values)
{
    public ImmutableArray<ConditionalUnitBinding> ConditionalUnits { get; internal init; } = [];
    public int? ForwardingRegisters { get; internal init; }
    public string? ArchitectureId => Stages.Keys.SingleOrDefault(k => k.Step == CompilerStep.Architecture)?.Digest;
}

/// <summary>One analyzed root set can feed multiple independent fixed-II physical implementations.</summary>
public sealed class HardwareVariantCompiler(HardwareSchedulingStages scheduling,
    HardwareClockedCompilation clocked,
    Func<ScheduleProblemInput, CancellationToken, Task<ScheduleCertificate>>? solve,
    ScheduleStageStore? store = null, string? resumeScheduleSha256 = null,
    string? expectedRequest = null, string? expectedSnapshot = null)
{
    public async IAsyncEnumerable<CompilationResult<HardwareVariantResult>> CompileVariantsAsync(
        HardwareSemanticGraph graph, ImmutableArray<HardwareVariantRequest> variants,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default)
    {
        if (variants.IsDefaultOrEmpty || variants.Length > 64 || variants.Any(v => v is null ||
            v.SemanticContract != variants[0].SemanticContract || v.SnapshotSha256 != graph.InputsId))
            throw new InvalidDataException("A variant set requires one pinned semantic graph and at most 64 variants.");
        foreach (var variant in variants)
        {
            token.ThrowIfCancellationRequested();
            yield return await CompileAsync(graph, variant, token).ConfigureAwait(false);
        }
    }

    public async Task<CompilationResult<HardwareVariantResult>> CompileAsync(HardwareSemanticGraph graph,
        HardwareVariantRequest request, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        var invocation = Guid.NewGuid();
        var c = request.Constraints;
        var stages = new CompilerStageGraph([]);
        CompilationResult<HardwareVariantResult> Refused(IEnumerable<HwDiagnostic> errors) =>
            new(invocation, c.RequestSha256, graph.InputsId, null, CompilerOutcome.Refused, [.. errors],
                Status(stages, refused: true), [], null, new(stages, null, null, [], []));
        CompilationResult<HardwareVariantResult> Partial(ScheduleCertificate? certificate = null,
            ImmutableArray<ScheduledRootBinding> roots = default, ImmutableArray<ConditionalUnitBinding> units = default) =>
            new(invocation, c.RequestSha256, graph.InputsId, null, CompilerOutcome.CandidateOnly, [],
                Status(stages, refused: false), [], null, new(stages, null, certificate, roots.IsDefault ? [] : roots, []) { ConditionalUnits = units.IsDefault ? [] : units });
        try
        {
            static bool Name(string s) => s is { Length: > 0 and <= 128 } &&
                (char.IsAsciiLetter(s[0]) || s[0] == '_') && s.All(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_');
            static bool Bits(string s) => s is { Length: > 0 and <= 64 } && s.All(ch => ch is '0' or '1');
            static bool Pin(string s) => s is { Length: 64 } && s.All(char.IsAsciiHexDigit);
            if (expectedRequest is not null && c.RequestSha256 != expectedRequest ||
                expectedSnapshot is not null && graph.InputsId != expectedSnapshot ||
                !Pin(request.SnapshotSha256) || request.SnapshotSha256 != graph.InputsId || !Pin(c.RequestSha256) ||
                string.IsNullOrWhiteSpace(request.SemanticContract) || request.SemanticContract != graph.SemanticContract ||
                string.IsNullOrWhiteSpace(request.ModuleName) ||
                request.Target is null || string.IsNullOrWhiteSpace(request.Target.Name) ||
                string.IsNullOrWhiteSpace(request.Target.Family) || string.IsNullOrWhiteSpace(request.Target.Backend) ||
                request.Target.ToolchainDigest is { } backend && !Pin(backend) ||
                !Pin(request.ProducerImageSha256) || !Pin(request.ProducerSourceSnapshotSha256) ||
                request.Policy != "CandidateOnly" || c.Timing.IsDefaultOrEmpty || c.Resources.IsDefaultOrEmpty ||
                c.Timing.Length > 128 || c.Resources.Length > 32 || c.AdditionalResults.IsDefault ||
                c.AdditionalResults.Length > 15 || c.Timing.Any(t => t is null) || c.Resources.Any(r => r is null) ||
                c.AdditionalResults.Any(r => r is null || !Name(r.OutputPort) || !Bits(r.ResetBits)) ||
                !Name(request.ModuleName) || !Name(c.ClockPort) || !Name(c.ResetPort) || !Name(c.EnablePort) ||
                !Bits(c.OutputResetBits) || c.PeriodPicoseconds <= 0 ||
                request.StopAfter is not (null or CompilerStep.Bir or CompilerStep.Architecture or
                    CompilerStep.Schedule or CompilerStep.Hwir or CompilerStep.Rtl) ||
                request.StopAfter == CompilerStep.Rtl && !request.EmitRtl ||
                request.StopAfter is not (CompilerStep.Bir or CompilerStep.Architecture) &&
                    request.Certificate is null && solve is null && resumeScheduleSha256 is null ||
                request.Certificate is not null && solve is not null ||
                resumeScheduleSha256 is not null && (store is null || solve is not null || request.Certificate is not null ||
                    !Pin(resumeScheduleSha256) || request.StopAfter is CompilerStep.Bir or CompilerStep.Architecture))
                throw new InvalidDataException("Expected pinned inputs, complete variant context and one schedule source.");
            stages = stages.Add(CompilerStep.Semantic, new { graph.InputsId, request.SnapshotSha256, graph.SemanticId,
                request.SemanticContract, graph.Toolchain, Projection = "bounded-roslyn/v1", request.Policy })
                .Add(CompilerStep.Bir, new { graph.BirId, Execution = "pure-straight-line/v1" }, CompilerStep.Semantic);

            if (request.StopAfter == CompilerStep.Bir) return Partial();
            var clock = new HwSequentialClockIntent(request.ModuleName, c.ClockPort, HwClockEdge.Rising,
                new(c.ResetPort, HwResetKind.Synchronous, HwResetPolarity.ActiveHigh, c.OutputResetBits), c.EnablePort, null);
            var prepared = await graph.PrepareAsync(scheduling, c, stages.Keys[^1], token).ConfigureAwait(false);
            stages = stages.Add(CompilerStep.Architecture, new { request.Target, graph.ImplementationId, Model = HwClockedProfiles.FixedPipeline,
                Clock = clock, request.DedicatedForwarding, Sharing = "exact-same-cycle/v1", prepared.ConditionalUnits, c.PeriodPicoseconds,
                Timing = c.Timing.OrderBy(t => t.Signature, StringComparer.Ordinal),
                Resources = c.Resources.OrderBy(r => r.Id, StringComparer.Ordinal),
                c.AdditionalResults, prepared.Roots },
                CompilerStep.Bir);
            if (request.StopAfter == CompilerStep.Architecture) return Partial(roots: prepared.Roots, units: prepared.ConditionalUnits);
            var bir = stages.Keys.Single(k => k.Step == CompilerStep.Bir);
            var problemDigest = prepared.Problem.ComputeDigest();
            var certificate = resumeScheduleSha256 is null
                ? request.Certificate ?? await solve!(prepared.Problem, token).ConfigureAwait(false)
                : store!.Open(resumeScheduleSha256, bir.Digest, problemDigest, token);
            if (certificate is null || certificate.Assignments.IsDefaultOrEmpty ||
                certificate.Assignments.Length > 128 || certificate.Assignments.Any(a => a is null))
                throw new InvalidDataException("Missing or oversized schedule certificate.");
            token.ThrowIfCancellationRequested();
            var plan = FixedPipelinePlan.Build(prepared.Design.Modules.Single(), prepared.Projection,
                prepared.Problem, certificate, clock, new(prepared.Names, StringComparer.Ordinal), token, prepared.Resets, request.DedicatedForwarding);
            // Allocation affects materialization, not the feasibility of an unchanged problem.
            stages = stages.Add(CompilerStep.Schedule, new { problemDigest, request.Target,
                Model = "fixed-II1/v1", certificate.Assignments }, CompilerStep.Bir);
            var scheduleKey = stages.Keys[^1];
            if (resumeScheduleSha256 is not null && resumeScheduleSha256 != scheduleKey.Digest)
                throw new InvalidDataException("Reopened schedule belongs to another dependency graph.");
            if (store is not null && resumeScheduleSha256 is null)
                store.Retain(scheduleKey, certificate, token);
            if (request.StopAfter == CompilerStep.Schedule) return Partial(certificate, prepared.Roots, prepared.ConditionalUnits);
            var materialization = CompilerStageGraph.Hash("fixed-materialization/v1", new
            {
                Architecture = stages.Keys.Single(k => k.Step == CompilerStep.Architecture).Digest,
                Schedule = scheduleKey.Digest
            });
            var cached = graph.FindMaterialization(materialization);
            // Only admitted, privately owned HWIR is cached. The clocked stage revalidates
            // it on every use and invokes the current emitter independently.
            var reopened = cached?.OpenDesign();
            var validation = reopened is null
                ? FixedPipelinePlan.Emit(plan, prepared.Design, clock, request.SemanticContract, false, token)
                : new HwValidationResult(true, reopened, reopened.Diagnostics);
            var compiled = await clocked.CompileAsync(new(validation, request.EmitRtl && request.StopAfter != CompilerStep.Hwir), token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
            if (compiled.Candidate is not { } candidate)
            {
                if (compiled.Outcome != CompilerOutcome.BackendFailed) return Refused(compiled.Diagnostics);
                return Refused(compiled.Diagnostics) with
                {
                    Outcome = CompilerOutcome.BackendFailed,
                    Stages = Status(stages, refused: false, backendFailed: true)
                };
            }
            graph.RememberMaterialization(materialization, candidate, token);
            stages = stages.Add(CompilerStep.Hwir, new { candidate.HwirSha256, plan.LatencyCycles }, CompilerStep.Architecture, CompilerStep.Schedule);
            if (candidate.RtlSha256 is not null)
                stages = stages.Add(CompilerStep.Rtl, new { candidate.RtlSha256, request.Target, graph.Toolchain, request.ProducerImageSha256, request.ProducerSourceSnapshotSha256 },
                    CompilerStep.Hwir);
            var assignments = certificate.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
            var registers = plan.Registers.ToLookup(r => r.SourceValue, StringComparer.Ordinal);
            var origins = prepared.Design.Modules.Single().Nodes.ToDictionary(n => n.Id, n => n.Origin, StringComparer.Ordinal);
            var values = prepared.Projection.Operations.Select(op => new ScheduledValueBinding(
                CompilerStageGraph.Hash("logical-value", new { graph.BirId, op.ResultValueId }),
                op.OperationId, plan.PhysicalNode(op.ResultValueId),
                [.. registers[plan.PhysicalNode(op.ResultValueId)].OrderBy(r => r.Boundary).Select(r => r.Register.Id)],
                assignments[op.OperationId], origins[op.ResultValueId])).ToImmutableArray();
            var artifacts = ImmutableArray.CreateBuilder<CompilerArtifact>();
            artifacts.Add(new("transition-design", "HardwareIr", "transition.hwir.json",
                candidate.HwirLength, candidate.HwirSha256));
            if (candidate.RtlSha256 is { } rtl)
                artifacts.Add(new("transition-rtl", "SystemVerilog", "transition.sv", candidate.RtlLength, rtl));
            return new(invocation, c.RequestSha256, graph.InputsId, candidate.HwirSha256,
                CompilerOutcome.CandidateOnly, compiled.Diagnostics, Status(stages, refused: false),
                artifacts.ToImmutable(), null, new(stages, candidate, certificate, prepared.Roots, values) { ForwardingRegisters = plan.Registers.Length, ConditionalUnits = prepared.ConditionalUnits });
        }
        catch (InvalidDataException error)
        {
            return Refused([new("HWI0304", HwDiagnosticSeverity.Error, error.Message)]);
        }
    }

    private static ImmutableArray<CompilationStageRecord> Status(CompilerStageGraph stages, bool refused, bool backendFailed = false) =>
        [.. Enum.GetValues<CompilationStage>().Select(stage =>
        {
            var status = stage switch
            {
                CompilationStage.SourceAdmission or CompilationStage.SymbolResolution => CompilationStageStatus.Completed,
                CompilationStage.HardwareIrValidation when backendFailed || stages.Keys.Any(k => k.Step == CompilerStep.Hwir)
                    => CompilationStageStatus.Completed,
                CompilationStage.HardwareIrValidation when refused && stages.Keys.Any(k => k.Step == CompilerStep.Schedule)
                    => CompilationStageStatus.Refused,
                CompilationStage.RtlEmission when backendFailed => CompilationStageStatus.Refused,
                CompilationStage.RtlEmission when stages.Keys.Any(k => k.Step == CompilerStep.Rtl)
                    => CompilationStageStatus.Completed,
                _ => CompilationStageStatus.NotRun
            };
            return new CompilationStageRecord(stage, status, status == CompilationStageStatus.NotRun
                ? "No claim for this stage." : "Scheduled candidate only.");
        })];
}
