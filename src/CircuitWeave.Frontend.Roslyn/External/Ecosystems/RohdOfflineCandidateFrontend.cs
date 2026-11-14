// SPDX-License-Identifier: GPL-3.0-only
// EXT13: data-only, fail-closed intake of an externally generated ROHD candidate.
// This is NOT a Dart launcher, AST importer, HDL parser, lint engine, or evidence authority.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace CircuitWeave.Frontend.Roslyn.External.Ecosystems;

/// <summary>Hashes from a separately trusted lock; never derive trusted pins from submitted bytes.</summary>
public sealed record RohdOfflinePins(
    string SourceSha256,
    string SystemVerilogSha256,
    string OriginMapSha256,
    string DiagnosticsSha256,
    string NoticeSha256,
    string UpstreamCommit,
    string PackageVersion,
    string LicenseSpdx);

/// <summary>Untrusted data-only submission. All arrays are snapshotted by the adapter.</summary>
public sealed record RohdOfflineSubmission(
    byte[] DartSource,
    byte[] SystemVerilog,
    byte[] OriginMapJson,
    byte[] DiagnosticsJson,
    byte[] NoticeText);

/// <summary>
/// An explicit two-input, one-bit, unsigned, two-state, zero-latency combinational claim.
/// It is *not* inferred from foreign HDL; an independent checker still must verify it.
/// </summary>
public sealed record RohdAnd2Shape(
    string InputA, string InputB, string Output,
    int Width, bool Signed, int PackedDimensions, int UnpackedDimensions,
    bool HasClock, bool HasReset, bool AllowsXz, int LatencyCycles,
    string Operation);

public static class RohdOfflinePolicy
{
    public const string Ecosystem = "ROHD";
    // Exact language-profile declaration; NOT an installed/pinned Dart executable.
    public const string LanguageVersion = "Dart/3.6.0";
    public const string MappingProfile = "cw-ext13-rohd-and2-v1";
    public const string UpstreamCommit = "01b2a7e3afee940fab91e0d6537f7d5ef75a90a5";
    public const string PackageVersion = "0.7.0";
    public const string LicenseSpdx = "BSD-3-Clause";
}

public static class RohdRefusalCodes
{
    public const string InvalidInput = "CW13-001";
    public const string DigestMismatch = "CW13-002";
    public const string UnsupportedLanguage = "CW13-003";
    public const string LicenseRefused = "CW13-004";
    public const string UnsupportedShape = "CW13-005";
    public const string InvalidMap = "CW13-006";
    public const string InvalidDiagnostics = "CW13-007";
    public const string UnpinnedProducer = "CW13-008";
    public const string InvalidHdl = "CW13-009";
}

public sealed class RohdOfflineRefusalException(string code, string message)
    : InvalidOperationException(code + ": " + message)
{
    public string Code { get; } = code;
}

/// <summary>
/// Immutable in-memory import of specifically pinned ROHD-produced *candidate bytes*.
/// Only an externally trusted lock may supply pins. This adapter NEVER executes Dart,
/// resolves packages, reads workspace paths, authenticates source maps or accepts evidence.
/// </summary>
public sealed class RohdOfflineCandidateFrontend : IAlternateHardwareFrontend
{
    private const int MaxSource = 256 * 1024;
    private const int MaxHdl = 512 * 1024;
    private const int MaxSidecar = 128 * 1024;
    private const int MaxNotice = 16 * 1024;

    // A deliberately tiny, anchored, bounded fixture-only shape gate, NOT a
    // SystemVerilog parser/linter. Unknown syntax (including real ROHD-emitted
    // layouts not yet inspected against a pinned producer) must be refused.
    // Literal keywords/identifiers and the AND expression must match exactly;
    // only ASCII spaces/tabs/newlines may vary.
    private const string And2FixturePattern =
        @"\A[ \t\r\n]*module[ \t\r\n]+And2[ \t\r\n]*\([ \t\r\n]*" +
        @"input[ \t\r\n]+logic[ \t\r\n]+a[ \t\r\n]*,[ \t\r\n]*" +
        @"input[ \t\r\n]+logic[ \t\r\n]+b[ \t\r\n]*,[ \t\r\n]*" +
        @"output[ \t\r\n]+logic[ \t\r\n]+y[ \t\r\n]*\)[ \t\r\n]*;" +
        @"[ \t\r\n]*assign[ \t\r\n]+y[ \t\r\n]*=[ \t\r\n]*" +
        @"a[ \t\r\n]*&[ \t\r\n]*b[ \t\r\n]*;[ \t\r\n]*" +
        @"endmodule[ \t\r\n]*\z";

    private readonly RohdOfflinePins _pins;
    private readonly RohdAnd2Shape _shape;
    private readonly byte[] _source;
    private readonly byte[] _hdl;
    private readonly byte[] _map;
    private readonly byte[] _diagnostics;
    private readonly byte[] _notice;

