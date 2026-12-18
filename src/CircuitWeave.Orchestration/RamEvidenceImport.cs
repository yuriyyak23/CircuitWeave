using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Verification.External;

namespace CircuitWeave.Orchestration;

/// <summary>External observations awaiting review. No status or qualification is imported.</summary>
public sealed record RamEvidenceImport(ExternalEvidenceSubmission Submission, string ManifestSha256,
    string RunId, string Target, string ToolSha256, string ConstraintsSha256,
    ImmutableDictionary<string, decimal> Measurements)
{
    private sealed record Manifest(string Schema, string RunId, string Scope, string Producer,
        string RequestSha256, string SnapshotSha256, string BirSha256, string Selection,
        string HwirSha256, string RtlSha256, string Target, string ToolSha256,
        string ConstraintsSha256, string InvocationSha256, string[] Artifacts,
        Dictionary<string, decimal> Measurements);

    /// <summary>Expected digest and run come from the independent reviewer, never the report.
    /// Units are part of the metric names. Structural objectives are deliberately separate.</summary>
    public static RamEvidenceImport Open(CompilationResult<ClockedCompilationOutcome> compilation,
        string expectedRunId, string expectedManifestSha256, ReadOnlySpan<byte> manifest,
        ReadOnlySpan<byte> invocation, ReadOnlySpan<byte> constraints,
        IReadOnlyList<ReadOnlyMemory<byte>> artifacts, CancellationToken token = default)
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
        var report = JsonSerializer.Deserialize<Manifest>(owned, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, AllowDuplicateProperties = false,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            RespectRequiredConstructorParameters = true, RespectNullableAnnotations = true, MaxDepth = 6
        }) ?? throw new InvalidDataException("Missing evidence manifest.");
        var (candidate, design) = compilation.OpenClockedPublication(compilation.RequestSha256, compilation.SnapshotSha256);
        if (report.Schema != "circuitweave.ram-external-evidence/v1" || report.RunId != expectedRunId ||
            report.Scope is not ("IndependentCSharp" or "RtlSimulation" or "Formal" or "Target") ||
            !Label(report.Producer) || !Label(report.Target) || !HardwareBuildSession.IsSha256(report.ToolSha256) ||
            report.InvocationSha256 != Hash(invocation) || report.ConstraintsSha256 != Hash(constraints) ||
            compilation.Profile is not { LoopBound: { } witness, Allocation: { } plan } ||
            report.RequestSha256 != compilation.RequestSha256 || report.SnapshotSha256 != compilation.SnapshotSha256 ||
            report.RequestSha256 != witness.RequestSha256 || report.SnapshotSha256 != witness.SnapshotSha256 ||
            report.Selection != (plan.Opcode ?? "dedicated") || report.BirSha256 != plan.BirSha256 ||
            report.BirSha256 != witness.Loop.BirSha256 || report.HwirSha256 != candidate.HwirSha256 ||
            report.HwirSha256 != witness.HwirSha256 || candidate.RtlSha256 is null ||
            report.RtlSha256 != candidate.RtlSha256 || report.RtlSha256 != witness.RtlSha256 ||
            design.Design.Modules is not [var module] || !RamArchitectureMetrics.MatchesPlan(module, plan) ||
            report.Artifacts.Length != artifacts.Count || report.Artifacts.Distinct(StringComparer.Ordinal).Count() != artifacts.Count)
            throw new InvalidDataException("Independent evidence differs from the exact RAM candidate or invocation.");
        if ((report.Scope == "Target") != (report.Measurements.Count > 0) ||
            report.Measurements.Any(pair => pair.Value < 0 || pair.Key switch
            {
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
            var bytes = artifacts[i].Span;
            if (bytes.Length is < 1 or > 64 * 1024 * 1024 || (total += bytes.Length) > 256 * 1024 * 1024 ||
                Hash(bytes) != report.Artifacts[i])
                throw new InvalidDataException("External artifact digest or byte budget mismatch.");
        }
        token.ThrowIfCancellationRequested();
        return new(new(report.Producer, report.InvocationSha256, report.SnapshotSha256, report.HwirSha256,
            report.RtlSha256, report.Artifacts.ToImmutableArray(), report.Scope), expectedManifestSha256,
            expectedRunId, report.Target, report.ToolSha256, report.ConstraintsSha256,
            report.Measurements.ToImmutableDictionary(StringComparer.Ordinal));
    }
}
