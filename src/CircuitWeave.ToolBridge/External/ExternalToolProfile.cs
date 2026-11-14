using System.Buffers.Binary;
using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.ToolBridge.External;

/// <summary>Data-only, per-action limits. CPU/RSS limits are requirements, NOT enforced by ToolBridge.</summary>
public sealed record ExternalActionBudget(
    TimeSpan WallTime, long MaxCpuMilliseconds, long MaxResidentBytes, int MaxCapturedCharacters)
{
    public void Validate()
    {
        if (WallTime <= TimeSpan.Zero || WallTime > TimeSpan.FromMinutes(5) ||
            MaxCpuMilliseconds is < 1 or > 3_600_000 ||
            MaxResidentBytes is < 1 or > 68_719_476_736L ||
            MaxCapturedCharacters is < 1 or > 8_388_608)
            throw new ExternalToolRefusal("CW-EXT01-BUDGET", "Invalid or unbounded resource budget.");
    }
}

/// <summary>Exact, data-only argv template: each @input:role token maps to one hashed input.</summary>
public sealed class ExternalActionDefinition
{
    public string Id { get; }
    public string CapabilityId { get; }
    public string InputFormat { get; }
    public string OutputFormat { get; }
    public ImmutableArray<string> Argv { get; }
    public ExternalActionBudget Budget { get; }

    public ExternalActionDefinition(string id, string capabilityId, string inputFormat,
        string outputFormat, IEnumerable<string> argv, ExternalActionBudget budget)
    {
        if (!ExternalProfileRules.ValidId(id) || !ExternalProfileRules.ValidId(capabilityId) ||
            !ExternalProfileRules.ValidFormat(inputFormat) ||
            !ExternalProfileRules.ValidFormat(outputFormat) || argv is null || budget is null)
            throw new ExternalToolRefusal("CW-EXT01-PROFILE", "Invalid action declaration.");
        Id = id;
        CapabilityId = capabilityId;
        InputFormat = inputFormat;
        OutputFormat = outputFormat;
        Argv = [.. argv.Take(257)];
        if (Argv.Length is < 1 or > 256 || Argv.Any(a =>
                a is null || a.Length is < 1 or > 8192 || a.Contains('\0')) ||
            Argv.Sum(a => (long)a.Length) > 65_536)
            throw new ExternalToolRefusal("CW-EXT01-PROFILE", "Invalid action argv.");
        foreach (string arg in Argv)
        {
            if (arg.Contains("@input:", StringComparison.Ordinal) &&
                (!arg.StartsWith("@input:", StringComparison.Ordinal) ||
                 !ExternalProfileRules.ValidId(arg[7..])))
                throw new ExternalToolRefusal("CW-EXT01-PROFILE", "Embedded or invalid input placeholder.");
            if (ExternalProfileRules.IsScriptPath(arg) ||
                ExternalProfileRules.IsCommandOption(arg))
                throw new ExternalToolRefusal("CW-EXT01-SCRIPT", "Script/interpreter argv is forbidden.");
        }
        Budget = budget;
        budget.Validate();
    }
}

/// <summary>
/// Approved metadata only. A version string is an operator-attested assertion;
/// runtime binary bytes remain authenticated by the existing pinned bridge.
/// ImmutableArray prevents subsequent mutation of caller-provided collections.
/// </summary>
public sealed class ExternalToolProfile
{
    public string ProviderId { get; }
    public PinnedTool Pin { get; }
    public string ExactVersion { get; }
    public string OperatingSystem { get; }
    public string UpstreamUrl { get; }
    public string SpdxLicense { get; }
    public string NoticeReference { get; }
    public string NoticeSha256 { get; }
    public string SbomReference { get; }
    public string SbomSha256 { get; }
    public ImmutableArray<ExternalToolCapability> Capabilities { get; }
    public ImmutableArray<ExternalActionDefinition> Actions { get; }
    public string Digest { get; }