    public RohdOfflineCandidateFrontend(RohdOfflinePins pins,
        RohdOfflineSubmission submission, RohdAnd2Shape shape)
    {
        ArgumentNullException.ThrowIfNull(pins);
        ArgumentNullException.ThrowIfNull(submission);
        ArgumentNullException.ThrowIfNull(shape);
        _pins = pins;
        _shape = shape;
        _source = CopyBounded(submission.DartSource, MaxSource);
        _hdl = CopyBounded(submission.SystemVerilog, MaxHdl);
        _map = CopyBounded(submission.OriginMapJson, MaxSidecar);
        _diagnostics = CopyBounded(submission.DiagnosticsJson, MaxSidecar);
        _notice = CopyBounded(submission.NoticeText, MaxNotice);
    }

    public Task<AlternateHardwareHdlCandidate> ExportHdlCandidateAsync(
        AlternateHardwareSource source, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (source is null || source.Ecosystem != RohdOfflinePolicy.Ecosystem ||
            source.LanguageVersion != RohdOfflinePolicy.LanguageVersion ||
            source.TopComponent != "And2" ||
            source.MappingProfileId != RohdOfflinePolicy.MappingProfile ||
            !ValidSha256(source.SourceSetDigest))
            Refuse(RohdRefusalCodes.UnsupportedLanguage,
                "Only the exact ROHD/Dart And2 profile with a SHA-256 source closure is supported.");

        if (_pins.PackageVersion != RohdOfflinePolicy.PackageVersion ||
            _pins.UpstreamCommit != RohdOfflinePolicy.UpstreamCommit)
            Refuse(RohdRefusalCodes.UnpinnedProducer,
                "ROHD package version and upstream commit must match the reviewed release pin.");

        if (_pins.LicenseSpdx != RohdOfflinePolicy.LicenseSpdx)
            Refuse(RohdRefusalCodes.LicenseRefused,
                "Only reviewed BSD-3-Clause metadata is allowed; redistribution remains separately gated.");

        if (!ValidSha256(_pins.SourceSha256) || !ValidSha256(_pins.SystemVerilogSha256) ||
            !ValidSha256(_pins.OriginMapSha256) || !ValidSha256(_pins.DiagnosticsSha256) ||
            !ValidSha256(_pins.NoticeSha256) ||
            source.SourceSetDigest != _pins.SourceSha256 ||
            Hash(_source) != _pins.SourceSha256 ||
            Hash(_hdl) != _pins.SystemVerilogSha256 ||
            Hash(_map) != _pins.OriginMapSha256 ||
            Hash(_diagnostics) != _pins.DiagnosticsSha256 ||
            Hash(_notice) != _pins.NoticeSha256)
            Refuse(RohdRefusalCodes.DigestMismatch,
                "Artifact bytes or source closure disagree with the independent pins.");

        if (_shape is not { InputA: "a", InputB: "b", Output: "y",
            Width: 1, Signed: false, PackedDimensions: 0, UnpackedDimensions: 0,
            HasClock: false, HasReset: false, AllowsXz: false, LatencyCycles: 0,
            Operation: "bitwise-and" })
            Refuse(RohdRefusalCodes.UnsupportedShape,
                "Only a 1-bit unsigned 2-state AND, without arrays, state, clock, reset or latency is admitted as a candidate.");

        // Checking only caller-declared RohdAnd2Shape was insufficient: a caller
        // could re-pin an FF, OR, X/Z or another module while claiming AND2.
        // This intentionally strict fixture gate never substitutes for a real
        // EDA lint run or an independently observed four-vector comparison.
        string sourceText = DecodeText(_source);
        string hdlText = DecodeText(_hdl);
        ValidateNarrowHdl(hdlText);
        ValidateMap(_map, _pins.SourceSha256, _pins.SystemVerilogSha256,
            LineCount(sourceText), LineCount(hdlText));
        ValidateDiagnostics(_diagnostics);

        // A digest-matched foreign output is only a candidate, not verified RTL or HWIR.
        return Task.FromResult(new AlternateHardwareHdlCandidate(
            "SystemVerilog", _pins.SystemVerilogSha256,
            _pins.OriginMapSha256, _pins.DiagnosticsSha256));
    }

    /// <summary>Returns a defensive copy for the existing independent RTL/evidence pipeline.</summary>
    public byte[] CopyUntrustedSystemVerilog() => (byte[])_hdl.Clone();
    /// <summary>Submission-asserted wrapper map; no verified source-location authority.</summary>
    public byte[] CopyUntrustedOriginMapJson() => (byte[])_map.Clone();

    /// <summary>Submission-asserted diagnostics, not an HDL lint or equivalence result.</summary>
    public byte[] CopyUntrustedDiagnosticsJson() => (byte[])_diagnostics.Clone();

    private static byte[] CopyBounded(byte[]? bytes, int maximum)
    {
        if (bytes is null || bytes.Length == 0 || bytes.Length > maximum)
            throw new RohdOfflineRefusalException(RohdRefusalCodes.InvalidInput,
                "Missing or oversized source/HDL/sidecar/notice bytes.");
        return (byte[])bytes.Clone();
    }

