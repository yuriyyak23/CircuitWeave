using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Orchestration;

public sealed record ClockedCompilationRequest(HwValidationResult Validation, bool EmitCandidateRtl)
{
    public string? TemporalUnit { get; init; }
    internal string? ExpectedHwirSha256 { get; init; }
}
public sealed record ClockedCompilationOutcome(ClockedCandidate? Candidate, ImmutableArray<HwDiagnostic> Diagnostics)
{
    /// <summary>Validated HWIR retained only after failed RTL emission. Never a publication candidate.</summary>
    public ClockedCandidate? PartialHwir { get; internal init; }
    [System.Text.Json.Serialization.JsonIgnore]
    public RamExecutionState? Execution { get; internal init; }
    public RamControlBinding? LoopBound { get; internal init; }
    public CircuitWeave.Frontend.RamAllocationPlan? Allocation { get; internal init; }
    public RamArchitectureMetrics? RamArchitecture { get; internal init; }
    public CompilerOutcome Outcome { get; internal init; } =
        Candidate is null ? CompilerOutcome.Refused : CompilerOutcome.CandidateOnly;
}

/// <summary>A candidate owns its exact bytes. No backend result conveys proof or publication authority.</summary>
public sealed class ClockedCandidate
{
    private readonly byte[] _hwir;
    private readonly byte[]? _rtl;
    private readonly ImmutableArray<string> _ports;
    private readonly ImmutableArray<string> _nodes;
    private readonly ImmutableArray<HwDiagnostic> _diagnostics;
    private readonly string _canonicalDigest;

    public TemporalArchitecture? Temporal { get; }
    public TransactionFsmTiming? TransactionTiming { get; }

    internal ClockedCandidate(HwValidatedDesign design, byte[] hwir, TemporalArchitecture? temporal = null)
    {
        Temporal = temporal;
        HwModule module = design.Design.Modules.Single();
        _ports = [.. module.Ports.Select(port => port.Name)];
        _nodes = [.. module.Nodes.Select(node => node.Id)];
        _diagnostics = [.. design.Diagnostics];
        _canonicalDigest = design.CanonicalDigest;
        _hwir = hwir;
        HwirSha256 = Convert.ToHexStringLower(SHA256.HashData(hwir));
    }

    private ClockedCandidate(ClockedCandidate snapshot, byte[]? rtl, TransactionFsmTiming? transactionTiming)
    {
        Temporal = snapshot.Temporal;
        TransactionTiming = transactionTiming;
        _ports = snapshot._ports;
        _nodes = snapshot._nodes;
        _diagnostics = snapshot._diagnostics;
        _canonicalDigest = snapshot._canonicalDigest;
        _hwir = snapshot._hwir;
        HwirSha256 = snapshot.HwirSha256;
        _rtl = rtl;
        RtlSha256 = rtl is null ? null : Convert.ToHexStringLower(SHA256.HashData(rtl));
    }

    internal ClockedCandidate WithoutRtl() => _rtl is null ? this : new(this, null, TransactionTiming);
    internal ClockedCandidate WithRtl(byte[] rtl) => new(this, rtl, TransactionTiming);

    internal ClockedCandidate WithTransactionTiming(TransactionFsmTiming timing) => new(this, _rtl, timing);

    public string HwirSha256 { get; }
    public string? RtlSha256 { get; }
    internal int HwirLength => _hwir.Length;
    internal int RtlLength => _rtl?.Length ?? 0;
    public byte[] CopyHwir() => _hwir.ToArray();
    public byte[]? CopyRtl() => _rtl?.ToArray();

    public BoundedTransactionCompletion? ReadTransactionCompletion() =>
        TransactionTiming is { } timing ? new BoundedTransactionCompletion(timing) : null;

    internal HwValidatedDesign OpenPinnedDesign(string artifactSha256)
    {
        HwValidatedDesign design = OpenDesign();
        // Serialize verifies the domain-separated validator digest. Artifact pins hash
        // the exact published bytes, without the HWIR identity domain prefix.
        byte[] bytes = new CanonicalHwirSerializer().Serialize(design);
        if (!bytes.AsSpan().SequenceEqual(_hwir) ||
            Convert.ToHexStringLower(SHA256.HashData(bytes)) != artifactSha256)
            throw new InvalidDataException("Clocked design differs from its artifact pin.");
        return design;
    }

    public HwValidatedDesign OpenDesign()
    {
        // Canonical encoding sorts ports and nodes. Preserve declaration order for
        // the emitter, source maps and consumers without retaining mutable lists.
        HwDesign design = new CanonicalHwirSerializer().Deserialize(_hwir);
        HwModule module = design.Modules.Single();
        if (module.Contract is null || !module.Contract.Ports.SequenceEqual(module.Ports))
            throw new InvalidDataException("Clocked contract differs from the frozen module interface.");
        Dictionary<string, HwPortContract> ports = module.Ports.ToDictionary(p => p.Name, StringComparer.Ordinal);
        Dictionary<string, HwNode> nodes = module.Nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);
        HwPortContract[] ordered = _ports.Select(name => ports[name]).ToArray();
        module = module with
        {
            Ports = ordered,
            Contract = module.Contract! with { Ports = ordered },
            Nodes = _nodes.Select(id => nodes[id]).ToArray()
        };
        return new(design with { Modules = [module] }, _canonicalDigest, _diagnostics);
    }
}