    public ExternalToolProfile(string providerId, PinnedTool pin, string exactVersion,
        string operatingSystem, string upstreamUrl, string spdxLicense, string noticeReference,
        string noticeSha256, string sbomReference, string sbomSha256,
        IEnumerable<ExternalToolCapability> capabilities,
        IEnumerable<ExternalActionDefinition> actions)
    {
        if (!ExternalProfileRules.ValidId(providerId) || pin is null ||
            !ExternalProfileRules.ValidId(pin.Id) ||
            !ExternalProfileRules.CanonicalExecutablePath(pin.ExecutablePath) ||
            !ExternalProfileRules.ValidSha(pin.Sha256) ||
            string.IsNullOrWhiteSpace(exactVersion) || exactVersion.Length > 128 ||
            exactVersion.Any(char.IsControl) ||
            operatingSystem != "linux" ||
            ExternalProfileRules.IsShellOrInterpreter(pin.ExecutablePath) ||
            !ExternalProfileRules.ValidReference(upstreamUrl) ||
            !Uri.TryCreate(upstreamUrl, UriKind.Absolute, out Uri? upstream) ||
            upstream.Scheme != Uri.UriSchemeHttps ||
            !ExternalProfileRules.ValidReference(spdxLicense, 128) ||
            !ExternalProfileRules.ValidReference(noticeReference) ||
            !ExternalProfileRules.ValidSha(noticeSha256) ||
            !ExternalProfileRules.ValidReference(sbomReference) ||
            !ExternalProfileRules.ValidSha(sbomSha256) ||
            capabilities is null || actions is null)
            throw new ExternalToolRefusal("CW-EXT01-PROFILE", "Invalid tool/profile identity or supply-chain metadata.");
        ProviderId = providerId;
        Pin = new PinnedTool(pin.Id, pin.ExecutablePath, pin.Sha256.ToLowerInvariant());
        ExactVersion = exactVersion;
        OperatingSystem = operatingSystem;
        UpstreamUrl = upstreamUrl;
        SpdxLicense = spdxLicense;
        NoticeReference = noticeReference;
        NoticeSha256 = noticeSha256.ToLowerInvariant();
        SbomReference = sbomReference;
        SbomSha256 = sbomSha256.ToLowerInvariant();
        Capabilities = [.. capabilities.Take(65).Select(c => c is null ? throw new ExternalToolRefusal(
            "CW-EXT01-PROFILE", "Null capability.") : new ExternalToolCapability(
            c.ProviderId, c.CapabilityId, c.ProtocolVersion,
            c.InputFormats is null ? [] : ImmutableArray.CreateRange(c.InputFormats.Take(33)),
            c.OutputFormats is null ? [] : ImmutableArray.CreateRange(c.OutputFormats.Take(33)),
            c.PlatformConstraint))];
        Actions = [.. actions.Take(129)];
        if (Capabilities.IsEmpty || Actions.IsEmpty || Capabilities.Length > 64 || Actions.Length > 128 ||
            Capabilities.Any(c => c.ProviderId != ProviderId ||
                !ExternalProfileRules.ValidId(c.CapabilityId) ||
                !ExternalProfileRules.ValidId(c.ProtocolVersion) ||
                c.PlatformConstraint != OperatingSystem ||
                c.InputFormats.Count is < 1 or > 32 || c.OutputFormats.Count is < 1 or > 32 ||
                c.InputFormats.Any(f => !ExternalProfileRules.ValidFormat(f)) ||
                c.OutputFormats.Any(f => !ExternalProfileRules.ValidFormat(f))) ||
            Capabilities.Select(c => c.CapabilityId).Distinct(StringComparer.Ordinal).Count() != Capabilities.Length ||
            Actions.Any(a => a is null || !Capabilities.Any(c => c.CapabilityId == a.CapabilityId &&
                c.InputFormats.Contains(a.InputFormat) && c.OutputFormats.Contains(a.OutputFormat))) ||
            Actions.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != Actions.Length)
            throw new ExternalToolRefusal("CW-EXT01-PROFILE", "Duplicate or mismatched capabilities/actions.");
        Digest = ExternalProfileRules.Digest("cw-ext01-profile/v1",
            [ProviderId, Pin.Id, Pin.ExecutablePath, Pin.Sha256, ExactVersion, OperatingSystem,
             UpstreamUrl, SpdxLicense, NoticeReference, NoticeSha256, SbomReference, SbomSha256,
             Capabilities.Length.ToString(CultureInfo.InvariantCulture),
             Actions.Length.ToString(CultureInfo.InvariantCulture),
             .. Capabilities.OrderBy(c => c.CapabilityId, StringComparer.Ordinal).SelectMany(c =>
                 new[] { c.CapabilityId, c.ProtocolVersion, c.PlatformConstraint ?? "",
                         string.Join("\n", c.InputFormats.Order(StringComparer.Ordinal)),
                         string.Join("\n", c.OutputFormats.Order(StringComparer.Ordinal)) }),
             .. Actions.OrderBy(a => a.Id, StringComparer.Ordinal).SelectMany(a =>
                 (IEnumerable<string>)[ a.Id, a.CapabilityId, a.InputFormat, a.OutputFormat,
                         a.Budget.WallTime.Ticks.ToString(CultureInfo.InvariantCulture),
                         a.Budget.MaxCpuMilliseconds.ToString(CultureInfo.InvariantCulture),
                         a.Budget.MaxResidentBytes.ToString(CultureInfo.InvariantCulture),
                         a.Budget.MaxCapturedCharacters.ToString(CultureInfo.InvariantCulture),
                         a.Argv.Length.ToString(CultureInfo.InvariantCulture),
                         .. a.Argv ])]);
    }
}

