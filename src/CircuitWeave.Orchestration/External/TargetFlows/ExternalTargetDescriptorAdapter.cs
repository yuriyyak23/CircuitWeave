using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace CircuitWeave.Orchestration.External;

/// <summary>Exactly one iCE40 package and one library-bound, read-only ASIC mode.</summary>
public enum ExternalTargetFlowKind { Ice40Hx8kCt256, Sky130HdStaReadOnly }

/// <summary>Caller-proposed native pin; syntax validation never constitutes pin approval.</summary>
public sealed record ExternalTargetToolPin(string Id, string Version,
    string ExecutablePath, string Sha256);

/// <summary>
/// All bytes are supplied as data, not workspace paths. Roles:
/// FPGA: rtl (SV), netlist (expected Yosys JSON), constraints (PCF).
/// ASIC: netlist (gate Verilog), constraints (restricted SDC), liberty.
/// These are untrusted inputs, even when their hashes match.
/// </summary>
public sealed record ExternalTargetFlowDescriptor(
    ExternalTargetFlowKind Kind, string Part, string TopModule, string ClockPort,
    decimal ClockPeriodNs, IReadOnlyDictionary<string, byte[]> Inputs,
    IReadOnlyList<ExternalTargetToolPin> ToolPins);

/// <summary>Advisory argv/script description; MUST NOT be auto-executed.</summary>
public sealed record ExternalTargetPlannedInvocation(
    string ToolId, IReadOnlyList<string> Arguments, string OutputRole, string? GeneratedScript);

/// <summary>Validated immutable data plan, not a runnable approval or PPA conclusion.</summary>
public sealed record ExternalTargetFlowPlan(bool DescriptorAccepted, string DiagnosticCode,
    string? DescriptorDigest, string? PlanDigest, string? Part,
    IReadOnlyList<ExternalTargetPlannedInvocation> Steps)
{
    public string? TopModule { get; init; }
    public string? ClockPort { get; init; }
    public decimal? ClockPeriodNs { get; init; }
    public string? RtlDigest { get; init; }
    public string? NetlistDigest { get; init; }
    public string? ConstraintDigest { get; init; }
    public string? TechnologyLibraryDigest { get; init; }
    /// <summary>Proposed tool pins; native hash/version authenticity NOT established.</summary>
    public IReadOnlyList<ExternalTargetToolPin> ProposedToolPins { get; init; } =
        Array.Empty<ExternalTargetToolPin>();
}

