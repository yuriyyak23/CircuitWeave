using System.Collections.Immutable;
using System.Text.Json.Serialization;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;
using CircuitWeave.Backend.Circt;
using CircuitWeave.ToolBridge;
using Microsoft.CodeAnalysis.CSharp;

namespace CircuitWeave.Cli;

/// <summary>Exact canonical BIR bytes and any corresponding STA reader inputs.</summary>
public sealed record CpuWindowCapturedArtifact(byte[] CanonicalBir, StepMemorySemanticReaderPins? StorePins);

/// <summary>Independently pinned capture inputs for an ordered CPU window.</summary>
/// <remarks>An empty Artifacts array requests reconstruction against the independent frame digests.</remarks>
public sealed record CpuWindowCapturedInput(string SnapshotSha256, Guid AttemptId,
    HardwareBindingSource Step, HardwareBindingSource ProcessOp, HardwareBindingSource Sta, HardwareBindingSource? Nop,
    byte[] InitialImage, ImmutableArray<CpuWindowFrame> Frames, string ExpectationSha256,
    ImmutableArray<CpuWindowCapturedArtifact> Artifacts, CpuWindowTarget Target,
    string DedicatedHwirSha256, string SharedHwirSha256)
{
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public HardwareBindingSource? Cma { get; init; }
}

/// <summary>Exact candidate HWIR for review before an independent artifact pin is supplied.</summary>
public sealed record CpuWindowVariantPreview(string SemanticId, string HwirSha256,
    ImmutableArray<byte> Hwir, int EnabledEdges);

/// <summary>In-memory CPU comparison preview with no retained checkpoint.</summary>
public sealed record CpuWindowPairPreview(Guid AttemptId, string RequestSha256, string SnapshotSha256,
    string ExpectationSha256, CpuWindowVariantPreview Dedicated, CpuWindowVariantPreview Shared);

public sealed partial class CSharpHlsCompileService
{
    private sealed record BoundCpuWindowCapture(BoundedRoslynHardwareFrontend Frontend, HwToolchainIdentity Toolchain,
        HardwareBindingSource Step, HardwareBindingSource ProcessOp, HardwareBindingSource Sta, HardwareBindingSource? Nop,
        byte[] InitialImage, ImmutableArray<CpuWindowArtifact> Artifacts, CSharpHlsRequestV2 Request)
    {
        public HardwareBindingSource? Cma { get; init; }
    }

    private sealed record CpuCaptureSources(BoundedRoslynHardwareFrontend Frontend, HwToolchainIdentity Toolchain,
        HardwareBindingSource Step, HardwareBindingSource[] Callees)
    {
        internal required CSharpHlsRequestV2 Request { get; init; }
    }

    /// <summary>Connect the ordinary pinned C# request reader to the bounded CPU pair and its stage store.</summary>
    public static Task<CpuWindowCheckpointHandle> CompareAndRetainCapturedCpuWindowPairAsync(
        CompilerStageStore store, ReadOnlyMemory<byte> requestBytes, string expectedRequestSha256,
        CpuWindowCapturedInput input, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(store);
        ArgumentNullException.ThrowIfNull(input);
        if (!ExternalSimulationDigests.IsSha256(input.DedicatedHwirSha256) ||
            !ExternalSimulationDigests.IsSha256(input.SharedHwirSha256) ||
            input.DedicatedHwirSha256 == input.SharedHwirSha256)
            throw new VerificationRefusal("FG-CPU-WINDOW-CAPTURE-HWIR", "Retention requires independent HWIR pins for both distinct variants.");
        var bound = BindCpuWindowCapture(requestBytes, expectedRequestSha256, input, token);
        return CompareAndRetainScheduledCpuWindowPairAsync(store, bound.Frontend, bound.Step, bound.ProcessOp, bound.Sta, bound.Nop,
            bound.Toolchain, expectedRequestSha256, input.SnapshotSha256, input.AttemptId, bound.InitialImage,
            input.Frames, input.ExpectationSha256, bound.Artifacts, input.Target,
            input.DedicatedHwirSha256, input.SharedHwirSha256, token, bound.Cma);
    }

