// SPDX-License-Identifier: GPL-3.0-only
// CW-INT-15: exact iCE40 input admission only. No native process may be started here
// until CW-INT-14 supplies an approved, attested isolated ToolBridge execution path.
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using CircuitWeave.Backend;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification;

namespace CircuitWeave.Orchestration.External;

/// <summary>Frozen input identity. This is NOT a produced artifact or an FPGA pinout approval.</summary>
public sealed record Ice40FileIdentity(string Role, string RelativePath, long SizeBytes, string Sha256);

/// <summary>
/// Deterministic, byte-pinned preflight snapshot for exactly one scalar SystemVerilog
/// file and the expected Yosys JSON/PCF. Not a synthesis or equivalence receipt.
/// </summary>
public sealed record Ice40PreflightSnapshot(string AcceptedRtlSetDigest, string FileListDigest,
    IReadOnlyList<Ice40FileIdentity> FileList, string PortCoverageDigest);

/// <summary>Fail-closed, data-only S8 preflight. Does not create any verification authority.</summary>
public static class Ice40Hx8kPreflight
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly Regex Identifier = new(
        @"\A[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant);
    private static readonly Regex PcfLine = new(
        @"\Aset_io ([A-Za-z_][A-Za-z0-9_]*) ([A-Za-z0-9]+)\z",
        RegexOptions.CultureInvariant);

    public static (ExternalTargetFlowPlan Plan, Ice40PreflightSnapshot? Snapshot, string Diagnostic)
        Inspect(ExternalTargetImplementationRequest request, HardwareCompilationResult? compilation)
    {
        ArgumentNullException.ThrowIfNull(request);
        // The supplied descriptor owns mutable dictionaries/byte arrays; first take a
        // local snapshot. Plan() will independently check all caller-provided digests.
        ExternalTargetFlowDescriptor? source = request.Descriptor;
        if (source is null || source.Inputs is null || source.ToolPins is null ||
            source.Inputs.Count is < 2 or > 3 || source.ToolPins.Count != 2 ||
            source.Inputs.Any(x => x.Key is null || x.Value is null ||
                x.Value.Length is < 1 or > 4_194_304) ||
            source.Inputs.Sum(x => (long)x.Value.Length) > 8_388_608 ||
            source.ToolPins.Any(x => x is null))
            return (EmptyPlan("CW-INT15-DESCRIPTOR"), null, "CW-INT15-DESCRIPTOR");

        ExternalTargetFlowDescriptor frozen;
        try
        {
            frozen = source with
            {
                Inputs = source.Inputs.ToDictionary(x => x.Key, x => x.Value.ToArray(),
                    StringComparer.Ordinal),
                ToolPins = Array.AsReadOnly(source.ToolPins.ToArray())
            };
        }
        catch (ArgumentException)
        {
            return (EmptyPlan("CW-INT15-DESCRIPTOR"), null, "CW-INT15-DESCRIPTOR");
        }

        ExternalTargetFlowPlan plan = ExternalTargetDescriptorAdapter.Plan(
            request with { Descriptor = frozen });
        if (!plan.DescriptorAccepted)
            return (plan, null, plan.DiagnosticCode);
        if (frozen.Kind != ExternalTargetFlowKind.Ice40Hx8kCt256 ||
            plan.Part != "iCE40HX8K-CT256")
            return (plan, null, "CW-INT15-PART");

        // A research candidate cannot be supplied to this API: only the existing
        // Coordinator's promoted compilation result is eligible. These structural
        // guards do not themselves re-attest a forged caller-supplied result.
        if (compilation is not { Accepted: true, CandidateRtl.Accepted: true } ||
            compilation.Verification?.Disposition != VerificationDisposition.Passed)
            return (plan, null, "CW-INT15-RTL-NOT-ACCEPTED");

        // Freeze mutable result collections before the actual checks. This is
        // still a local preflight; only the Coordinator/P02 can authenticate
        // a promoted result and no native approval follows from this object.
        CompilationStageRecord[] stages;
        CircuitWeave.Backend.RtlSourceFile[] acceptedFiles;
        try
        {
            stages = compilation.Stages?.ToArray() ?? [];
            acceptedFiles = compilation.CandidateRtl.Files?.ToArray() ?? [];
        }
        catch (InvalidOperationException)
        {
            return (plan, null, "CW-INT15-RTL-NOT-ACCEPTED");
        }
        if (stages.Length != Enum.GetValues<CompilationStage>().Length ||
            stages.Any(x => x is null || x.Status != CompilationStageStatus.Completed) ||
            stages.Select(x => x.Stage).Distinct().Count() !=
                Enum.GetValues<CompilationStage>().Length ||
            acceptedFiles.Length != 1)
            return (plan, null, "CW-INT15-RTL-NOT-ACCEPTED");

        RtlSourceFile? rtl = acceptedFiles[0];
        if (rtl is null || rtl.Content is null || rtl.Sha256 is null ||
            !ExternalTargetDescriptorAdapter.IsSha256(rtl.Sha256) ||
            !ValidRtlPath(rtl.Path))
            return (plan, null, "CW-INT15-RTL-DRIFT");

        byte[] rtlBytes;
        try { rtlBytes = StrictUtf8.GetBytes(rtl.Content); }
        catch (EncoderFallbackException)
        {
            return (plan, null, "CW-INT15-RTL-DRIFT");
        }

        if (!frozen.Inputs.TryGetValue("rtl", out byte[]? descriptorRtl) ||
            !rtlBytes.AsSpan().SequenceEqual(descriptorRtl) ||
            ExternalTargetDescriptorAdapter.Sha256(rtlBytes) != rtl.Sha256 ||
            plan.RtlDigest != rtl.Sha256)
            return (plan, null, "CW-INT15-RTL-DRIFT");

        string rtlSetDigest;
        try { rtlSetDigest = HardwareCompilationCoordinator.ComputeRtlSetDigest([rtl]); }
        catch (ArgumentException)
        {
            return (plan, null, "CW-INT15-RTL-DRIFT");
        }

        // Yosys JSON is only a caller-pinned EXPECTED netlist here. It must not be
        // mistaken for actual Yosys output or evidence of RTL/netlist equivalence.
        if (!TryExpectedScalarPorts(frozen.Inputs["netlist"], plan.TopModule!,
            plan.ClockPort!, out HashSet<string> ports))
            return (plan, null, "CW-INT15-PORT-CONTRACT");
        if (!TryExactPcfCoverage(frozen.Inputs["constraints"], ports,
            out SortedDictionary<string, string> assignments))
            return (plan, null, "CW-INT15-PCF-COVERAGE");

        // Fixed role paths are an output of this bounded adapter, not arbitrary
        // EDAM/shell scripts. An approved CW-INT-14 runner must re-hash every byte.
        Ice40FileIdentity[] identities =
        [
            Identity("rtl", "inputs/design.sv", rtlBytes),
            Identity("netlist", "inputs/expected-synth.json", frozen.Inputs["netlist"]),
            Identity("constraints", "inputs/pins.pcf", frozen.Inputs["constraints"])
        ];
        string coverageDigest = Digest("cw.int15.pcf-coverage.v1",
            assignments.SelectMany(x => new[] { x.Key, x.Value }));
        string fileListDigest = Digest("cw.int15.filelist.v1",
            new[] { plan.PlanDigest!, rtlSetDigest }
                .Concat(identities.SelectMany(x => new[]
                {
                    x.Role, x.RelativePath, x.SizeBytes.ToString(CultureInfo.InvariantCulture),
                    x.Sha256
                })));
        return (plan, new Ice40PreflightSnapshot(rtlSetDigest, fileListDigest,
            Array.AsReadOnly(identities), coverageDigest), "CW-INT15-PREFLIGHT-ONLY");
    }

    private static ExternalTargetFlowPlan EmptyPlan(string code) =>
        new(false, code, null, null, null, Array.Empty<ExternalTargetPlannedInvocation>());

    private static Ice40FileIdentity Identity(string role, string path, byte[] bytes) =>
        new(role, path, bytes.Length, ExternalTargetDescriptorAdapter.Sha256(bytes));

    private static bool ValidRtlPath(string? path) =>
        path is { Length: > 3 and <= 240 } &&
        path.EndsWith(".sv", StringComparison.Ordinal) &&
        !path.StartsWith('/') && !path.Contains('\\') &&
        path.Split('/').All(segment =>
            segment is not ("" or "." or "..") &&
            segment.All(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or
                >= '0' and <= '9' or '_' or '-' or '.'));

    private static bool TryExpectedScalarPorts(byte[] raw, string top, string clock,
        out HashSet<string> ports)
    {
        ports = new HashSet<string>(StringComparer.Ordinal);
        if (raw.Length is < 2 or > 4_194_304) return false;
        try
        {
            using JsonDocument json = JsonDocument.Parse(raw, new JsonDocumentOptions
            {
                MaxDepth = 32, AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow
            });
            if (!UniqueProperty(json.RootElement, "modules", out JsonElement modules) ||
                !UniqueProperty(modules, top, out JsonElement module) ||
                !UniqueProperty(module, "ports", out JsonElement declaredPorts) ||
                declaredPorts.ValueKind != JsonValueKind.Object)
                return false;
            int count = 0;
            foreach (JsonProperty port in declaredPorts.EnumerateObject())
            {
                if (++count > 128 || port.Name.Length is < 1 or > 64 ||
                    !Identifier.IsMatch(port.Name) || !ports.Add(port.Name) ||
                    !UniqueProperty(port.Value, "direction", out JsonElement direction) ||
                    direction.ValueKind != JsonValueKind.String ||
                    direction.GetString() is not ("input" or "output") ||
                    !UniqueProperty(port.Value, "bits", out JsonElement bits) ||
                    bits.ValueKind != JsonValueKind.Array || bits.GetArrayLength() != 1 ||
                    bits[0].ValueKind != JsonValueKind.Number ||
                    !bits[0].TryGetInt32(out int bit) || bit < 2 ||
                    (port.Name == clock && direction.GetString() != "input"))
                    return false;
            }
            return count > 0 && ports.Contains(clock);
        }
        catch (JsonException) { return false; }
    }

    private static bool UniqueProperty(JsonElement parent, string name,
        out JsonElement value)
    {
        value = default;
        if (parent.ValueKind != JsonValueKind.Object) return false;
        int matches = 0;
        foreach (JsonProperty p in parent.EnumerateObject())
            if (p.NameEquals(name))
            {
                matches++;
                value = p.Value;
            }
        return matches == 1;
    }

    private static bool TryExactPcfCoverage(byte[] bytes, HashSet<string> ports,
        out SortedDictionary<string, string> assignments)
    {
        assignments = new SortedDictionary<string, string>(StringComparer.Ordinal);
        string content;
        try { content = StrictUtf8.GetString(bytes); }
        catch (DecoderFallbackException) { return false; }
        if (content.Length is < 1 or > 65536 || content.Contains('\r'))
            return false;
        HashSet<string> pads = new HashSet<string>(StringComparer.Ordinal);
        string[] lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length != ports.Count) return false;
        foreach (string line in lines)
        {
            Match match = PcfLine.Match(line);
            if (!match.Success || !ports.Contains(match.Groups[1].Value) ||
                !assignments.TryAdd(match.Groups[1].Value, match.Groups[2].Value) ||
                !pads.Add(match.Groups[2].Value))
                return false;
        }
        return assignments.Count == ports.Count;
    }

    private static string Digest(string version, IEnumerable<string> fields)
    {
        StringBuilder text = new StringBuilder();
        foreach (string field in new[] { version }.Concat(fields))
        {
            int byteCount = Encoding.UTF8.GetByteCount(field);
            text.Append(byteCount.ToString(CultureInfo.InvariantCulture))
                .Append(':').Append(field).Append(';');
        }
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())))
            .ToLowerInvariant();
    }
}