public static class ExternalTargetDescriptorAdapter
{
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    public static string Sha256(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    public static bool IsSha256(string? value) =>
        value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    // Only this nominal library/corner can be described by this scoped ASIC adapter.
    // This is an identity screen, NOT a full Liberty parser or PVT/sign-off validation.
    private const string ScopedAsicLibertyName = "sky130_fd_sc_hd__tt_025C_1v80";

    /// <summary>Deterministic, length-prefixed descriptor identity including exact input bytes and pins.</summary>
    public static string ComputeDescriptorDigest(ExternalTargetFlowDescriptor descriptor)
    {
        ArgumentNullException.ThrowIfNull(descriptor);
        if (descriptor.Part is null || descriptor.TopModule is null ||
            descriptor.ClockPort is null || descriptor.Inputs is null ||
            descriptor.ToolPins is null ||
            descriptor.Inputs.Any(item => item.Key is null || item.Value is null) ||
            descriptor.ToolPins.Any(pin => pin is null || pin.Id is null ||
                pin.Version is null || pin.ExecutablePath is null || pin.Sha256 is null))
            throw new ArgumentException("Descriptor identity fields must not be null.",
                nameof(descriptor));
        List<string> fields = new List<string>
        {
            "cw.ext12.descriptor.v1",
            descriptor.Kind.ToString(), descriptor.Part, descriptor.TopModule,
            descriptor.ClockPort, descriptor.ClockPeriodNs.ToString(CultureInfo.InvariantCulture)
        };
        foreach (KeyValuePair<string, byte[]> entry in descriptor.Inputs.OrderBy(x => x.Key, StringComparer.Ordinal))
        {
            fields.Add(entry.Key);
            fields.Add(Sha256(entry.Value));
        }
        foreach (ExternalTargetToolPin? pin in descriptor.ToolPins.OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            fields.Add(pin.Id);
            fields.Add(pin.Version);
            fields.Add(pin.ExecutablePath);
            fields.Add(pin.Sha256);
        }
        return HashFields(fields);
    }

    public static ExternalTargetFlowPlan Plan(ExternalTargetImplementationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        static ExternalTargetFlowPlan Deny(string code) => new(false, code, null, null, null,
            Array.Empty<ExternalTargetPlannedInvocation>());

        ExternalTargetFlowDescriptor? source = request.Descriptor;
        if (source is null || source.Inputs is null || source.ToolPins is null ||
            source.Inputs.Count is < 2 or > 3 || source.ToolPins.Count != 2)
            return Deny("CW-EXT12-DESCRIPTOR");

        // Freeze caller-mutable buffers and lists before computing any trusted identities.
        if (source.Inputs.Any(x => x.Key is null || x.Value is null ||
                x.Value.Length is < 1 or > 4_194_304) ||
            source.Inputs.Sum(x => (long)x.Value.Length) > 8_388_608 ||
            source.ToolPins.Any(x => x is null))
            return Deny("CW-EXT12-DESCRIPTOR");
        ExternalTargetFlowDescriptor frozen = source with
        {
            Inputs = source.Inputs.ToDictionary(x => x.Key, x => x.Value.ToArray(),
                StringComparer.Ordinal),
            ToolPins = Array.AsReadOnly(source.ToolPins.ToArray())
        };
        if (!IsIdentifier(frozen.TopModule) || !IsIdentifier(frozen.ClockPort) ||
            frozen.ClockPeriodNs is < 1m or > 1000m ||
            frozen.ClockPeriodNs != decimal.Parse(
                frozen.ClockPeriodNs.ToString("0.###", CultureInfo.InvariantCulture),
                CultureInfo.InvariantCulture))
            return Deny("CW-EXT12-CLOCK");

        bool fpga = frozen.Kind == ExternalTargetFlowKind.Ice40Hx8kCt256;
        if (frozen.Kind is not (ExternalTargetFlowKind.Ice40Hx8kCt256 or
            ExternalTargetFlowKind.Sky130HdStaReadOnly) ||
            (fpga && frozen.Part != "iCE40HX8K-CT256") ||
            (!fpga && frozen.Part != "sky130:sky130_fd_sc_hd"))
            return Deny("CW-EXT12-PART");
        string[] roles = fpga ? new[] { "rtl", "netlist", "constraints" } :
            new[] { "netlist", "constraints", "liberty" };
        if (frozen.Inputs.Count != roles.Length ||
            roles.Any(role => !frozen.Inputs.ContainsKey(role)))
            return Deny(fpga ? "CW-EXT12-DESCRIPTOR" : "CW-EXT12-LIBRARY");
        if (!IsSha256(request.NetlistDigest) ||
            !IsSha256(request.ConstraintDigest) ||
            request.NetlistDigest != Sha256(frozen.Inputs["netlist"]) ||
            request.ConstraintDigest != Sha256(frozen.Inputs["constraints"]))
            return Deny("CW-EXT12-INPUT-DIGEST");
        if (!fpga && (!IsSha256(request.TechnologyLibraryDigest) ||
            request.TechnologyLibraryDigest != Sha256(frozen.Inputs["liberty"])))
            return Deny("CW-EXT12-LIBRARY");
        if (fpga && request.TechnologyLibraryDigest is not null)
            return Deny("CW-EXT12-DESCRIPTOR");

        string[] requiredTools = fpga ? new[] { "nextpnr-ice40", "yosys" } :
            new[] { "openroad", "opensta" };
        ExternalTargetToolPin[] pins = frozen.ToolPins.OrderBy(x => x.Id, StringComparer.Ordinal).ToArray();
        if (!pins.Select(x => x.Id).SequenceEqual(requiredTools, StringComparer.Ordinal) ||
            pins.Any(x => !IsSha256(x.Sha256) ||
                x.Version is null ||
                !Regex.IsMatch(x.Version, @"\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\z", RegexOptions.CultureInvariant) ||
                !IsPinnedAbsolutePath(x.ExecutablePath)))
            return Deny("CW-EXT12-TOOL-PIN");

        string constraints;
        try { constraints = StrictUtf8.GetString(frozen.Inputs["constraints"]); }
        catch (DecoderFallbackException) { return Deny("CW-EXT12-CLOCK"); }

        string period = frozen.ClockPeriodNs.ToString("0.###", CultureInfo.InvariantCulture);
        decimal frequency = 1000m / frozen.ClockPeriodNs;
        if (fpga)
        {
            if (frequency is < 1m or > 250m || frequency != decimal.Truncate(frequency) ||
                !ValidPcf(constraints, frozen.ClockPort))
                return Deny("CW-EXT12-CLOCK");
        }
        else
        {
            string expectedSdc = $"create_clock -name {frozen.ClockPort} -period {period} [get_ports {{{frozen.ClockPort}}}]\n";
            if (!string.Equals(constraints, expectedSdc, StringComparison.Ordinal))
                return Deny("CW-EXT12-CLOCK");
            try
            {
                string liberty = StrictUtf8.GetString(frozen.Inputs["liberty"]);
                if (!HasExactScopedLibertyHeader(liberty))
                    return Deny("CW-EXT12-LIBRARY");
            }
            catch (DecoderFallbackException) { return Deny("CW-EXT12-LIBRARY"); }
        }

        string descriptorDigest = ComputeDescriptorDigest(frozen);
        if (!IsSha256(request.TargetDescriptorDigest) ||
            request.TargetDescriptorDigest != descriptorDigest)
            return Deny("CW-EXT12-DESCRIPTOR-DIGEST");

        // Only fixed, inspectable scripts/argv. No shell, downloads, Flash/program, or
        // launch: a distinct approved runner must materialize, check and invoke these.
        ExternalTargetPlannedInvocation[] steps;
        if (fpga)
        {
            steps =
            [
                Step("yosys",
                    ["-Q", "-T", "-p",
                     $"read_verilog -sv inputs/design.sv; synth_ice40 -top {frozen.TopModule} -json out/synth.json"],
                    "candidate-yosys-json; MUST compare SHA-256 with pinned netlist", null),
                Step("nextpnr-ice40",
                    ["--hx8k", "--package", "ct256", "--json", "out/synth.json",
                     "--pcf", "inputs/pins.pcf", "--freq",
                     frequency.ToString(CultureInfo.InvariantCulture),
                     "--asc", "out/placed.asc", "--report", "out/nextpnr.json"],
                    "candidate-placement-and-timing", null)
            ];
        }
        else
        {
            string script = $"read_liberty inputs/cells.lib\nread_verilog inputs/gates.v\nlink_design {frozen.TopModule}\nread_sdc inputs/clocks.sdc\nreport_checks -path_delay max\nreport_worst_slack -max\n";
            steps =
            [
                Step("opensta", ["-no_init", "-exit", "generated/report_sta.tcl"],
                    "read-only-sta-report", script),
                Step("openroad", ["-no_init", "-exit", "generated/report_openroad.tcl"],
                    "read-only-openroad-analysis", script)
            ];
        }

        ExternalTargetFlowPlan plan = new ExternalTargetFlowPlan(true, "CW-EXT12-PLAN-DATA-ONLY",
            descriptorDigest, null, frozen.Part, Array.AsReadOnly(steps))
        {
            TopModule = frozen.TopModule,
            ClockPort = frozen.ClockPort,
            ClockPeriodNs = frozen.ClockPeriodNs,
            RtlDigest = fpga ? Sha256(frozen.Inputs["rtl"]) : null,
            NetlistDigest = request.NetlistDigest,
            ConstraintDigest = request.ConstraintDigest,
            TechnologyLibraryDigest = request.TechnologyLibraryDigest,
            ProposedToolPins = Array.AsReadOnly(pins)
        };
        return plan with { PlanDigest = ComputePlanDigest(plan) };
    }

    private static ExternalTargetPlannedInvocation Step(string tool, string[] args,
        string role, string? script) =>
        new(tool, Array.AsReadOnly(args), role, script);

    private static bool IsIdentifier(string? value) =>
        value is { Length: > 0 and <= 64 } &&
        Regex.IsMatch(value, @"\A[A-Za-z_][A-Za-z0-9_]*\z", RegexOptions.CultureInvariant);

    internal static bool IsPinnedAbsolutePath(string? path)
    {
        if (path is not { Length: >= 2 and <= 512 } || path[0] != '/' ||
            path.Split('/').Skip(1).Any(x => x is "" or "." or ".."))
            return false;

        // Data-only today; still never hand shell/Tcl metacharacters, non-ASCII
        // normalization ambiguities or embedded separators to a future runner.
        return path.Skip(1).All(c =>
            c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or
                >= '0' and <= '9' or '/' or '.' or '_' or '-' or '+');
    }

    private static bool HasExactScopedLibertyHeader(string liberty)
    {
        // Exact named nominal TT corner, not merely any token "library (" in a
        // comment or an unrelated standard-cell library.
        Match match = Regex.Match(liberty,
            @"(?m)^[ \t]*library[ \t]*\([ \t]*(?:""(?<quoted>[A-Za-z_][A-Za-z0-9_]*)""|(?<bare>[A-Za-z_][A-Za-z0-9_]*))[ \t]*\)[ \t]*\{",
            RegexOptions.CultureInvariant);
        return match.Success &&
            (string.Equals(match.Groups["quoted"].Value, ScopedAsicLibertyName,
                StringComparison.Ordinal) ||
             string.Equals(match.Groups["bare"].Value, ScopedAsicLibertyName,
                StringComparison.Ordinal));
    }

    /// <summary>Recompute ALL public plan metadata, not just argv, before importing a raw report.</summary>
    /// <remarks>Integrity check only: any caller can forge a new digest; it is NOT attestation.</remarks>
    public static bool HasConsistentPlanDigest(ExternalTargetFlowPlan? plan)
    {
        if (plan is null || !plan.DescriptorAccepted ||
            !IsSha256(plan.DescriptorDigest) || !IsSha256(plan.PlanDigest) ||
            plan.Part is not ("iCE40HX8K-CT256" or "sky130:sky130_fd_sc_hd") ||
            !IsIdentifier(plan.TopModule) || !IsIdentifier(plan.ClockPort) ||
            plan.ClockPeriodNs is null or < 1m or > 1000m ||
            !IsSha256(plan.NetlistDigest) || !IsSha256(plan.ConstraintDigest) ||
            (plan.Part == "iCE40HX8K-CT256" &&
                (!IsSha256(plan.RtlDigest) || plan.TechnologyLibraryDigest is not null)) ||
            (plan.Part == "sky130:sky130_fd_sc_hd" &&
                (plan.RtlDigest is not null || !IsSha256(plan.TechnologyLibraryDigest))) ||
            plan.ProposedToolPins is null || plan.ProposedToolPins.Count != 2 ||
            plan.ProposedToolPins.Any(pin => pin is null || !IsSha256(pin.Sha256) ||
                pin.Version is null ||
                !Regex.IsMatch(pin.Version, @"\A[A-Za-z0-9][A-Za-z0-9._+-]{0,63}\z",
                    RegexOptions.CultureInvariant) || !IsPinnedAbsolutePath(pin.ExecutablePath)) ||
            plan.Steps is null || plan.Steps.Count != 2 ||
            plan.Steps.Any(step => step is null || step.ToolId is null ||
                step.ToolId.Length > 64 || step.OutputRole is null ||
                step.OutputRole.Length > 256 || step.GeneratedScript is { Length: > 16384 } ||
                step.Arguments is null || step.Arguments.Count > 32 ||
                step.Arguments.Any(arg => arg is null || arg.Length > 8192)))
            return false;

        string[] expectedTools = plan.Part == "iCE40HX8K-CT256" ?
            new[] { "nextpnr-ice40", "yosys" } : new[] { "openroad", "opensta" };
        if (!plan.ProposedToolPins.Select(pin => pin.Id)
            .OrderBy(id => id, StringComparer.Ordinal)
            .SequenceEqual(expectedTools, StringComparer.Ordinal))
            return false;
        string[] expectedStages = plan.Part == "iCE40HX8K-CT256" ?
            new[] { "yosys", "nextpnr-ice40" } : new[] { "opensta", "openroad" };
        if (!plan.Steps.Select(step => step.ToolId)
            .SequenceEqual(expectedStages, StringComparer.Ordinal))
            return false;

        return string.Equals(plan.PlanDigest, ComputePlanDigest(plan),
            StringComparison.Ordinal);
    }

    private static string ComputePlanDigest(ExternalTargetFlowPlan plan)
    {
        string[] fields = new[]
        {
            "cw.ext12.plan.v2", plan.DescriptorDigest!, plan.Part!, plan.TopModule!,
            plan.ClockPort!, plan.ClockPeriodNs!.Value.ToString(CultureInfo.InvariantCulture),
            plan.RtlDigest ?? "", plan.NetlistDigest!, plan.ConstraintDigest!,
            plan.TechnologyLibraryDigest ?? ""
        };
        return HashFields(fields
            .Concat(plan.ProposedToolPins.OrderBy(pin => pin.Id, StringComparer.Ordinal)
                .SelectMany(pin => new[] { pin.Id, pin.Version, pin.ExecutablePath, pin.Sha256 }))
            .Concat(plan.Steps.SelectMany(step =>
                new[] { step.ToolId, step.OutputRole, step.GeneratedScript ?? "" }
                    .Concat(step.Arguments))));
    }

    private static bool ValidPcf(string pcf, string clock)
    {
        if (pcf.Length is < 1 or > 65536 || pcf.Contains('\r'))
            return false;
        string[] lines = pcf.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        if (lines.Length is < 1 or > 256)
            return false;
        HashSet<string> names = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> pins = new HashSet<string>(StringComparer.Ordinal);
        foreach (string line in lines)
        {
            Match match = Regex.Match(line,
                @"^set_io ([A-Za-z_][A-Za-z0-9_]*) ([A-Za-z0-9]+)$",
                RegexOptions.CultureInvariant);
            if (!match.Success || !names.Add(match.Groups[1].Value) ||
                !pins.Add(match.Groups[2].Value))
                return false;
        }
        return names.Contains(clock);
    }

    private static string HashFields(IEnumerable<string> fields)
    {
        StringBuilder builder = new StringBuilder();
        foreach (string field in fields)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(field);
            builder.Append(bytes.Length.ToString(CultureInfo.InvariantCulture)).Append(':')
                .Append(field).Append(';');
        }
        return Sha256(Encoding.UTF8.GetBytes(builder.ToString()));
    }
}