public sealed class ExternalToolRefusal(string code, string message) : InvalidOperationException(code + ": " + message)
{
    public string Code { get; } = code;
}

internal static class ExternalProfileRules
{
    public static bool ValidId(string? value) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= 128 &&
        value.All(ch => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '-' or '.');

    public static bool ValidFormat(string? value) =>
        ValidId(value) && value!.Length <= 64;

    public static bool ValidReference(string? value, int maxLength = 2048) =>
        !string.IsNullOrWhiteSpace(value) && value.Length <= maxLength &&
        !value.Any(char.IsControl);

    public static bool CanonicalExecutablePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || path.Length > 4096 ||
            path.Contains('\0')) return false;
        try
        {
            return Path.IsPathFullyQualified(path) &&
                string.Equals(path, Path.GetFullPath(path), StringComparison.Ordinal);
        }
        catch (Exception error) when (error is ArgumentException or NotSupportedException or
            PathTooLongException or IOException)
        {
            return false;
        }
    }

    public static bool ValidSha(string? value) =>
        value is { Length: 64 } && value.All(Uri.IsHexDigit);

    public static bool IsShellOrInterpreter(string path)
    {
        string name = Path.GetFileName(path).ToLowerInvariant();
        return name is "sh" or "bash" or "dash" or "zsh" or "fish" or "cmd" or "cmd.exe"
            or "powershell" or "powershell.exe" or "pwsh" or "perl" or "ruby"
            or "node" or "nodejs" or "env" or "busybox" or "dotnet"
            or "java" or "lua" or "php" or "tclsh" or "wish" ||
            name.StartsWith("python", StringComparison.Ordinal) ||
            name.StartsWith("pypy", StringComparison.Ordinal) ||
            name.StartsWith("pwsh", StringComparison.Ordinal) ||
            name.StartsWith("bash", StringComparison.Ordinal) ||
            name.StartsWith("ruby", StringComparison.Ordinal) ||
            name.StartsWith("perl", StringComparison.Ordinal) ||
            name.StartsWith("node", StringComparison.Ordinal);
    }

    public static bool IsCommandOption(string argument)
    {
        int equals = argument.IndexOf('=');
        string flag = equals < 0 ? argument : argument[..equals];
        return flag is "-c" or "-e" or "--command" or "--eval" or "--execute"
            or "--script" or "--plugin" or "--load";
    }

    public static bool IsScriptPath(string? argument)
    {
        if (argument is null) return true;
        string path = argument.StartsWith("@input:", StringComparison.Ordinal) ? "" : argument;
        return new[] { ".sh", ".bash", ".py", ".bat", ".cmd", ".ps1", ".psm1",
            ".tcl", ".lua", ".pl", ".rb", ".js", ".mjs", ".mk", ".cmake" }
            .Any(ext => path.EndsWith(ext, StringComparison.OrdinalIgnoreCase));
    }

    public static string Digest(string domain, IEnumerable<string> values)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        foreach (string? value in new[] { domain }.Concat(values))
        {
            byte[] utf8 = Encoding.UTF8.GetBytes(value);
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteInt32BigEndian(length, utf8.Length);
            hash.AppendData(length);
            hash.AppendData(utf8);
        }
        return Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
    }
}
