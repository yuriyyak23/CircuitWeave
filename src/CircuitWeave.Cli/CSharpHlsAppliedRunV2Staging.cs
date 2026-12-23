using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

namespace CircuitWeave.Cli;

/// <summary>Encodes the draft 1 documents for a staging caller that has verified the Host facts.</summary>
internal static class CSharpHlsAppliedRunV2Staging
{
    internal sealed record Session(
        Guid InvocationId, Guid AttemptId, string RequestSha256, string SnapshotSha256,
        string SemanticProfile, string ProducerImageSha256, string ProducerSourceSnapshotSha256,
        string RuntimeInventorySha256, string? PredecessorManifestSha256, DateTimeOffset DeadlineUtc);

    internal enum CheckOutcome { Passed, Failed, NotRun }

    internal sealed record Check(string Id, CheckOutcome Outcome, string? ReasonCode);

    internal sealed record ExecutionFacts(
        Guid InvocationId, Guid AttemptId, string SessionSha256, string RequestSha256,
        string SnapshotSha256, string RuntimeInventorySha256, string CompilationSha256,
        string IsolationReceiptSha256, string DesignSetSha256, ImmutableArray<Check> Checks);

    internal sealed record Document(string ArtifactId, ImmutableArray<byte> Bytes, string Sha256);

    internal sealed class FrozenSession
    {
        internal CSharpHlsResolvedLocalPolicy Policy { get; }
        internal Session Facts { get; }
        internal Document PolicyDocument { get; }
        internal Document SessionDocument { get; }

        internal FrozenSession(CSharpHlsResolvedLocalPolicy policy, Session session, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (session.InvocationId == Guid.Empty || session.AttemptId == Guid.Empty ||
                session.DeadlineUtc <= DateTimeOffset.UtcNow || session.SemanticProfile is not { Length: > 0 and <= 256 } ||
                (session.PredecessorManifestSha256 is { } predecessor && !IsDigest(predecessor)))
                throw new InvalidDataException("Invalid applied-run session.");

            string[] requiredPins = [session.RequestSha256, session.SnapshotSha256, session.ProducerImageSha256,
                session.ProducerSourceSnapshotSha256, session.RuntimeInventorySha256];
            if (!requiredPins.All(IsDigest))
                throw new InvalidDataException("Missing applied-run subject pins.");
            if (policy.Requested.Profile is not (CSharpHlsEvidenceProfile.Standard or CSharpHlsEvidenceProfile.ExtendedLocal) ||
                (policy.Requested.Profile == CSharpHlsEvidenceProfile.Standard && !policy.DeclaredObservations.IsEmpty))
                throw new InvalidDataException("Unsupported Local publication policy.");

            Policy = policy;
            Facts = session;
            PolicyDocument = Make("policy", policy.DocumentBytes);
            SessionDocument = EncodeDocument("session", new
            {
                schema = Schema("session"), invocationId = session.InvocationId.ToString("N"),
                attemptId = session.AttemptId.ToString("N"), requestSha256 = session.RequestSha256,
                snapshotSha256 = session.SnapshotSha256, semanticProfile = session.SemanticProfile,
                producerImageSha256 = session.ProducerImageSha256,
                producerSourceSnapshotSha256 = session.ProducerSourceSnapshotSha256,
                runtimeInventorySha256 = session.RuntimeInventorySha256,
                predecessorManifestSha256 = session.PredecessorManifestSha256,
                deadlineUtc = session.DeadlineUtc.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fffffff'Z'", CultureInfo.InvariantCulture),
                policySha256 = PolicyDocument.Sha256, requested = Selection(policy)
            });
            token.ThrowIfCancellationRequested();
            if (session.DeadlineUtc <= DateTimeOffset.UtcNow)
                throw new InvalidDataException("Applied-run session expired during freeze.");
        }
    }

