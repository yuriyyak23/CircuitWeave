using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Frontend;
using CircuitWeave.Verification.External;

namespace CircuitWeave.Orchestration;

/// <summary>External observations awaiting review. No status or qualification is imported.</summary>
public sealed record RamEvidenceImport(ExternalEvidenceSubmission Submission, string ManifestSha256,
    string RunId, string Target, string ToolSha256, string ConstraintsSha256,
    ImmutableDictionary<string, decimal> Measurements)
{
    // v1 observations remain unbound to a compiler invocation. Only OpenBound
    // consumes an independently pinned link between the two run identities.
    public Guid? CompilerInvocation { get; private init; }
    public string? BindingSha256 { get; private init; }
    public string? CandidateSha256 { get; private init; }

    // Only OpenBound constructs the immutable review view. Record copies with
    // replaced public properties cannot change the pins or observations it uses.
    [JsonIgnore]
    public TargetObservation? TimedTarget { get; private init; }

    /// <summary>Review inputs for the independent ladder. Neither scope nor
    /// matching digests imply that a functional or cycle comparison passed.</summary>
    [JsonIgnore]
    public EquivalenceObservation? Equivalence { get; private init; }

    public sealed class EquivalenceObservation
    {
        internal EquivalenceObservation(RamEvidenceImport evidence) => Evidence = evidence;
        public RamEvidenceImport Evidence { get; }

        /// <summary>Join the independent C# and RTL observations for one
        /// externally pinned stimulus, reset and timing contract. The caller
        /// supplies the digest of that contract independently of both reports.</summary>
        public (ExternalEvidenceSubmission Reference, ExternalEvidenceSubmission Implementation)
            PairForReview(EquivalenceObservation implementation, string expectedConstraintsSha256)
        {
            ArgumentNullException.ThrowIfNull(implementation);
            RamEvidenceImport reference = Evidence;
            RamEvidenceImport rtl = implementation.Evidence;
            if (reference.Submission.VerificationScopeId != "IndependentCSharp" ||
                rtl.Submission.VerificationScopeId is not ("RtlSimulation" or "Formal") ||
                !HardwareBuildSession.IsSha256(expectedConstraintsSha256) ||
                reference.ConstraintsSha256 != expectedConstraintsSha256 || rtl.ConstraintsSha256 != expectedConstraintsSha256 ||
                reference.CompilerInvocation != rtl.CompilerInvocation || reference.CandidateSha256 != rtl.CandidateSha256 ||
                reference.Target != rtl.Target || reference.Submission.SourceDigest != rtl.Submission.SourceDigest ||
                reference.Submission.HwirDigest != rtl.Submission.HwirDigest ||
                reference.Submission.RtlDigest != rtl.Submission.RtlDigest ||
                reference.Submission.ProducerId == rtl.Submission.ProducerId ||
                reference.BindingSha256 == rtl.BindingSha256 || reference.ManifestSha256 == rtl.ManifestSha256)
                throw new InvalidDataException("Independent reference and RTL evidence do not bind the same candidate and constraints.");
            return (reference.Submission, rtl.Submission);
        }
    }

    public sealed class TargetObservation
    {
        internal TargetObservation(RamEvidenceImport evidence, string request, string bir, string selection)
        {
            Evidence = evidence;
            RequestSha256 = request;
            BirSha256 = bir;
            Selection = selection;
        }

        public RamEvidenceImport Evidence { get; }
        public string RequestSha256 { get; }
        public string BirSha256 { get; }
        public string Selection { get; }
        public string? MeasurementContextSha256 { get; internal init; }

        /// <summary>Observed values only, for the same workload and target context.
        /// Missing measurements are omitted. No ranking or qualification is implied.</summary>
        public ImmutableSortedDictionary<string, (decimal Left, decimal Right)> Compare(TargetObservation other)
        {
            ArgumentNullException.ThrowIfNull(other);
            RamEvidenceImport left = Evidence;
            RamEvidenceImport right = other.Evidence;
            if (left.Submission.HwirDigest == right.Submission.HwirDigest && left.Submission.RtlDigest == right.Submission.RtlDigest)
                throw new InvalidDataException("RAM observations require distinct physical implementations.");
            if (RequestSha256 != other.RequestSha256 || BirSha256 != other.BirSha256 ||
                left.Submission.SourceDigest != right.Submission.SourceDigest ||
                left.Submission.ProducerId != right.Submission.ProducerId ||
                left.Target != right.Target || left.ToolSha256 != right.ToolSha256 ||
                (MeasurementContextSha256 is null || other.MeasurementContextSha256 is null
                    ? left.ConstraintsSha256 != right.ConstraintsSha256
                    : MeasurementContextSha256 != other.MeasurementContextSha256) ||
                (MeasurementContextSha256 is null) != (other.MeasurementContextSha256 is null))
                throw new InvalidDataException("RAM observations require the same inputs, producer, target, tool and constraints.");
            ImmutableSortedDictionary<string, (decimal Left, decimal Right)>.Builder rows = ImmutableSortedDictionary.CreateBuilder<string, (decimal Left, decimal Right)>(StringComparer.Ordinal);
            foreach ((string? key, decimal value) in left.Measurements)
                if (right.Measurements.TryGetValue(key, out decimal observed)) rows.Add(key, (value, observed));
            return rows.ToImmutable();
        }
    }

    private sealed record Binding(string Schema, string CompilerInvocation, string CandidateSha256,
        string RunId, string ManifestSha256, string Scope, string Producer, string Target, string ToolSha256);

    private sealed record ContextBinding(string Schema, string CompilerInvocation, string CandidateSha256,
        string RunId, string ManifestSha256, string Scope, string Producer, string Target,
        string ToolSha256, string MeasurementContextSha256, string ConstraintsSha256);

    /// <summary>Review v3 with independently pinned common measurement context.
    /// The binding also pins the individual candidate's constraints.</summary>
    public static RamEvidenceImport OpenBoundContext(CompilationResult<ClockedCompilationOutcome> compilation,
        string expectedRunId, string expectedBindingSha256, string expectedContextSha256,
        ReadOnlySpan<byte> binding, ReadOnlySpan<byte> manifest, ReadOnlySpan<byte> invocation,
        ReadOnlySpan<byte> constraints, ReadOnlySpan<byte> toolImage,
        IReadOnlyList<ReadOnlyMemory<byte>> artifacts, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        if (binding.Length is < 1 or > 8192 || toolImage.Length is < 1 or > 512 * 1024 * 1024 ||
            constraints.Length is < 1 or > 4194304)
            throw new InvalidDataException("Invalid independent review input sizes.");
        byte[] owned = binding.ToArray();
        if (Hash(owned) != expectedBindingSha256)
            throw new InvalidDataException("Invalid independent review binding.");
        ContextBinding? link = ReadEvidenceJson<ContextBinding>(owned);
        if (link is not { Schema: "circuitweave.ram-evidence-binding/v3", Scope: "Target" } ||
            !HardwareBuildSession.IsSha256(expectedContextSha256) || link.MeasurementContextSha256 != expectedContextSha256 ||
            link.ConstraintsSha256 != Hash(constraints) ||
            link.CompilerInvocation != compilation.Invocation.ToString("D") || link.RunId != expectedRunId)
            throw new InvalidDataException("Measurement context or candidate constraints differ from independent binding.");
        VerifyTool(toolImage, link.ToolSha256, token);
        (ClockedCandidate? candidate, HWIR.HwValidatedDesign _) = compilation.OpenClockedPublication(compilation.RequestSha256, compilation.SnapshotSha256);
        if (link.CandidateSha256 != DigestOpened(compilation, candidate))
            throw new InvalidDataException("Review binding differs from the issued candidate.");
        RamEvidenceImport result = OpenManifest(compilation, candidate, expectedRunId, link.ManifestSha256, manifest, invocation,
            constraints, artifacts, token, timedTarget: true);
        if (result.ConstraintsSha256 != link.ConstraintsSha256 || result.Submission.ProducerId != link.Producer || result.Target != link.Target ||
            result.ToolSha256 != link.ToolSha256)
            throw new InvalidDataException("Target observation differs from the independent binding.");
        RamEvidenceImport bound = result with { CompilerInvocation = compilation.Invocation,
            BindingSha256 = expectedBindingSha256, CandidateSha256 = link.CandidateSha256 };
        RamAllocationPlan allocation = compilation.Profile!.Allocation!;
        return bound with { TimedTarget = new(bound, compilation.RequestSha256, allocation.BirSha256,
            allocation.Opcode ?? "dedicated") { MeasurementContextSha256 = expectedContextSha256 } };
    }

    /// <summary>Digest the immutable folded RTL replay identity independently of legacy allocation witnesses.</summary>
    public static string FoldedCandidateDigest(RamFoldedRtlReplayIdentity identity)
    {
        ArgumentNullException.ThrowIfNull(identity);
        if (identity.Invocation == Guid.Empty || !HardwareBuildSession.IsSha256(identity.RequestSha256) ||
            !HardwareBuildSession.IsSha256(identity.SnapshotSha256) ||
            !HardwareBuildSession.IsSha256(identity.BirSha256) ||
            !HardwareBuildSession.IsSha256(identity.ParentArchitectureSha256) ||
            !HardwareBuildSession.IsSha256(identity.ParentCheckpointSha256) ||
            !HardwareBuildSession.IsSha256(identity.ParentHwirSha256) ||
            !HardwareBuildSession.IsSha256(identity.PlanSha256) ||
            !HardwareBuildSession.IsSha256(identity.CertificateSha256) ||
            !HardwareBuildSession.IsSha256(identity.MappingSha256) ||
            !HardwareBuildSession.IsSha256(identity.LoweredHwirSha256) ||
            !HardwareBuildSession.IsSha256(identity.RtlSha256) ||
            string.IsNullOrWhiteSpace(identity.Selection) || identity.Selection.Length > 128)
            throw new InvalidDataException("Invalid folded RTL replay identity.");
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.ram-folded-evidence-candidate/v1",
            compilerInvocation = identity.Invocation.ToString("D"),
            identity.RequestSha256, identity.SnapshotSha256, identity.Selection, identity.BirSha256,
            identity.ParentArchitectureSha256, identity.ParentCheckpointSha256, identity.ParentHwirSha256,
            identity.PlanSha256, identity.CertificateSha256, identity.MappingSha256,
            identity.LoweredHwirSha256, identity.RtlSha256
        }, Strict)));
    }

    /// <summary>Review v3 for the exact folded RTL replay. Evidence remains diagnostic and unqualified.</summary>
    public static RamEvidenceImport OpenFoldedBoundContext(RamFoldedRtlReplayIdentity identity,
        string expectedRunId, string expectedBindingSha256, string expectedContextSha256,
        ReadOnlySpan<byte> binding, ReadOnlySpan<byte> manifest, ReadOnlySpan<byte> invocation,
        ReadOnlySpan<byte> constraints, ReadOnlySpan<byte> toolImage,
        IReadOnlyList<ReadOnlyMemory<byte>> artifacts, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(identity);
        token.ThrowIfCancellationRequested();
        static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        if (binding.Length is < 1 or > 8192 || toolImage.Length is < 1 or > 512 * 1024 * 1024 ||
            constraints.Length is < 1 or > 4194304 || !HardwareBuildSession.IsSha256(expectedBindingSha256))
            throw new InvalidDataException("Invalid independent folded review input sizes.");
        byte[] owned = binding.ToArray();
        if (Hash(owned) != expectedBindingSha256)
            throw new InvalidDataException("Invalid independent folded review binding.");
        ContextBinding? link = ReadEvidenceJson<ContextBinding>(owned);
        string candidateDigest = FoldedCandidateDigest(identity);
        if (link is not { Schema: "circuitweave.ram-evidence-binding/v3", Scope: "Target" } ||
            !HardwareBuildSession.IsSha256(expectedContextSha256) ||
            link.MeasurementContextSha256 != expectedContextSha256 ||
            link.ConstraintsSha256 != Hash(constraints) ||
            link.CompilerInvocation != identity.Invocation.ToString("D") ||
            link.CandidateSha256 != candidateDigest || link.RunId != expectedRunId)
            throw new InvalidDataException("Folded measurement context, candidate or constraints differ from independent binding.");
        VerifyTool(toolImage, link.ToolSha256, token);

        RamEvidenceImport result = OpenManifestCore(new(identity.RequestSha256, identity.SnapshotSha256, identity.BirSha256,
                identity.Selection, identity.LoweredHwirSha256, identity.RtlSha256),
            expectedRunId, link.ManifestSha256, manifest, invocation, constraints, artifacts, token, timedTarget: true,
            expectedToolSha256: link.ToolSha256);
        result = result with
        {
            CompilerInvocation = identity.Invocation,
            BindingSha256 = expectedBindingSha256,
            CandidateSha256 = candidateDigest
        };
        if (result.ConstraintsSha256 != link.ConstraintsSha256 || result.Submission.ProducerId != link.Producer ||
            result.Target != link.Target || result.ToolSha256 != link.ToolSha256)
            throw new InvalidDataException("Folded target observation differs from the independent binding.");
        return result with
        {
            TimedTarget = new(result, identity.RequestSha256, identity.BirSha256, identity.Selection)
            { MeasurementContextSha256 = expectedContextSha256 }
        };
    }

    /// <summary>Bounded review export. Pins refer to the original independently reviewed bytes.</summary>
    public byte[] EncodeReview()
    {
        if (TimedTarget is not { } target || target.Evidence != (this with { TimedTarget = null }))
            throw new InvalidDataException("An original bound target observation is required.");
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.ram-target-review/v1",
            compilerInvocation = CompilerInvocation, candidateSha256 = CandidateSha256,
            bindingSha256 = BindingSha256, manifestSha256 = ManifestSha256,
            requestSha256 = target.RequestSha256, snapshotSha256 = Submission.SourceDigest,
            birSha256 = target.BirSha256, selection = target.Selection, runId = RunId,
            hwirSha256 = Submission.HwirDigest, rtlSha256 = Submission.RtlDigest, scope = Submission.VerificationScopeId,
            producer = Submission.ProducerId, target = Target, toolSha256 = ToolSha256,
            constraintsSha256 = ConstraintsSha256, measurementContextSha256 = target.MeasurementContextSha256,
            invocationSha256 = Submission.ToolInvocationDigest, artifacts = Submission.ArtifactDigests,
            measurements = Measurements.OrderBy(p => p.Key, StringComparer.Ordinal)
                .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal),
            verification = "NotRun"
        }, Strict);
        if (bytes.Length > 65536) throw new InvalidDataException("Review export exceeds its byte budget.");
        return bytes;
    }

    private static T? ReadEvidenceJson<T>(byte[] bytes) where T : class
    {
        try { return JsonSerializer.Deserialize<T>(bytes, Strict); }
        catch (JsonException error)
        {
            throw new InvalidDataException("Malformed RAM evidence binding or manifest.", error);
        }
    }

    private static readonly JsonSerializerOptions Strict = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true, MaxDepth = 16
    };

    /// <summary>Digest of the exact compilation and allocation, for a reviewer to pin before execution.</summary>
    public static string CandidateDigest(CompilationResult<ClockedCompilationOutcome> compilation)
    {
        (ClockedCandidate? candidate, HWIR.HwValidatedDesign _) = compilation.OpenClockedPublication(compilation.RequestSha256, compilation.SnapshotSha256);
        return DigestOpened(compilation, candidate);
    }

    internal static string DigestOpened(CompilationResult<ClockedCompilationOutcome> compilation, ClockedCandidate candidate)
    {
        if (compilation.Profile is not { Allocation: { } plan, LoopBound: { } derived } || candidate.RtlSha256 is null)
            throw new InvalidDataException("Expected a complete RAM RTL candidate.");
        return Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.ram-evidence-candidate/v1",
            compilerInvocation = compilation.Invocation.ToString("D"),
            compilation.RequestSha256, compilation.SnapshotSha256, candidate.HwirSha256, candidate.RtlSha256,
            allocation = plan, control = derived
        }, Strict)));
    }

    /// <summary>Review-only. The caller obtains expectedBindingSha256 from an authority
    /// independent of the external tool. No simulation or proof status is inferred.
    /// A v2 binding requires a v2 Target manifest with an observed latencyCycles
    /// and initiationIntervalCycles pair for the bound invocation and constraints.</summary>
    public static RamEvidenceImport OpenBound(CompilationResult<ClockedCompilationOutcome> compilation,
        string expectedRunId, string expectedBindingSha256, ReadOnlySpan<byte> binding,
        ReadOnlySpan<byte> manifest, ReadOnlySpan<byte> invocation, ReadOnlySpan<byte> constraints,
        ReadOnlySpan<byte> toolImage, IReadOnlyList<ReadOnlyMemory<byte>> artifacts,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (binding.Length is < 1 or > 8192 || toolImage.Length is < 1 or > 512 * 1024 * 1024)
            throw new InvalidDataException("Invalid binding or tool image size.");
        byte[] owned = binding.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(owned)) != expectedBindingSha256)
            throw new InvalidDataException("External review binding pin mismatch.");
        Binding? link = ReadEvidenceJson<Binding>(owned);
        const string timedBinding = "circuitweave.ram-evidence-binding/v2";
        if (link is not { Schema: "circuitweave.ram-evidence-binding/v1" or timedBinding } ||
            link.Schema == timedBinding && link.Scope != "Target" ||
            link.CompilerInvocation != compilation.Invocation.ToString("D") || link.RunId != expectedRunId)
            throw new InvalidDataException("Review binding differs from the candidate or compiler invocation.");
        (ClockedCandidate? candidate, HWIR.HwValidatedDesign _) = compilation.OpenClockedPublication(compilation.RequestSha256, compilation.SnapshotSha256);
        if (link.CandidateSha256 != DigestOpened(compilation, candidate))
            throw new InvalidDataException("Review binding differs from the exact RAM candidate.");
        VerifyTool(toolImage, link.ToolSha256, token);
        RamEvidenceImport result = OpenManifest(compilation, candidate, expectedRunId, link.ManifestSha256, manifest, invocation, constraints, artifacts, token, link.Schema == timedBinding);
        if (result.Submission.VerificationScopeId != link.Scope || result.Submission.ProducerId != link.Producer ||
            result.Target != link.Target || result.ToolSha256 != link.ToolSha256)
            throw new InvalidDataException("Observation scope, producer, target or tool differs from the approved run.");
        RamEvidenceImport bound = result with { CompilerInvocation = compilation.Invocation, BindingSha256 = expectedBindingSha256,
            CandidateSha256 = link.CandidateSha256 };
        if (link.Schema != timedBinding)
            return link.Scope == "Target" ? bound : bound with { Equivalence = new(bound) };
        RamAllocationPlan allocation = compilation.Profile!.Allocation!;
        return bound with { TimedTarget = new(bound, compilation.RequestSha256, allocation.BirSha256,
            allocation.Opcode ?? "dedicated") };
    }

    private static void VerifyTool(ReadOnlySpan<byte> toolImage, string expected, CancellationToken token)
    {
        if (expected != HashBounded(toolImage, token))
            throw new InvalidDataException("Tool image pin mismatch.");
    }

    private static string HashBounded(ReadOnlySpan<byte> bytes, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        const int block = 1024 * 1024;
        if (bytes.Length <= block)
            return Convert.ToHexStringLower(SHA256.HashData(bytes));

        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (!bytes.IsEmpty)
        {
            int count = Math.Min(bytes.Length, block);
            hash.AppendData(bytes[..count]);
            token.ThrowIfCancellationRequested();
            bytes = bytes[count..];
        }
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private sealed record Manifest(string Schema, string RunId, string Scope, string Producer,
        string RequestSha256, string SnapshotSha256, string BirSha256, string Selection,
        string HwirSha256, string RtlSha256, string Target, string ToolSha256,
        string ConstraintsSha256, string InvocationSha256, string[] Artifacts,
        Dictionary<string, decimal> Measurements);
    private sealed record EvidenceSubject(string RequestSha256, string SnapshotSha256, string BirSha256,
        string Selection, string HwirSha256, string RtlSha256);

    /// <summary>Expected digest and run come from the independent reviewer, never the report.
    /// Units are part of the metric names. Structural objectives are deliberately separate.</summary>
    public static RamEvidenceImport Open(CompilationResult<ClockedCompilationOutcome> compilation,
        string expectedRunId, string expectedManifestSha256, ReadOnlySpan<byte> manifest,
        ReadOnlySpan<byte> invocation, ReadOnlySpan<byte> constraints,
        IReadOnlyList<ReadOnlyMemory<byte>> artifacts, CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        (ClockedCandidate? candidate, HWIR.HwValidatedDesign _) = compilation.OpenClockedPublication(compilation.RequestSha256, compilation.SnapshotSha256);
        return OpenManifest(compilation, candidate, expectedRunId, expectedManifestSha256, manifest, invocation,
            constraints, artifacts, token);
    }

    private static RamEvidenceImport OpenManifest(CompilationResult<ClockedCompilationOutcome> compilation,
        ClockedCandidate candidate, string expectedRunId, string expectedManifestSha256, ReadOnlySpan<byte> manifest,
        ReadOnlySpan<byte> invocation, ReadOnlySpan<byte> constraints,
        IReadOnlyList<ReadOnlyMemory<byte>> artifacts, CancellationToken token, bool timedTarget = false)
    {
        if (compilation.Profile is not { LoopBound: { } witness, Allocation: { } plan } ||
            compilation.RequestSha256 != witness.RequestSha256 || compilation.SnapshotSha256 != witness.SnapshotSha256 ||
            plan.BirSha256 != witness.Loop.BirSha256 ||
            witness.HwirSha256 != candidate.HwirSha256 || candidate.RtlSha256 is null ||
            witness.RtlSha256 != candidate.RtlSha256)
            throw new InvalidDataException("Legacy RAM evidence differs from its retained allocation and loop witness.");
        return OpenManifestCore(new(compilation.RequestSha256, compilation.SnapshotSha256, plan.BirSha256,
                plan.Opcode ?? "dedicated", candidate.HwirSha256, candidate.RtlSha256),
            expectedRunId, expectedManifestSha256, manifest, invocation, constraints, artifacts, token, timedTarget);
    }

    private static RamEvidenceImport OpenManifestCore(EvidenceSubject subject, string expectedRunId,
        string expectedManifestSha256, ReadOnlySpan<byte> manifest, ReadOnlySpan<byte> invocation,
        ReadOnlySpan<byte> constraints, IReadOnlyList<ReadOnlyMemory<byte>> artifacts,
        CancellationToken token, bool timedTarget, string? expectedToolSha256 = null)
    {
        token.ThrowIfCancellationRequested();
        static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        static bool Label(string? value) => !string.IsNullOrWhiteSpace(value) && value.Length <= 256 &&
            !value.Any(char.IsControl);
        if (!Label(expectedRunId) || manifest.Length is < 1 or > 65536 ||
            invocation.Length is < 1 or > 1048576 || constraints.Length is < 1 or > 4194304 ||
            artifacts.Count is < 1 or > 64)
            throw new InvalidDataException("Invalid evidence inventory bounds.");
        byte[] owned = manifest.ToArray();
        if (Hash(owned) != expectedManifestSha256) throw new InvalidDataException("Evidence manifest pin mismatch.");
        Manifest report = ReadEvidenceJson<Manifest>(owned) ?? throw new InvalidDataException("Missing evidence manifest.");
        string schema = timedTarget ? "circuitweave.ram-external-evidence/v2" : "circuitweave.ram-external-evidence/v1";
        if (report.Schema != schema || report.RunId != expectedRunId ||
            timedTarget && (report.Scope != "Target" || !report.Measurements.ContainsKey("latencyCycles") ||
                !report.Measurements.ContainsKey("initiationIntervalCycles")) ||
            report.Scope is not ("IndependentCSharp" or "RtlSimulation" or "Formal" or "Target") ||
            !Label(report.Producer) || !Label(report.Target) || !HardwareBuildSession.IsSha256(report.ToolSha256) ||
            expectedToolSha256 is not null && report.ToolSha256 != expectedToolSha256 ||
            report.InvocationSha256 != Hash(invocation) || report.ConstraintsSha256 != Hash(constraints) ||
            report.RequestSha256 != subject.RequestSha256 || report.SnapshotSha256 != subject.SnapshotSha256 ||
            report.Selection != subject.Selection || report.BirSha256 != subject.BirSha256 ||
            report.HwirSha256 != subject.HwirSha256 || report.RtlSha256 != subject.RtlSha256 ||
            report.Artifacts.Length != artifacts.Count || report.Artifacts.Distinct(StringComparer.Ordinal).Count() != artifacts.Count)
            throw new InvalidDataException("Independent evidence differs from the exact RAM candidate or invocation.");
        if ((report.Scope == "Target") != (report.Measurements.Count > 0) ||
            report.Measurements.Any(pair => pair.Value < 0 || pair.Key switch
            {
                "latencyCycles" or "initiationIntervalCycles" => !timedTarget ||
                    pair.Value is < 1 or > int.MaxValue || decimal.Truncate(pair.Value) != pair.Value,
                "lut" or "dsp" or "bram" => decimal.Truncate(pair.Value) != pair.Value,
                "fmaxHz" or "areaUm2" => pair.Value == 0,
                "powerW" => false,
                _ => true
            }))
            throw new InvalidDataException("Invalid target measurements or evidence scope.");
        long total = 0;
        for (int i = 0; i < report.Artifacts.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            ReadOnlySpan<byte> bytes = artifacts[i].Span;
            if (bytes.Length is < 1 or > 64 * 1024 * 1024 || (total += bytes.Length) > 256 * 1024 * 1024 ||
                HashBounded(bytes, token) != report.Artifacts[i])
                throw new InvalidDataException("External artifact digest or byte budget mismatch.");
        }
        token.ThrowIfCancellationRequested();
        return new(new(report.Producer, report.InvocationSha256, report.SnapshotSha256, report.HwirSha256,
            report.RtlSha256, report.Artifacts.ToImmutableArray(), report.Scope), expectedManifestSha256,
            expectedRunId, report.Target, report.ToolSha256, report.ConstraintsSha256,
            report.Measurements.ToImmutableDictionary(StringComparer.Ordinal));
    }
}