public sealed class HardwareClockedCompilation(IManagedWorkScheduler managedWork,
    Func<HwValidatedDesign, string> emitSystemVerilog)
{
    internal Task<ElasticPipelineCandidate> LowerElasticAsync<T>(CompilationResult<T> compilation,
        string request, string snapshot, string wrapperModule, CancellationToken token, int outputStages = 0) =>
        managedWork.RunCpuBoundAsync(ct => FixedPipelineElastic.Wrap(compilation,
            request, snapshot, wrapperModule, emitSystemVerilog, ct, outputStages), token);

    public Task<ClockedCompilationOutcome> CompileAsync(ClockedCompilationRequest request,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(request);
        HwValidationResult validation = request.Validation;
        ArgumentNullException.ThrowIfNull(validation);
        if (!validation.Accepted || validation.Validated is not { } design)
            return Task.FromResult(new ClockedCompilationOutcome(null, [.. validation.Diagnostics]));

        // Freeze before crossing the scheduler boundary. A public validation record
        // alone is insufficient to admit an externally supplied design.
        if (design.Design.Modules is not [{ Contract.Kind: HwModuleKind.Clocked or HwModuleKind.Memory, Instances.Count: 0 }])
            throw new InvalidDataException("Expected a single standalone clocked module.");
        byte[] bytes;
        try
        {
            bytes = new CanonicalHwirSerializer().Serialize(design);
        }
        catch (HwCanonicalException error)
        {
            return Task.FromResult(new ClockedCompilationOutcome(null,
                [new(error.Code, HwDiagnosticSeverity.Error, error.Message)]));
        }
        token.ThrowIfCancellationRequested();
        if (request.ExpectedHwirSha256 is { } expected &&
            Convert.ToHexStringLower(SHA256.HashData(bytes)) != expected)
            throw new InvalidDataException("Lowered writeback HWIR differs from the approved replay pin.");
        ClockedCandidate snapshot = new ClockedCandidate(design, bytes);
        return managedWork.RunCpuBoundAsync(ct =>
        {
            ct.ThrowIfCancellationRequested();
            HwValidatedDesign frozen;
            try
            {
                frozen = snapshot.OpenDesign();
            }
            catch (HwCanonicalException error)
            {
                return new ClockedCompilationOutcome(null, [new(error.Code, HwDiagnosticSeverity.Error, error.Message)]);
            }
            HwValidationResult check = new FailClosedHardwareIrValidator().Validate(frozen.Design, ct);
            if (!check.Accepted || check.Validated?.CanonicalDigest != frozen.CanonicalDigest)
                return new ClockedCompilationOutcome(null, [.. check.Diagnostics]);
            ct.ThrowIfCancellationRequested();
            if (request.TemporalUnit is { } opcode)
            {
                try
                {
                    (HwDesign? physical, TemporalArchitecture? architecture) = TemporalHardwareMaterializer.Build(frozen, opcode, ct);
                    check = new FailClosedHardwareIrValidator().Validate(physical, ct);
                    if (!check.Accepted || check.Validated is not { } validated)
                        return new ClockedCompilationOutcome(null, [.. check.Diagnostics]);
                    frozen = validated;
                    snapshot = new ClockedCandidate(frozen,
                        new CanonicalHwirSerializer().Serialize(frozen), architecture);
                    ct.ThrowIfCancellationRequested();
                }
                catch (Exception ex) when (ex is InvalidDataException or HwCanonicalException)
                {
                    ct.ThrowIfCancellationRequested();
                    return new ClockedCompilationOutcome(null,
                        [new("HWI0304", HwDiagnosticSeverity.Error, ex.Message)]);
                }
            }
            if (frozen.Design.Toolchain.HardwareLanguageProfile == HwClockedProfiles.TransactionFsm)
            {
                if (check.Validated?.TransactionFsm is not { } timing)
                    return new ClockedCompilationOutcome(null,
                        [new("HWI0304", HwDiagnosticSeverity.Error, "Transaction FSM timing is unavailable after HWIR admission.")]);
                snapshot = snapshot.WithTransactionTiming(TransactionFsmTiming.From(timing));
            }
            if (!request.EmitCandidateRtl)
                return new ClockedCompilationOutcome(snapshot, [.. check.Diagnostics]);
            return Emit(snapshot, frozen, [.. check.Diagnostics], ct);
        }, token);
    }

    internal Task<ClockedCompilationOutcome> EmitAsync(ClockedCandidate candidate, CancellationToken token) =>
        managedWork.RunCpuBoundAsync(ct =>
        {
            ct.ThrowIfCancellationRequested();
            HwValidatedDesign design = candidate.OpenDesign();
            return Emit(candidate, design, [.. design.Diagnostics], ct);
        }, token);

    private ClockedCompilationOutcome Emit(ClockedCandidate snapshot, HwValidatedDesign frozen,
        ImmutableArray<HwDiagnostic> diagnostics, CancellationToken ct)
    {
        try
        {
            byte[] rtl = Encoding.UTF8.GetBytes(emitSystemVerilog(frozen));
            ct.ThrowIfCancellationRequested();
            if (rtl.Length == 0)
                throw new InvalidDataException("Clocked emission returned an empty candidate.");
            return new ClockedCompilationOutcome(snapshot.WithRtl(rtl), diagnostics);
        }
        catch (Exception ex) when (ex is InvalidDataException or InvalidOperationException or
            ArgumentException or IOException or NotSupportedException)
        {
            ct.ThrowIfCancellationRequested();
            return new ClockedCompilationOutcome(null,
                [.. diagnostics, new("HWI0304", HwDiagnosticSeverity.Error, ex.Message)])
                { Outcome = CompilerOutcome.BackendFailed, PartialHwir = snapshot.WithoutRtl() };
        }
    }
}