    internal static ImmutableArray<Document> Encode(
        FrozenSession frozen, ExecutionFacts execution, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var session = frozen.Facts;
        var policy = frozen.Policy;
        var policyDocument = frozen.PolicyDocument;
        var sessionDocument = frozen.SessionDocument;
        if (session.DeadlineUtc <= DateTimeOffset.UtcNow)
            throw new InvalidDataException("Applied-run session expired before staging.");
        if (execution.InvocationId != session.InvocationId || execution.AttemptId != session.AttemptId ||
            execution.SessionSha256 != sessionDocument.Sha256 || execution.RequestSha256 != session.RequestSha256 ||
            execution.SnapshotSha256 != session.SnapshotSha256 ||
            execution.RuntimeInventorySha256 != session.RuntimeInventorySha256)
            throw new InvalidDataException("Applied-run execution differs from the frozen session.");
        if (!IsDigest(execution.CompilationSha256) || !IsDigest(execution.IsolationReceiptSha256) ||
            !IsDigest(execution.DesignSetSha256))
            throw new InvalidDataException("Missing applied-run execution pins.");

        var checks = execution.Checks;
        if (checks.IsDefault || checks.Length > 128)
            throw new InvalidDataException("Applied-run checks exceed bounds.");
        Dictionary<string, CheckOutcome> outcomes = new(StringComparer.Ordinal);
        foreach (Check check in checks)
        {
            if (check is null || check.Id is not { Length: > 0 and <= 256 } ||
                !Enum.IsDefined(check.Outcome) ||
                (check.Outcome == CheckOutcome.Passed ? check.ReasonCode is not null :
                    check.ReasonCode is not { Length: > 0 and <= 256 }) ||
                !outcomes.TryAdd(check.Id, check.Outcome))
                throw new InvalidDataException("Invalid applied-run check.");
        }

        var declared = policy.RequiredChecks.ToHashSet(StringComparer.Ordinal);
        declared.UnionWith(policy.DeclaredObservations);
        if (!declared.SetEquals(outcomes.Keys) ||
            !policy.RequiredChecks.All(id => outcomes[id] == CheckOutcome.Passed))
            throw new InvalidDataException("Applied-run mandatory checks are incomplete.");
        bool complete = policy.DeclaredObservations.All(id => outcomes[id] == CheckOutcome.Passed);

        var executionDocument = EncodeDocument("execution", new
        {
            schema = Schema("execution"), sessionSha256 = sessionDocument.Sha256,
            runtimeInventorySha256 = execution.RuntimeInventorySha256,
            compilationSha256 = execution.CompilationSha256, isolationReceiptSha256 = execution.IsolationReceiptSha256,
            checks = checks.Select(check => new { id = check.Id, outcome = check.Outcome.ToString(), reasonCode = check.ReasonCode })
        });
        var resultDocument = EncodeDocument("result", new
        {
            schema = Schema("result"), executionSha256 = executionDocument.Sha256, applied = Selection(policy),
            authority = "Local", compilation = "CandidateOnly", verification = "Passed",
            publication = "PendingCommit", evidence = complete ? "Complete" : "Incomplete",
            qualification = policy.Requested.Mode == CSharpHlsRunMode.Qualification ? "NotRun" : "NotRequested"
        });
        var manifestDocument = EncodeDocument("manifest", new
        {
            schema = Schema("manifest"), sessionSha256 = sessionDocument.Sha256, policySha256 = policyDocument.Sha256,
            executionSha256 = executionDocument.Sha256, resultSha256 = resultDocument.Sha256,
            runtimeInventorySha256 = session.RuntimeInventorySha256, designSetSha256 = execution.DesignSetSha256
        });
        token.ThrowIfCancellationRequested();
        if (session.DeadlineUtc <= DateTimeOffset.UtcNow)
            throw new InvalidDataException("Applied-run session expired during staging.");
        return [policyDocument, sessionDocument, executionDocument, resultDocument, manifestDocument];
    }

    internal sealed record StagedPublication(ImmutableArray<Document> Documents,
        StudioSnapshotPublisher.PublicationProposal Workspace);