    /// <summary>Materialize and replay both HWIR candidates for independent review.</summary>
    public static CpuWindowPairPreview PreviewCapturedCpuWindowPair(ReadOnlyMemory<byte> requestBytes,
        string expectedRequestSha256, CpuWindowCapturedInput input, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(input);
        bool pinsAbsent = string.IsNullOrEmpty(input.DedicatedHwirSha256) && string.IsNullOrEmpty(input.SharedHwirSha256);
        if (!pinsAbsent && (!ExternalSimulationDigests.IsSha256(input.DedicatedHwirSha256) ||
            !ExternalSimulationDigests.IsSha256(input.SharedHwirSha256) ||
            input.DedicatedHwirSha256 == input.SharedHwirSha256))
            throw new VerificationRefusal("FG-CPU-WINDOW-CAPTURE-HWIR", "Preview accepts an empty pair or two distinct expected HWIR pins.");

        var bound = BindCpuWindowCapture(requestBytes, expectedRequestSha256, input, token);
        var first = bound.Frontend.ExtractPinnedCpuWindowPair(input.AttemptId, bound.Step, bound.ProcessOp,
            bound.Sta, bound.Nop, bound.InitialImage, input.Frames, input.ExpectationSha256, bound.Artifacts,
            input.Target, bound.Toolchain, out var firstPlan, out var second, out var secondPlan, token, bound.Cma);
        if (!first.Accepted || first.Validated is null || firstPlan is null ||
            second is not { Accepted: true, Validated: { } alternate } || secondPlan is null)
            throw new VerificationRefusal("FG-CPU-WINDOW-PREVIEW",
                first.Diagnostics.FirstOrDefault()?.Message ?? "CPU pair materialization refused.");

        CpuWindowVariantPreview Observe(HwValidatedDesign design, CpuWindowPlan plan, string expected)
        {
            token.ThrowIfCancellationRequested();
            byte[] bytes = new CanonicalHwirSerializer().Serialize(design);
            string sha = ExternalSimulationDigests.Sha256(bytes);
            if (bytes.Length is < 1 or > 8 * 1024 * 1024 || !pinsAbsent && sha != expected)
                throw new VerificationRefusal("FG-CPU-WINDOW-PREVIEW-HWIR", "The canonical candidate exceeds its budget or differs from its expected pin.");
            var graph = ClockedStateEvaluator.Open(bytes, sha, token);
            var frames = CpuWindowBusReplay.Observe(graph, plan, bound.InitialImage, token);
            if (CpuWindowPlan.ExpectationDigest(input.AttemptId, frames) != input.ExpectationSha256)
                throw new VerificationRefusal("FG-CPU-WINDOW-PREVIEW-TRACE", "Candidate replay differs from the independent CPU trace.");
            return new(plan.SemanticId, sha, ImmutableArray.CreateRange(bytes), plan.CertifyDispatch(token).EnabledEdges);
        }

        var a = Observe(first.Validated, firstPlan, input.DedicatedHwirSha256);
        var b = Observe(alternate, secondPlan, input.SharedHwirSha256);
        if (a.HwirSha256 == b.HwirSha256)
            throw new VerificationRefusal("FG-CPU-WINDOW-PREVIEW-HWIR", "CPU preview requires distinct variant artifacts.");
        return new(input.AttemptId, expectedRequestSha256, input.SnapshotSha256, input.ExpectationSha256, a, b);
    }

    internal static object PreviewCapturedLiveCpuStep(ReadOnlyMemory<byte> requestBytes,
        string expectedRequestSha256, CpuWindowCapturedInput input, CancellationToken token, string? busPlan = null)
    {
        var prepared = PrepareCapturedLiveCpuStep(requestBytes, expectedRequestSha256, input, busPlan, token);
        var preview = new
        {
            schemaVersion = "cw.cpu-live-step-preview/v1",
            status = "PreviewOnly",
            input.AttemptId,
            RequestSha256 = expectedRequestSha256,
            input.SnapshotSha256,
            input.ExpectationSha256,
            prepared.SemanticId,
            prepared.HwirSha256,
            hwir = Convert.ToBase64String(prepared.Hwir),
            retirements = prepared.Frames
        };
        if (prepared.BusPlan is null) return preview;

        return new
        {
            schemaVersion = "cw.cpu-live-step-preview/v2",
            status = "PreviewOnly",
            candidate = preview,
            busPlan = prepared.BusPlan.Describe()
        };
    }

    internal sealed record LiveCpuStepPrepared(string SemanticId, string HwirSha256, byte[] Hwir,
        ImmutableArray<CpuWindowFrame> Frames, LiveCpuStepBusArtifacts? BusPlan, HwValidationResult Validation,
        BoundedRoslynHardwareFrontend Frontend, CSharpHlsRequestV2 Request);