/// <summary>
/// CW-INT-15 provider attached to an existing Coordinator result. Produces a
/// deterministic input preflight or a refusal. Native execution remains NotRun,
/// because CW-INT-14 isolation, package-pin approval and independent mapped
/// netlist equivalence have not been delivered. Never registers or runs tools.
/// </summary>
public sealed class Ice40Hx8kTargetImplementationProvider(HardwareCompilationResult? acceptedCompilation)
    : IExternalTargetImplementationProvider
{
    public Task<ExternalTargetImplementationObservation> ImplementAsync(
        ExternalTargetImplementationRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        (ExternalTargetFlowPlan? plan, Ice40PreflightSnapshot? snapshot, string? diagnostic) = Ice40Hx8kPreflight.Inspect(request, acceptedCompilation);
        return Task.FromResult(new ExternalTargetImplementationObservation(null, null, null, null, null)
        {
            Status = snapshot is null ? ExternalTargetImplementationStatus.Blocked :
                ExternalTargetImplementationStatus.NotRun,
            DiagnosticCode = snapshot is null ? diagnostic : "CW-INT15-ISOLATION-NOT-APPROVED",
            TargetPart = plan.Part,
            PlanDigest = plan.PlanDigest,
            Ice40Preflight = snapshot
        });
    }
}