    internal static StagedPublication PreparePublication(StudioSnapshotPublisher publisher,
        StudioCompilerPublicationRequest request, FrozenSession frozen, ExecutionFacts execution,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // StudioSnapshotPublisher allows 128 supplements, including these five documents.
        const int maximumInputSupplements = 123;
        StudioSupplementArtifact[] supplements = request.Supplements?.Take(maximumInputSupplements + 1).ToArray() ?? [];
        if (supplements.Length > maximumInputSupplements)
            throw new InvalidDataException("Applied-run proposal exceeds the supplement limit.");
        var designSet = supplements.Where(item => item.Id == "csharp-hls-design-index").Take(2).ToArray();
        if (designSet is not [{ Kind: StudioArtifactKind.CandidateRunProvenance, Unindexed: false } index] ||
            index.Bytes.Length is < 1 or > 2 * 1024 * 1024 ||
            index.Sha256 != execution.DesignSetSha256)
            throw new InvalidDataException("Applied-run subject requires the exact indexed design set.");
        byte[] ownedIndex = index.Bytes.ToArray();
        if (Convert.ToHexStringLower(SHA256.HashData(ownedIndex)) != execution.DesignSetSha256)
            throw new InvalidDataException("Applied-run design index bytes differ from the execution pin.");
        var parsedIndex = CSharpHlsDesignIndexCodecV1.Parse(ownedIndex);
        var selectedRoot = parsedIndex.Roots.Single(root => root.RootId == parsedIndex.DefaultRootId);
        var hardware = supplements.Where(item => item.Id == selectedRoot.DesignArtifactId).Take(2).ToArray();
        if (request.SourceDigest != frozen.Facts.SnapshotSha256 ||
            parsedIndex.SnapshotSha256 != frozen.Facts.SnapshotSha256 ||
            selectedRoot.ValidatorDigest != request.ValidatedDesign.CanonicalDigest ||
            hardware is not [{ Kind: StudioArtifactKind.HardwareIr, Unindexed: false } rootArtifact] ||
            rootArtifact.Sha256 != selectedRoot.DesignArtifactSha256)
            throw new InvalidDataException("Applied-run design index differs from the validated HWIR subject.");
        byte[] canonicalHwir = new CanonicalHwirSerializer().Serialize(request.ValidatedDesign);
        if (!rootArtifact.Bytes.AsSpan().SequenceEqual(canonicalHwir) ||
            Convert.ToHexStringLower(SHA256.HashData(canonicalHwir)) != rootArtifact.Sha256)
            throw new InvalidDataException("Staged HWIR bytes differ from the validated design or its pin.");

        if (supplements.Any(item => item.Id.StartsWith("csharp-hls-applied-run-", StringComparison.Ordinal)))
            throw new InvalidDataException("Applied-run supplements are owned by the staging encoder.");
        if (request.ExpectedManifestSha256 != frozen.Facts.PredecessorManifestSha256 ||
            request.RequireMissingManifest != (frozen.Facts.PredecessorManifestSha256 is null))
            throw new InvalidDataException("Applied-run proposal differs from its frozen predecessor.");

        var documents = Encode(frozen, execution, token);
        var artifacts = documents.Select(document => new StudioSupplementArtifact(
            document.ArtifactId, StudioArtifactKind.CandidateRunProvenance, document.ArtifactId + ".json",
            document.Bytes.ToArray(), document.Sha256));
        var workspace = publisher.PreparePublication(request with
        {
            Supplements = supplements.Select(item =>
            {
                if (ReferenceEquals(item, index))
                    return item with { Bytes = ownedIndex };
                if (ReferenceEquals(item, rootArtifact))
                    return item with { Bytes = canonicalHwir };
                return item;
            }).Concat(artifacts).ToArray()
        }, token);
        token.ThrowIfCancellationRequested();
        if (frozen.Facts.DeadlineUtc <= DateTimeOffset.UtcNow)
            throw new InvalidDataException("Applied-run session expired during workspace preparation.");
        return new(documents, workspace);
    }

    private static object Selection(CSharpHlsResolvedLocalPolicy policy) => new
    {
        mode = policy.Requested.Mode.ToString(), profile = policy.Requested.Profile.ToString(),
        requirementsVersion = policy.Requested.RequirementsVersion, providerIds = policy.Requested.ProviderIds
    };

    private static bool IsDigest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
    private static string ArtifactId(string name) => $"csharp-hls-applied-run-{name}-v2";
    private static string Schema(string name) => $"circuitweave.csharp-hls-applied-run-{name}/v2";

    private static Document EncodeDocument<T>(string name, T value) =>
        Make(name, ImmutableArray.CreateRange(JsonSerializer.SerializeToUtf8Bytes(value)));

    private static Document Make(string name, ImmutableArray<byte> bytes)
    {
        if (bytes.Length is < 2 or > 65_536) throw new InvalidDataException("Applied-run document exceeds draft 1 bounds.");
        return new(ArtifactId(name), bytes, Convert.ToHexStringLower(SHA256.HashData(bytes.AsSpan())));
    }
}