    internal static async Task<(CompilationResult<ClockedCompilationOutcome> Result, ClockedCandidate Candidate)>
        CompileLiveCpuStepForCirctAsync(LiveCpuStepPrepared prepared, string requestSha256, string snapshotSha256,
            CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        token.ThrowIfCancellationRequested();
        if (prepared.BusPlan is not { } bus || !prepared.Validation.Accepted || prepared.Validation.Validated is null)
            throw new VerificationRefusal("FG-CPU-LIVE-STEP-CIRCT", "Expected an accepted live Step and bus plan.");
        using var work = new BoundedManagedWorkScheduler(1);
        var emitter = new ClockedRegisterSystemVerilogEmitter();
        var compiler = new HardwareCompiler(requestSha256, snapshotSha256, prepared.Frontend, work, emitter.Emit);
        var result = await compiler.CompileAsync(new ClockedCompilationRequest(prepared.Validation, true), token)
            .ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (result.Outcome != CompilerOutcome.CandidateOnly || result.ManifestSha256 is not null)
            throw new VerificationRefusal("FG-CPU-LIVE-STEP-CIRCT", "Live Step candidate compilation refused.");
        var (candidate, _) = result.OpenClockedPublication(requestSha256, snapshotSha256);
        if (candidate.HwirSha256 != prepared.HwirSha256 || candidate.HwirSha256 != bus.HwirSha256 ||
            !candidate.CopyHwir().AsSpan().SequenceEqual(prepared.Hwir) ||
            candidate.CopyRtl() is not { } rtl || !rtl.AsSpan().SequenceEqual(bus.NativeRtl) ||
            candidate.RtlSha256 != bus.NativeRtlSha256)
            throw new VerificationRefusal("FG-CPU-LIVE-STEP-CIRCT", "Compiled HWIR or native RTL differs from the prepared bus plan.");
        return (result, candidate);
    }

    internal static LiveCpuStepPrepared PrepareCapturedLiveCpuStep(ReadOnlyMemory<byte> requestBytes,
        string expectedRequestSha256, CpuWindowCapturedInput input, string? busPlan, CancellationToken token)
    {
        const string refusal = "FG-CPU-LIVE-STEP";
        ArgumentNullException.ThrowIfNull(input);
        if (input.Cma is not null || !string.IsNullOrEmpty(input.SharedHwirSha256) ||
            !string.IsNullOrEmpty(input.DedicatedHwirSha256) &&
                !ExternalSimulationDigests.IsSha256(input.DedicatedHwirSha256))
            throw new VerificationRefusal(refusal, "Live STA/NOP preview takes at most one dedicated HWIR pin.");

        var bound = BindCpuWindowCapture(requestBytes, expectedRequestSha256, input, token);
        var validation = bound.Frontend.ExtractLiveCpuStep(input.AttemptId, bound.Step, bound.ProcessOp,
            bound.Sta, bound.Nop, bound.InitialImage, input.Frames, input.ExpectationSha256, bound.Artifacts,
            input.Target, bound.Toolchain, out var witness, token);
        if (!validation.Accepted || validation.Validated is null || witness is null)
            throw new VerificationRefusal(refusal,
                validation.Diagnostics.FirstOrDefault()?.Message ?? "Live Step materialization refused.");

        byte[] bytes = new CanonicalHwirSerializer().Serialize(validation.Validated);
        string sha = ExternalSimulationDigests.Sha256(bytes);
        if (bytes.Length is < 1 or > 8 * 1024 * 1024 ||
            !string.IsNullOrEmpty(input.DedicatedHwirSha256) && sha != input.DedicatedHwirSha256)
            throw new VerificationRefusal(refusal, "Live Step HWIR exceeds its budget or differs from its pin.");
        var graph = ClockedStateEvaluator.Open(bytes, sha, token);
        var (observed, busEdges) = busPlan is null
            ? (LiveCpuStepReplay.Observe(graph, witness, bound.InitialImage, token), ImmutableArray<LiveCpuStepBusEdge>.Empty)
            : LiveCpuStepReplay.ObserveWithBusPlan(graph, witness, bound.InitialImage, busPlan, token);
        if (CpuWindowPlan.ExpectationDigest(input.AttemptId, observed) != input.ExpectationSha256)
            throw new VerificationRefusal(refusal, "Observed effects differ from the independent trace.");

        return new(graph.SemanticId, sha, bytes, observed, busPlan is null ? null :
            LiveCpuStepBusPlan.Build(validation.Validated, bytes, sha, busPlan, busEdges, witness, token),
            validation, bound.Frontend, bound.Request);
    }