    private static string Hash(byte[] bytes) =>
        Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static readonly UTF8Encoding StrictUtf8 = new(false, true);

    private static string DecodeText(byte[] bytes)
    {
        try
        {
            string text = StrictUtf8.GetString(bytes);
            if (text.Contains('\0'))
                Refuse(RohdRefusalCodes.InvalidHdl,
                    "NUL bytes are not allowed in this text-only profile.");
            return text;
        }
        catch (DecoderFallbackException)
        {
            Refuse(RohdRefusalCodes.InvalidHdl,
                "Non-UTF-8 bytes cannot be accepted as Dart or SystemVerilog text.");
            throw; // Unreachable: Refuse always throws; keeps C# flow explicit.
        }
    }

    private static void ValidateNarrowHdl(string text)
    {
        try
        {
            if (!Regex.IsMatch(text, And2FixturePattern,
                RegexOptions.CultureInvariant | RegexOptions.NonBacktracking,
                TimeSpan.FromSeconds(1)))
                Refuse(RohdRefusalCodes.InvalidHdl,
                    "Unrecognized HDL form: only the strictly bounded And2 fixture syntax is accepted.");
        }
        catch (RegexMatchTimeoutException)
        {
            Refuse(RohdRefusalCodes.InvalidHdl,
                "HDL profile preflight timed out.");
        }
    }

    private static int LineCount(string text)
    {
        int lines = 1;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '\n' || (text[i] == '\r' &&
                (i + 1 == text.Length || text[i + 1] != '\n')))
                lines++;
        }
        return lines;
    }

    private static bool ValidSha256(string? digest) =>
        digest is { Length: 64 } && digest.All(c =>
            (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f'));

    private static void ValidateMap(byte[] bytes, string sourceSha256, string hdlSha256,
        int sourceLines, int hdlLines)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes);
            JsonElement root = doc.RootElement;
            JsonElement entries = default;
            if (!ObjectKeys(root, "schema", "source", "hdl", "sourceSha256", "hdlSha256", "entries") ||
                GetString(root, "schema") != "cw-ext13-origin-map/v1" ||
                GetString(root, "source") != "And2.dart" ||
                GetString(root, "hdl") != "And2.sv" ||
                GetString(root, "sourceSha256") != sourceSha256 ||
                GetString(root, "hdlSha256") != hdlSha256 ||
                !root.TryGetProperty("entries", out entries) ||
                entries.ValueKind != JsonValueKind.Array ||
                entries.GetArrayLength() != 1)
                Refuse(RohdRefusalCodes.InvalidMap, "Map schema and digest linkage must be exact.");

            JsonElement entry = entries[0];
            if (!ObjectKeys(entry, "sourceLine", "hdlLine") ||
                !PositiveLine(entry, "sourceLine", sourceLines) ||
                !PositiveLine(entry, "hdlLine", hdlLines))
                Refuse(RohdRefusalCodes.InvalidMap, "Map line positions must be positive integers.");
        }
        catch (JsonException)
        {
            Refuse(RohdRefusalCodes.InvalidMap, "Malformed source-map JSON.");
        }
    }

    private static void ValidateDiagnostics(byte[] bytes)
    {
        try
        {
            using JsonDocument doc = JsonDocument.Parse(bytes);
            JsonElement root = doc.RootElement;
            if (!ObjectKeys(root, "schema", "messages") ||
                GetString(root, "schema") != "cw-ext13-diagnostics/v1" ||
                !root.TryGetProperty("messages", out JsonElement messages) ||
                messages.ValueKind != JsonValueKind.Array ||
                messages.GetArrayLength() != 0)
                Refuse(RohdRefusalCodes.InvalidDiagnostics,
                    "Unqualified or nonempty diagnostics must be reviewed outside this PoC.");
        }
        catch (JsonException)
        {
            Refuse(RohdRefusalCodes.InvalidDiagnostics, "Malformed diagnostics JSON.");
        }
    }

    private static bool ObjectKeys(JsonElement obj, params string[] keys)
    {
        if (obj.ValueKind != JsonValueKind.Object) return false;
        string[] properties = obj.EnumerateObject().Select(p => p.Name).ToArray();
        return properties.Length == keys.Length &&
            properties.Distinct(StringComparer.Ordinal).Count() == properties.Length &&
            properties.OrderBy(x => x, StringComparer.Ordinal)
                .SequenceEqual(keys.OrderBy(x => x, StringComparer.Ordinal));
    }

    private static string? GetString(JsonElement obj, string name) =>
        obj.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;

    private static bool PositiveLine(JsonElement obj, string name, int maximum) =>
        obj.TryGetProperty(name, out JsonElement value) &&
        value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int line) &&
        line > 0 && line <= maximum;

    private static void Refuse(string code, string reason) =>
        throw new RohdOfflineRefusalException(code, reason);
}