/// <summary>Fail-closed implementation of the existing SPI: no native runner is approved by EXT12.</summary>
public sealed class DescriptorOnlyTargetImplementationProvider : IExternalTargetImplementationProvider
{
    public Task<ExternalTargetImplementationObservation> ImplementAsync(
        ExternalTargetImplementationRequest request, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (request.Sky130HdProfile is not null)
        {
            Sky130HdProfilePlan physical = Sky130HdPhysicalPreflight.Plan(request);
            return Task.FromResult(new ExternalTargetImplementationObservation(null, null, null, null, null)
            {
                Status = physical.AcceptedAsData ? ExternalTargetImplementationStatus.NotRun :
                    ExternalTargetImplementationStatus.Blocked,
                DiagnosticCode = physical.AcceptedAsData ? "CW-INT16-ISOLATION-NOT-APPROVED" :
                    physical.DiagnosticCode,
                TargetPart = request.Descriptor?.Part,
                PlanDigest = physical.Digest
            });
        }
        ExternalTargetFlowPlan plan = ExternalTargetDescriptorAdapter.Plan(request);
        return Task.FromResult(new ExternalTargetImplementationObservation(null, null, null, null, null)
        {
            Status = plan.DescriptorAccepted ? ExternalTargetImplementationStatus.NotRun :
                ExternalTargetImplementationStatus.Blocked,
            DiagnosticCode = plan.DescriptorAccepted ? "CW-EXT12-NATIVE-RUNNER-NOT-APPROVED" :
                plan.DiagnosticCode,
            TargetPart = plan.Part,
            PlanDigest = plan.PlanDigest
        });
    }
}