    private static BoundCpuWindowCapture BindCpuWindowCapture(ReadOnlyMemory<byte> requestBytes,
        string expectedRequestSha256, CpuWindowCapturedInput input, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(input);
        token.ThrowIfCancellationRequested();
        if (!ExternalSimulationDigests.IsSha256(expectedRequestSha256) ||
            !ExternalSimulationDigests.IsSha256(input.SnapshotSha256) ||
            input.InitialImage is not { Length: 65_536 } ||
            input.Artifacts.IsDefault || (!input.Artifacts.IsEmpty && input.Frames.Length != input.Artifacts.Length) ||
            CpuWindowPlan.ExpectationDigest(input.AttemptId, input.Frames) != input.ExpectationSha256)
            throw new VerificationRefusal("FG-CPU-WINDOW-CAPTURE", "Expected exact request and snapshot pins and one bounded CPU trace and artifact set.");

        var calleeBindings = new List<HardwareBindingSource> { input.ProcessOp, input.Sta };
        if (input.Nop is { } nopBinding) calleeBindings.Add(nopBinding);
        if (input.Cma is { } cmaBinding) calleeBindings.Add(cmaBinding);
        var sources = BindCpuCaptureSources(requestBytes, expectedRequestSha256,
            input.SnapshotSha256, input.Step, token, calleeBindings.ToArray());
        var (frontend, toolchain, step, callees) = sources;
        var processOp = callees[0];
        var sta = callees[1];
        var nop = input.Nop is null ? null : callees[2];
        var cma = input.Cma is null ? null : callees[^1];
        byte[] image = input.InitialImage.ToArray();
        if (input.Artifacts.IsEmpty)
        {
            var derived = frontend.DerivePinnedCpuWindowArtifacts(input.AttemptId, step, processOp, sta, nop,
                image, input.Frames, input.ExpectationSha256, token, cma, toolchain);
            return new(frontend, toolchain, step, processOp, sta, nop, image, derived, sources.Request) { Cma = cma };
        }

        return BindCpuWindowArtifacts(input, sources, processOp, sta, nop, image, token) with { Cma = cma };
    }

    private static CpuCaptureSources BindCpuCaptureSources(ReadOnlyMemory<byte> requestBytes, string expectedRequestSha256,
        string snapshotSha256, HardwareBindingSource stepSource, CancellationToken token, params HardwareBindingSource?[] callees)
    {
        var parsed = CSharpHlsRequestReaderV2.ReadForProduction(requestBytes.Span, expectedRequestSha256,
            out var transition, token);
        if (parsed is not { Status: "Ready", Inputs: { } inputs, Request: { } request, SelectedRoot: { } root } ||
            transition is not null || parsed.PackedTransition is not null || parsed.RamTransition is not null)
            throw new VerificationRefusal("FG-CPU-WINDOW-CAPTURE-REQUEST",
                $"Expected an ordinary pinned C# request with an exact Step root ({parsed.Code}).");
        if (parsed.SnapshotDigest != snapshotSha256 ||
            request.Toolchain.RoslynVersion != typeof(CSharpCompilation).Assembly.GetName().Version?.ToString())
            throw new VerificationRefusal("FG-CPU-WINDOW-CAPTURE-SNAPSHOT", "The compiler snapshot pin or loaded Roslyn version differs.");
        if (request.SchemaVersion == CSharpHlsRequestReaderV2.SchemaWithGeneratorAttestations ||
            request.Snapshot.GeneratorAttestation is not null || request.Snapshot.GeneratorObservation is not null ||
            request.Snapshot.GeneratedSources is { Count: > 0 } ||
            request.Snapshot.GeneratorInputs?.Analyzers is { Count: > 0 } ||
            request.Snapshot.ProjectReferences?.Any(RequiresGeneratorAuthority) == true)
            throw new VerificationRefusal("FG-CPU-WINDOW-CAPTURE-GENERATOR",
                "This CPU entry requires a compiler snapshot whose generator authority is unnecessary.");

        var toolchain = new HwToolchainIdentity(request.Toolchain.SdkVersion, request.Toolchain.LanguageVersion,
            request.ProfileId, request.Toolchain.BackendId, request.Toolchain.RoslynVersion);
        var companion = CSharpHlsCompanionResolverV1.Resolve(Convert.FromBase64String(request.Companion.Base64),
            snapshotSha256, request.SourceIdentity.Repository, request.SourceIdentity.Commit, inputs, toolchain, token);
        var selected = companion.Bindings.SingleOrDefault(binding => binding.BindingId == root.RootId)?.Source;
        HardwareBindingSource FreezeBinding(HardwareBindingSource? binding)
        {
            if (binding is null || binding.Assembly != root.AssemblyName ||
                binding.Repository != request.SourceIdentity.Repository || binding.Commit != request.SourceIdentity.Commit ||
                binding.ParameterTypes is null || binding.ParameterTypes.Count > 16 ||
                !ExternalSimulationDigests.IsSha256(binding.SourceDigest) ||
                !ExternalSimulationDigests.IsSha256(binding.SymbolDigest))
                throw new VerificationRefusal("FG-CPU-WINDOW-CAPTURE-BINDING", "CPU method bindings must be pinned in the same captured compilation.");
            return binding with { ParameterTypes = binding.ParameterTypes.ToImmutableArray() };
        }

        var step = FreezeBinding(stepSource);
        if (selected is null || step.Path != selected.Path || step.Type != selected.Type || step.Member != selected.Member ||
            step.MemberKind != selected.MemberKind || step.GenericArity != selected.GenericArity ||
            step.ReturnType != selected.ReturnType || step.SourceDigest != selected.SourceDigest ||
            step.SymbolDigest != selected.SymbolDigest ||
            !step.ParameterTypes.SequenceEqual(selected.ParameterTypes, StringComparer.Ordinal))
            throw new VerificationRefusal("FG-CPU-WINDOW-CAPTURE-BINDING", "The independent Step binding differs from the selected exact companion.");
        return new(new BoundedRoslynHardwareFrontend(inputs), toolchain, step, callees.Select(FreezeBinding).ToArray())
            { Request = request };
    }

