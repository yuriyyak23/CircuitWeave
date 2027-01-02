using System.Collections.Immutable;
using System.Text.Json;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    private const string PairSchema = "cw.dual-root-identity/v1";
    private const string CompositionSchema = "cw.dual-root-identity/v2";
    private sealed record RootPin(string RootId, Guid Invocation, byte[] HandshakeBase64);
    private sealed record PairIdentity(string Schema, Guid Invocation, RootPin First, RootPin Second,
        string TopModule, string TopSha256, string RtlSha256)
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public string? CompositionSha256 { get; init; }
    }

    /// <summary>Bind the ordered workers and exact simulation input to a Host-supplied composition ID.</summary>
    public static byte[] ExportDualRootIdentity(DualElasticRootPair pair, Guid invocation,
        CancellationToken token = default) => ExportDualRootIdentity(pair, invocation, null, token);

    private static byte[] ExportDualRootIdentity(DualElasticRootPair pair, Guid invocation,
        string? compositionPin, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(pair);
        if (invocation == Guid.Empty)
            throw new InvalidDataException("FG-08/09-PAIR: Missing composition ID.");
        static RootPin Pin(DualElasticRootPair.Worker worker) => new(worker.RootId,
            worker.Candidate.Invocation, worker.Candidate.HandshakePlan!.EncodeCheckpoint());
        var rtl = DualElasticPairRtl.Assemble(pair, token);
        var identity = new PairIdentity(compositionPin is null ? PairSchema : CompositionSchema,
            invocation, Pin(pair.First), Pin(pair.Second), pair.Top.Topology!.TopModule, pair.Top.Sha256, Sha(rtl))
            { CompositionSha256 = compositionPin };
        var bytes = JsonSerializer.SerializeToUtf8Bytes(identity, DualExt03Json);
        if (bytes.Length > 1024 * 1024)
            throw new InvalidDataException("FG-08/09-PAIR: Composition identity exceeds 1 MiB.");
        return bytes;
    }

    /// <summary>Reissue both roots and check the original composition against independently pinned files.
    /// Uses the dual elastic export, expectations, trace and vectors option pairs, optionally host and capture.</summary>
    public static CSharpHlsCompileResponse InspectDualRootExt03(DualElasticRootPair pair, Guid invocation,
        IReadOnlyDictionary<string, string> pinnedFiles, CancellationToken token = default) =>
        InspectDualRootExt03(pair, invocation, pinnedFiles, null, token);

    private static bool RequireDualRootReplaySummary(IReadOnlyDictionary<string, string> options)
    {
        if (!options.TryGetValue("--include-replay-summary", out var value)) return false;
        if (value != "true" || !options.ContainsKey("--dual-elastic-host") ||
            !options.ContainsKey("--dual-elastic-capture"))
            throw new InvalidDataException("FG-08/09-EXT03: Replay summary requires true and pinned Host and capture inputs.");
        return true;
    }

    private static CSharpHlsCompileResponse InspectDualRootExt03(DualElasticRootPair pair, Guid invocation,
        IReadOnlyDictionary<string, string> pinnedFiles, string? compositionPin, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(pair);
        ArgumentNullException.ThrowIfNull(pinnedFiles);
        var options = new Dictionary<string, string>(pinnedFiles, StringComparer.Ordinal);
        bool includeReplay = RequireDualRootReplaySummary(options);
        options.Remove("--include-replay-summary");
        bool requireCoverage = options.Remove("--dual-elastic-require-coverage", out var coverage);
        if (requireCoverage && !IsDualCoverageMode(coverage))
            throw new InvalidDataException($"FG-08/09-COVERAGE: Expected {DualCoverageModes}.");
        string[] names = ["export", "expectations", "trace", "vectors"];
        if (options.ContainsKey("--dual-elastic-host")) names = [.. names, "host", "capture"];
        if (invocation == Guid.Empty || options.Count != names.Length * 2 || names.Any(name =>
            !options.ContainsKey("--dual-elastic-" + name) ||
            !options.TryGetValue("--dual-elastic-" + name + "-sha256", out var pin) ||
            !ExternalSimulationDigests.IsSha256(pin)))
            throw new InvalidDataException("FG-08/09-PAIR: Expected a composition ID and exact pinned file pairs.");
        byte[] Read(string key, int limit) => CpuWindowInspectCommand.ReadPinnedJson(
            options[key], options[key + "-sha256"], limit, token);
        var bytes = Read("--dual-elastic-export", 1024 * 1024);
        var identity = DecodeDualExt03<PairIdentity>(bytes, token);
        var rtl = DualElasticPairRtl.Assemble(pair, token);
        static bool Matches(RootPin pin, DualElasticRootPair.Worker worker) =>
            pin.RootId == worker.RootId &&
            worker.Candidate.HandshakePlan!.MatchesCheckpoint(pin.Invocation, pin.HandshakeBase64);
        if (identity.Schema != (compositionPin is null ? PairSchema : CompositionSchema) ||
            identity.CompositionSha256 != compositionPin || identity.Invocation != invocation ||
            identity.First.Invocation == identity.Second.Invocation ||
            !Matches(identity.First, pair.First) || !Matches(identity.Second, pair.Second) ||
            identity.TopModule != pair.Top.Topology!.TopModule || identity.TopSha256 != pair.Top.Sha256 ||
            identity.RtlSha256 != Sha(rtl) ||
            !bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(identity, DualExt03Json)))
            throw new InvalidDataException("FG-08/09-PAIR: Ordered roots, sidecars or RTL differ from the original pair.");

        const int limit = 16 * 1024 * 1024;
        var expected = DecodeDualExt03<DualExpectations>(Read("--dual-elastic-expectations", limit), token);
        var trace = DecodeDualExt03<DualTrace>(Read("--dual-elastic-trace", limit), token);
        if (expected.Schema != "cw.dual-elastic-expectations/v1" || trace.Schema != "cw.dual-elastic-trace/v1" ||
            expected.Invocation != invocation || trace.Invocation != invocation ||
            expected.ExportSha256 != options["--dual-elastic-export-sha256"] ||
            trace.ExportSha256 != expected.ExportSha256 || trace.TopSha256 != pair.Top.Sha256 ||
            expected.TopSha256 != pair.Top.Sha256 || trace.ExpectationsSha256 != options["--dual-elastic-expectations-sha256"] ||
            trace.Edges.IsDefault || trace.Edges.Length is < 5 or > 4096)
            throw new InvalidDataException("FG-08/09-PAIR: Unbound expectations or trace.");
        var post = ImmutableArray.CreateBuilder<DualElasticPostEdge>(trace.Edges.Length);
        var result = pair.Replay(expected.Workers, trace.Edges, (_, sample) => post.Add(sample), token);
        if (requireCoverage) RequireDualCoverage(result, trace.Edges, coverage!, token);
        return CheckDualExt03Samples(pair.First.Candidate.HandshakePlan!, pair.Top, identity.TopModule, rtl,
            invocation, trace.Edges, post.MoveToImmutable(), options, token, includeReplay ? result : null, coverage);
    }
}