    private static BoundCpuWindowCapture BindCpuWindowArtifacts(CpuWindowCapturedInput input,
        CpuCaptureSources sources,
        HardwareBindingSource processOp, HardwareBindingSource sta, HardwareBindingSource? nop, byte[] image, CancellationToken token)
    {
        var artifacts = ImmutableArray.CreateBuilder<CpuWindowArtifact>(input.Artifacts.Length);
        if (input.Artifacts[0]?.StorePins is not { } entry || entry.SourceBytes.Length is < 1 or > 16 * 1024 * 1024)
            throw new VerificationRefusal("FG-CPU-WINDOW-CAPTURE-BIR", "Expected bounded Step source bytes with the first STA frame.");
        byte[] source = entry.SourceBytes.ToArray();
        long totalBytes = image.Length + source.Length;
        foreach (CpuWindowCapturedArtifact artifact in input.Artifacts)
        {
            token.ThrowIfCancellationRequested();
            if (artifact?.CanonicalBir is not { Length: > 0 and <= 16 * 1024 * 1024 } bir ||
                artifact.StorePins is { } storePins &&
                (storePins.EffectMapBytes.Length is < 1 or > 65_536 ||
                 !storePins.SourceBytes.Span.SequenceEqual(source)))
                throw new VerificationRefusal("FG-CPU-WINDOW-CAPTURE-BIR", "Expected bounded exact BIR and matching source and map bytes for each retirement.");
            totalBytes += bir.Length + (long)(artifact.StorePins?.EffectMapBytes.Length ?? 0);
            if (totalBytes > 36L * 1024 * 1024)
                throw new VerificationRefusal("FG-CPU-WINDOW-CAPTURE-BIR", "Captured BIR and effect maps exceed the retention budget.");
            var pins = artifact.StorePins is { } stored
                ? stored with { SourceBytes = source, EffectMapBytes = stored.EffectMapBytes.ToArray() }
                : null;
            artifacts.Add(new(ImmutableArray.CreateRange(bir), pins));
        }

        return new(sources.Frontend, sources.Toolchain, sources.Step, processOp, sta, nop, image,
            artifacts.MoveToImmutable(), sources.Request);
    }

    private static bool RequiresGeneratorAuthority(CSharpHlsProjectNodeSnapshotV1 node) =>
        node.GeneratorAttestation is not null || node.GeneratorObservation is not null ||
        node.GeneratedSources is { Count: > 0 } || node.GeneratorInputs?.Analyzers is { Count: > 0 } ||
        node.ProjectReferences?.Any(RequiresGeneratorAuthority) == true;
}

