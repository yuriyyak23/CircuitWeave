using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend;
using CircuitWeave.HWIR;
using CircuitWeave.Contracts;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;

namespace CircuitWeave.Visualization.Publishing;

/// <summary>
/// Publishes verified *file integrity*, not hardware equivalence:
/// 1. Generate immutable payloads and validate all SHA-256 values.
/// 2. Write a private staging folder under the chosen workspace.
/// 3. Rename it to a content-addressed snapshot folder.
/// 4. Replace the stable Studio project manifest atomically LAST.
/// No partial snapshot becomes the current Studio project on failed publication.
/// </summary>
public sealed class StudioSnapshotPublisher(
    IStudioArtifactBundleExporter? exporter = null) : IStudioSnapshotPublisher
{
    private readonly IStudioArtifactBundleExporter _exporter =
        exporter ?? new StudioArtifactBundleExporter();
    private static readonly HashSet<StudioArtifactKind> SupplementalKinds =
    [
        StudioArtifactKind.HardwareIr, StudioArtifactKind.HardwareBindings, StudioArtifactKind.SourceInventory, StudioArtifactKind.BridgeProvenance, StudioArtifactKind.CapturedSources, StudioArtifactKind.SourceDependencies, StudioArtifactKind.CandidateRunProvenance, StudioArtifactKind.Mlir,
        StudioArtifactKind.SystemVerilog, StudioArtifactKind.VcdWaveform,
        StudioArtifactKind.FstWaveform, StudioArtifactKind.RetireTrace,
        StudioArtifactKind.VerificationReport, StudioArtifactKind.ToolchainLock
    ];
    private const int MaxArtifact = 32 * 1024 * 1024;
    private const int MaxTotal = 128 * 1024 * 1024;
    private const int MaxBackendFiles = 16;
    private const int MaxSupplements = 128;
    // Four default exporter files, then build state, provenance, optional mapping and manifest.
    internal const int MaximumSnapshotFiles = 4 + MaxBackendFiles + MaxSupplements + 4;

    /// <summary>Serialize stable pointer commits in one workspace, including RAM variant sets.</summary>
    public static IDisposable AcquireCommitLock(string workspaceRoot)
    {
        if (!Path.IsPathFullyQualified(workspaceRoot) || !Directory.Exists(workspaceRoot))
            throw Refuse("Missing publication workspace.");
        DirectoryInfo root = new DirectoryInfo(workspaceRoot);
        for (DirectoryInfo? parent = root; parent is not null; parent = parent.Parent)
            if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                throw Refuse("Linked publication workspace.");
        string path = Path.Combine(root.FullName, ".studio-publish.lock");
        if (new FileInfo(path).LinkTarget is not null || File.Exists(path) &&
            (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw Refuse("A linked publisher lock file is forbidden.");
        // Keep the inode in place so crash recovery does not race another opener.
        return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
    }

    public Task<StudioPublicationReceipt> PublishAsync(
        StudioCompilerPublicationRequest request, string workspaceRoot,
        CancellationToken cancellationToken = default) =>
        PublishWithResultAsync(request, workspaceRoot, static (receipt, _) => receipt, cancellationToken);

    /// <summary>Prepare the caller's result under the publication lock. A failure leaves
    /// the stable pointer untouched. The result is returned only after atomic commit.</summary>
    public Task<TResult> PublishWithResultAsync<TResult>(
        StudioCompilerPublicationRequest request, string workspaceRoot,
        Func<StudioPublicationReceipt, IReadOnlyList<StudioArtifactReference>, TResult> prepareResult,
        CancellationToken cancellationToken = default) =>
        PublishCoreAsync(request, workspaceRoot, prepareResult, cancellationToken, syntheticDemo: false);

    /// <summary>Allow a live caller to authorize one read-only claim of the original attempt.
    /// The callback receives diagnostic identity only and must honor its deadline token.</summary>
    public Task<TResult> PublishWithResultAsync<TResult>(
        StudioCompilerPublicationRequest request, string workspaceRoot,
        Func<StudioPublicationReceipt, IReadOnlyList<StudioArtifactReference>, TResult> prepareResult,
        CancellationToken cancellationToken,
        Func<Guid, CancellationToken, Task<bool>> authorizeClaim)
    {
        ArgumentNullException.ThrowIfNull(authorizeClaim);
        return PublishCoreAsync(request, workspaceRoot, prepareResult, cancellationToken, syntheticDemo: false,
            authorizeClaim);
    }

    /// <summary>Recheck the host's live publication authority for the exact staged manifest
    /// under the workspace lock before replacing its pointer. Recovery retains its separate claim.</summary>
    public Task<TResult> PublishWithResultAsync<TResult>(
        StudioCompilerPublicationRequest request, string workspaceRoot,
        Func<StudioPublicationReceipt, IReadOnlyList<StudioArtifactReference>, TResult> prepareResult,
        CancellationToken cancellationToken, Func<Guid, CancellationToken, Task<bool>> authorizeClaim,
        Func<Guid, string, CancellationToken, bool> authorizeMove)
    {
        ArgumentNullException.ThrowIfNull(authorizeClaim);
        ArgumentNullException.ThrowIfNull(authorizeMove);
        return PublishCoreAsync(request, workspaceRoot, prepareResult, cancellationToken, syntheticDemo: false,
            authorizeClaim, authorizeMove);
    }

    /// <summary>Fixed, source-free Studio interchange example. No caller-supplied design,
    /// journal, backend evidence or promotion can enter this path.</summary>
    public Task<StudioPublicationReceipt> PublishDemoAsync(string workspaceRoot, CancellationToken token = default)
    {
        HwDesign design = StudioDemoDesign.Create();
        HwStructuralPreflightResult structural = new HardwareIrStructuralPreflight().Check(design, token);
        if (!structural.WellFormed) throw Refuse("Invalid synthetic Studio design.");
        byte[] preview = new StudioHwirPreviewSerializer().Serialize(design);
        StudioCompilerPublicationRequest request = new StudioCompilerPublicationRequest("synthetic-scalar", "Synthetic scalar demonstration",
            "demo-v1", new HwValidatedDesign(design, Sha(preview), structural.Diagnostics),
            new HwTargetDescription("demonstration", "none", "none"),
            [new CompilationStageRecord(CompilationStage.SourceAdmission, CompilationStageStatus.NotRun,
                "Synthetic preview only. No source admission, semantic HWIR validation, RTL or verification.")]);
        return PublishCoreAsync(request, workspaceRoot, static (receipt, _) => receipt, token, syntheticDemo: true);
    }

    private async Task<TResult> PublishCoreAsync<TResult>(StudioCompilerPublicationRequest request,
        string workspaceRoot, Func<StudioPublicationReceipt, IReadOnlyList<StudioArtifactReference>, TResult> prepareResult,
        CancellationToken cancellationToken, bool syntheticDemo,
        Func<Guid, CancellationToken, Task<bool>>? authorizeClaim = null,
        Func<Guid, string, CancellationToken, bool>? authorizeMove = null)
    {
        using var attempt = new PublicationAttempt<TResult>();
        try
        {
            return await StageAndMoveAsync(request, workspaceRoot, prepareResult, cancellationToken, syntheticDemo, attempt, authorizeMove)
                .ConfigureAwait(false);
        }
        catch (CompilerPublicationUnconfirmedException unknown) when (attempt.Owns(unknown))
        {
            return await attempt.ClaimAsync(unknown, cancellationToken, authorizeClaim).ConfigureAwait(false);
        }
    }

    private async Task<TResult> StageAndMoveAsync<TResult>(StudioCompilerPublicationRequest request,
        string workspaceRoot, Func<StudioPublicationReceipt, IReadOnlyList<StudioArtifactReference>, TResult> prepareResult,
        CancellationToken cancellationToken, bool syntheticDemo, PublicationAttempt<TResult> attempt,
        Func<Guid, string, CancellationToken, bool>? authorizeMove)
    {
        ArgumentNullException.ThrowIfNull(prepareResult);
        var prepared = PrepareSnapshot(request, syntheticDemo, cancellationToken);
        var payloads = prepared.Payloads;
        var currentManifest = prepared.CurrentManifest;
        var currentManifestBytes = prepared.CurrentManifestBytes;
        var snapshotDigest = prepared.SnapshotSha256;
        var publicationStatus = prepared.Status;

        var (root, snapshotsRoot) = OpenSnapshotWorkspace(workspaceRoot);

        string? temporaryManifest = null;
        try
        {
            // OpenOrCreate + an exclusive OS handle survives a prior process
            // crash: stale lock-file bytes do not permanently deny publication.
            // Keep this inode in place (never unlink a lock that another
            // process may already have opened).
            attempt.CommitLock = AcquireCommitLock(root.FullName);
            CleanupAbandonedStaging(root.FullName, cancellationToken);
            string current = Path.Combine(root.FullName, "studio.project.json");
            byte[]? previousPointer = null;
            if (File.Exists(current))
            {
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw Refuse("Existing manifest must not be a symlink.");
                byte[] bytes = await StudioCurrentSnapshotIntegrity.ReadManifestAsync(current, cancellationToken);
                previousPointer = bytes;
                if (request.ExpectedManifestSha256 is not null &&
                    Sha(bytes) != request.ExpectedManifestSha256)
                    throw Refuse("CWSP1307: Stale project pointer (CAS digest mismatch).");
                if (request.MappingCandidates is not null &&
                    request.ExpectedManifestSha256 is null)
                    throw Refuse("CWSP1307: Mapping update requires the current manifest CAS digest.");
                try
                {
                    StudioProjectManifest? previous = JsonSerializer.Deserialize<StudioProjectManifest>(
                        bytes, StudioVisualizationJson.Options);
                    if (previous?.SchemaVersion != StudioVisualizationSchemas.Project ||
                        previous.ProjectId != request.ProjectId)
                        throw Refuse("Existing workspace belongs to a different Studio project.");
                    // The expected manifest SHA alone only protects against a
                    // concurrent pointer change. Reconstruct the entire current
                    // CAS directory, including unindexed raw diagnostic files,
                    // before this pointer can be replaced.
                    try
                    {
                        await StudioCurrentSnapshotIntegrity.VerifyAsync(root.FullName,
                            previous, bytes, cancellationToken).ConfigureAwait(false);
                    }
                    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                    {
                        throw Refuse("CWSP1309: Unable to read current CAS snapshot safely (" +
                            ex.GetType().Name + ").");
                    }
                }
                catch (JsonException)
                {
                    throw Refuse("Existing Studio manifest is malformed; refusing overwrite.");
                }
            }
            // The precondition and Move overwrite mode must use the same observation.
            // A second Exists call can race a deletion or creation of the pointer.
            if (previousPointer is null && request.ExpectedManifestSha256 is not null)
                throw Refuse("CWSP1307: Expected manifest is absent.");
            if (request.RequireMissingManifest && previousPointer is not null)
                throw Refuse("CWSP1307: A concurrent publisher created the previously absent pointer.");
            if (request.RequireMissingManifest && request.ExpectedManifestSha256 is not null)
                throw Refuse("CWSP1307: Contradictory present/absent pointer CAS pins.");
            var (finalSnapshot, reused) = await InstallSnapshotAsync(root, snapshotsRoot,
                snapshotDigest, payloads, cancellationToken).ConfigureAwait(false);
            StudioPublicationReceipt receipt = new StudioPublicationReceipt(current, finalSnapshot, snapshotDigest,
                Sha(currentManifestBytes), reused, publicationStatus);
            TResult? result = prepareResult(receipt, Array.AsReadOnly(currentManifest.Artifacts.ToArray()));
            cancellationToken.ThrowIfCancellationRequested();
            Guid attemptId = Guid.NewGuid();
            string proposalPath = Path.Combine(root.FullName,
                ".studio-project-" + attemptId.ToString("N") + ".tmp");
            // Keep the original file object alive across rename. An
            // identical manifest from a previous attempt is not proof of commit.
            FileStream proposal = attempt.Writer = new FileStream(proposalPath, FileMode.CreateNew,
                FileAccess.ReadWrite, PublicationFileIdentity.WriterShare,
                81920, FileOptions.Asynchronous);
            temporaryManifest = proposalPath; // Cleanup ownership starts only after CreateNew succeeds.
            await proposal.WriteAsync(currentManifestBytes, cancellationToken);
            await proposal.FlushAsync(cancellationToken);
            proposal.Flush(flushToDisk: true);
            FileStream? witness = attempt.Witness = PublicationFileIdentity.RetainForMove(proposal);
            cancellationToken.ThrowIfCancellationRequested();
            if (authorizeMove is not null && !authorizeMove(attemptId, receipt.ManifestSha256, cancellationToken))
                throw Refuse("Host authority refused the staged publication.");
            // A callback or external writer may have changed the pointer while
            // the new snapshot was staged. Never overwrite an unexpected creation.
            if (previousPointer is not null)
            {
                byte[] latest = await StudioCurrentSnapshotIntegrity.ReadManifestAsync(current, cancellationToken);
                if (!latest.AsSpan().SequenceEqual(previousPointer))
                    throw Refuse("CWSP1307: Project pointer changed during publication.");
            }
            PublicationFileIdentity.RequireProposal(witness, temporaryManifest, currentManifestBytes, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            long started = System.Diagnostics.Stopwatch.GetTimestamp();
            try
            {
                File.Move(temporaryManifest, current, overwrite: previousPointer is not null);
                temporaryManifest = null;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                bool confirmed;
                try
                {
                    confirmed = await ConfirmPointerAfterMoveErrorAsync(root.FullName, current, proposalPath, previousPointer,
                        currentManifest, currentManifestBytes, receipt.ManifestSha256, error,
                        witness, started).ConfigureAwait(false);
                }
                catch (CompilerPublicationUnconfirmedException unknown)
                {
                    var bound = new CompilerPublicationUnconfirmedException(unknown.ProposedManifestSha256,
                        unknown.ObservedManifestSha256, unknown)
                    {
                        PublicationAttemptId = attemptId,
                        PredecessorManifestSha256 = previousPointer is null ? null : Sha(previousPointer)
                    };
                    if (witness is not null && !cancellationToken.IsCancellationRequested &&
                        unknown.InnerException is UnavailablePublicationRead)
                    {
                        attempt.Retain(bound, started, result, root.FullName, current, currentManifest, currentManifestBytes);
                        // Cleanup of an unresolved source belongs to the next lock holder.
                        temporaryManifest = null;
                    }
                    throw bound;
                }
                if (!confirmed) throw;
                temporaryManifest = null; // The source name no longer belongs to this attempt.
                return result;
            }
            if (witness is not null)
            {
                using var verification = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                verification.CancelAfter(RemainingPublicationTime(started));
                try
                {
                    RequirePublicationTime(started, verification.Token);
                    PublicationFileIdentity.RequireProposal(witness, current, currentManifestBytes, verification.Token);
                    RequirePublicationTime(started, verification.Token);
                }
                catch (Exception error) when (error is IOException or InvalidDataException or
                    UnauthorizedAccessException or OperationCanceledException)
                {
                    var unknown = new CompilerPublicationUnconfirmedException(receipt.ManifestSha256, null, error)
                    {
                        PublicationAttemptId = attemptId,
                        PredecessorManifestSha256 = previousPointer is null ? null : Sha(previousPointer)
                    };
                    if (!cancellationToken.IsCancellationRequested && error is IOException read && RetryableRead(read))
                        attempt.Retain(unknown, started, result, root.FullName, current, currentManifest, currentManifestBytes);
                    throw unknown;
                }
            }
            return result;
        }
        finally
        {
            // The outer scope keeps both the witness and lock for a pending read.
            if (temporaryManifest is not null && attempt.Writer is { } writer)
                PublicationFileIdentity.TryRemoveProposal(writer, attempt.Witness, temporaryManifest);
            // The persistent path prevents unlink/open races between publishers.
        }

    }

    /// <summary>Exact bytes for staging a Studio snapshot and its proposed workspace manifest.</summary>
    public sealed class PublicationProposal
    {
        internal PublicationProposal(string snapshotSha256, string manifestSha256,
            ImmutableArray<byte> manifest, ImmutableSortedDictionary<string, ImmutableArray<byte>> payloads)
        {
            SnapshotSha256 = snapshotSha256;
            ManifestSha256 = manifestSha256;
            Manifest = manifest;
            Payloads = payloads;
        }

        public string SnapshotSha256 { get; }
        public string ManifestSha256 { get; }
        public ImmutableArray<byte> Manifest { get; }
        public ImmutableSortedDictionary<string, ImmutableArray<byte>> Payloads { get; }
    }

    /// <summary>Builds a proposal in memory before any workspace or authority operation.</summary>
    public PublicationProposal PreparePublication(StudioCompilerPublicationRequest request,
        CancellationToken cancellationToken = default)
    {
        var prepared = PrepareSnapshot(request, syntheticDemo: false, cancellationToken);
        var payloads = ImmutableSortedDictionary.CreateBuilder<string, ImmutableArray<byte>>(StringComparer.Ordinal);
        foreach (var (name, bytes) in prepared.Payloads)
        {
            cancellationToken.ThrowIfCancellationRequested();
            payloads.Add(name, ImmutableArray.CreateRange(bytes));
        }
        var manifest = ImmutableArray.CreateRange(prepared.CurrentManifestBytes);
        string manifestSha256 = Sha(prepared.CurrentManifestBytes);
        cancellationToken.ThrowIfCancellationRequested();
        return new(prepared.SnapshotSha256, manifestSha256, manifest, payloads.ToImmutable());
    }

    /// <summary>Installs the content-addressed snapshot without replacing the project manifest.</summary>
    public async Task<string> StageSnapshotAsync(PublicationProposal proposal, string workspaceRoot,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(proposal);
        cancellationToken.ThrowIfCancellationRequested();
        SortedDictionary<string, byte[]> payloads = new(StringComparer.Ordinal);
        foreach (var (name, bytes) in proposal.Payloads)
        {
            cancellationToken.ThrowIfCancellationRequested();
            payloads.Add(name, bytes.ToArray());
        }
        var (root, snapshotsRoot) = OpenSnapshotWorkspace(workspaceRoot);
        using var commitLock = AcquireCommitLock(root.FullName);
        var (snapshotDirectory, _) = await InstallSnapshotAsync(root, snapshotsRoot,
            proposal.SnapshotSha256, payloads, cancellationToken).ConfigureAwait(false);
        return snapshotDirectory;
    }

    private static (DirectoryInfo Root, string SnapshotsRoot) OpenSnapshotWorkspace(string workspaceRoot)
    {
        if (string.IsNullOrWhiteSpace(workspaceRoot) ||
            !Path.IsPathFullyQualified(workspaceRoot) ||
            !Directory.Exists(workspaceRoot))
            throw Refuse("Publisher needs an existing absolute workspace root.");
        DirectoryInfo root = new DirectoryInfo(Path.GetFullPath(workspaceRoot));
        for (DirectoryInfo? parent = root; parent is not null; parent = parent.Parent)
            if ((parent.Attributes & FileAttributes.ReparsePoint) != 0)
                throw Refuse("A linked workspace root or ancestor is forbidden.");
        string snapshotsRoot = Path.Combine(root.FullName, "snapshots");
        if (Directory.Exists(snapshotsRoot) &&
            (File.GetAttributes(snapshotsRoot) & FileAttributes.ReparsePoint) != 0)
            throw Refuse("A linked snapshots directory is forbidden.");
        Directory.CreateDirectory(snapshotsRoot);
        return (root, snapshotsRoot);
    }

    private static async Task<(string Directory, bool Reused)> InstallSnapshotAsync(DirectoryInfo root,
        string snapshotsRoot, string snapshotDigest, SortedDictionary<string, byte[]> payloads,
        CancellationToken cancellationToken)
    {
        string finalSnapshot = Path.Combine(snapshotsRoot, snapshotDigest);
        bool reused;
        if (Directory.Exists(finalSnapshot))
        {
            if ((File.GetAttributes(finalSnapshot) & FileAttributes.ReparsePoint) != 0)
                throw Refuse("Snapshot directory is a symlink.");
            await VerifyExistingAsync(finalSnapshot, payloads, cancellationToken);
            reused = true;
        }
        else
        {
            string stagingDirectory = Path.Combine(root.FullName,
                ".studio-staging-" + Guid.NewGuid().ToString("N"));
            using var stagingWitness = PublicationDirectoryWitness.CreateNew(stagingDirectory);
            foreach ((string? name, byte[]? bytes) in payloads)
            {
                cancellationToken.ThrowIfCancellationRequested();
                string filePath = Path.Combine(stagingDirectory, name);
                await using FileStream output = new FileStream(filePath, FileMode.CreateNew,
                    FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous);
                await output.WriteAsync(bytes, cancellationToken);
                await output.FlushAsync(cancellationToken);
                output.Flush(flushToDisk: true);
            }
            stagingWitness.MoveTo(finalSnapshot, cancellationToken);
            reused = false;
        }
        // Includes newly staged snapshots: reject a damaged file before
        // any stable manifest replace. No repair of an existing snapshot.
        await VerifyExistingAsync(finalSnapshot, payloads, cancellationToken);
        return (finalSnapshot, reused);
    }

    private sealed record PreparedSnapshot(SortedDictionary<string, byte[]> Payloads,
        StudioProjectManifest CurrentManifest, byte[] CurrentManifestBytes, string SnapshotSha256,
        StudioPublicationStatus Status);

    // Build the exact snapshot and proposal bytes before opening the workspace.
    private PreparedSnapshot PrepareSnapshot(StudioCompilerPublicationRequest request, bool syntheticDemo,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        cancellationToken.ThrowIfCancellationRequested();
        if (!ValidName(request.BuildId) || !ValidName(request.ProjectId) ||
            string.IsNullOrWhiteSpace(request.Title) || request.Title.Length > 160 ||
            request.ValidatedDesign is null ||
            request.Stages is null || request.Target is null ||
            string.IsNullOrWhiteSpace(request.Target.Name) ||
            string.IsNullOrWhiteSpace(request.Target.Family))
            throw Refuse("Invalid project/build/target publication identity.");
        if (!Digest(request.ValidatedDesign.CanonicalDigest))
            throw Refuse("A pinned validated HWIR digest is required (not a proof).");
        if (request.SourceDigest is not null && !Digest(request.SourceDigest) ||
            request.BindingsLockDigest is not null && !Digest(request.BindingsLockDigest) ||
            request.ExpectedManifestSha256 is not null && !Digest(request.ExpectedManifestSha256))
            throw Refuse("Source and bindings-lock digests must be SHA-256.");

        if (request.Backend is { Accepted: false, Files.Count: > 0 })
            throw Refuse("A rejected backend result cannot publish partial RTL.");
        if (request.Backend is { Accepted: true, Files.Count: 0 })
            throw Refuse("Backend reported success but generated no RTL files.");
        if (request.Backend?.Files.Count > MaxBackendFiles || request.Supplements?.Count > MaxSupplements)
            throw Refuse("Too many artifacts for a bounded Studio publication.");

        StudioPublicationStatus publicationStatus = StudioCandidateEvidenceGate.Stages(request.Stages);
        if (syntheticDemo)
        {
            // The closed preview route publishes only the fixed example. A different
            // journal or real compilation evidence must never inherit its classification.
            if (publicationStatus != StudioPublicationStatus.Blocked ||
                request.Stages is not [{ Stage: CompilationStage.SourceAdmission, Status: CompilationStageStatus.NotRun }] ||
                request.Backend is not null || request.SourceDigest is not null ||
                request.BindingsLockDigest is not null || request.Supplements is { Count: > 0 })
                throw Refuse("Invalid synthetic preview evidence.");
            publicationStatus = StudioPublicationStatus.CandidateOnly;
        }
        // A status journal may describe RTL emission only if exact output bytes
        // accompany the publication, either as backend files or indexed
        // SystemVerilog supplements for independently emitted roots.
        CompilationStageRecord? emission = request.Stages.SingleOrDefault(s =>
            s.Stage == CircuitWeave.Orchestration.CompilationStage.RtlEmission);
        bool hasRtlOutput = request.Backend is { Accepted: true, Files.Count: > 0 } ||
            request.Supplements?.Any(a => a?.Kind == StudioArtifactKind.SystemVerilog) == true;
        if (emission is not null &&
            (emission.Status == CircuitWeave.Orchestration.CompilationStageStatus.Completed) != hasRtlOutput)
            throw Refuse("CWSP1310: RTL stage status contradicts emitted candidate bytes.");
        StudioCandidateEvidenceGate.StructuralIdentity(request.ValidatedDesign);
        bool includeHierarchy = request.StructuralGraphFormat == StudioVisualizationSchemas.GraphV2;
        if (request.StructuralGraphFormat is not (StudioVisualizationSchemas.Graph or StudioVisualizationSchemas.GraphV2) ||
            includeHierarchy && (!request.IncludeStructuralGraph || request.StructuralGraphRootArtifactId is null))
            throw Refuse("CWSP1303: Unsupported structural graph format or missing canonical hierarchy root.");
        string? graphRootPin = null;
        if (request.StructuralGraphRootArtifactId is { } graphRootId)
        {
            StudioSupplementArtifact[]? roots = request.Supplements?.Where(artifact => artifact?.Id == graphRootId).Take(2).ToArray();
            if (!request.IncludeStructuralGraph || roots is not [{ Kind: StudioArtifactKind.HardwareIr, Unindexed: false } graphRoot] ||
                graphRoot.Sha256 != Sha(graphRoot.Bytes) ||
                !graphRoot.Bytes.AsSpan().SequenceEqual(new CanonicalHwirSerializer().Serialize(request.ValidatedDesign)))
                throw Refuse("CWSP1303: Structural graph root does not match the retained canonical HWIR.");
            graphRootPin = graphRoot.Sha256;
        }
        StudioExportBundle bundle = _exporter.Export(request.ValidatedDesign.Design,
            new StudioExportOptions(request.ProjectId, request.Title)
            { IncludeStructuralGraph = request.IncludeStructuralGraph, StructuralGraphCanonicalHwirSha256 = graphRootPin,
                StructuralGraphFormat = request.StructuralGraphFormat },
            cancellationToken);
        if (bundle.Graph.Trust != StudioDocumentTrust.StructuralOnly ||
            bundle.Graph.SchemaVersion != request.StructuralGraphFormat ||
            bundle.Project.SchemaVersion != StudioVisualizationSchemas.Project ||
            bundle.Project.DefaultGraphArtifactId != "hwir")
            throw Refuse("Compiler candidate cannot be promoted by an exporter.");
        if (includeHierarchy)
        {
            StudioGraphSnapshot expected = HwirStudioHierarchyProjection.ProjectGraph(request.ValidatedDesign.Design,
                request.ProjectId, request.Title, cancellationToken);
            // Provenance is checked against the retained canonical artifact below.
            StudioGraphSnapshot actual = bundle.Graph with { Provenance = null };
            if (!StudioVisualizationJson.Serialize(expected).AsSpan().SequenceEqual(StudioVisualizationJson.Serialize(actual)) ||
                !StudioVisualizationJson.Serialize(new HwirOriginSourceMapProvider().Build(expected)).AsSpan()
                    .SequenceEqual(StudioVisualizationJson.Serialize(bundle.SourceMap)))
                throw Refuse("CWSP1303: Structural graph or source map differs from its canonical HWIR.");
        }
        else if (bundle.Graph.Hierarchy is not null)
            throw Refuse("CWSP1303: Unrequested structural hierarchy.");
        if (bundle.SourceMap.SchemaVersion != StudioVisualizationSchemas.SourceMap ||
            bundle.SourceMap.Completeness != "partial" ||
            bundle.SourceMap.SnapshotId != bundle.Graph.SnapshotId ||
            bundle.SourceMap.Mappings.Any(m => m is null || m.RtlSignal is not null) ||
            bundle.Graph.Nodes.GroupBy(n => n.Id, StringComparer.Ordinal).Any(g => g.Count() != 1) ||
            !bundle.Files.TryGetValue("source-map.json", out byte[]? sourceMapBytes) ||
            !bundle.Files.TryGetValue("graph.json", out byte[]? graphBytes) ||
            !sourceMapBytes.SequenceEqual(StudioVisualizationJson.Serialize(bundle.SourceMap)) ||
            !graphBytes.SequenceEqual(StudioVisualizationJson.Serialize(bundle.Graph)))
            throw Refuse("CWSP1302: Exporter forged a qualified graph/source map or mismatched its bytes.");

        SortedDictionary<string, byte[]> payloads = new SortedDictionary<string, byte[]>(StringComparer.Ordinal);
        HashSet<string> payloadNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach ((string? name, byte[]? bytes) in bundle.Files)
        {
            if (name == "studio.project.json") continue;
            AddPayload(name, bytes);
        }
        List<StudioArtifactReference> artifacts = bundle.Project.Artifacts.ToList();
        StudioArtifactReference[] projectedGraph = artifacts.Where(artifact => artifact.Kind == StudioArtifactKind.StructuralGraph ||
            artifact.Id == StudioArtifactBundleExporter.StructuralGraphArtifactId).ToArray();
        if (request.IncludeStructuralGraph)
        {
            if (projectedGraph is not [{ Kind: StudioArtifactKind.StructuralGraph,
                    Id: StudioArtifactBundleExporter.StructuralGraphArtifactId, RelativePath: "graph.json",
                    MediaType: StudioArtifactBundleExporter.StructuralGraphMediaType }] ||
                artifacts.SingleOrDefault(artifact => artifact.Id == "hwir") is not
                    { Kind: StudioArtifactKind.HardwareIr, Sha256: { } hwirPin } ||
                bundle.Graph.SnapshotId != request.ProjectId ||
                bundle.Graph.Provenance != new StudioProvenance(null, null, graphRootPin ?? hwirPin, null, null, null))
                throw Refuse("CWSP1303: Structural graph is missing or differs from its HWIR preview pin.");
        }
        else if (projectedGraph.Length != 0)
            throw Refuse("CWSP1303: Unrequested structural graph artifact.");
        List<StudioCandidateEvidenceGate.PublishedRtl> rtlEntries = new List<StudioCandidateEvidenceGate.PublishedRtl>();
        if (artifacts.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != artifacts.Count ||
            artifacts.Any(a => !ValidName(a.Id) || !ValidFileName(a.RelativePath) ||
                !payloads.TryGetValue(a.RelativePath, out byte[]? raw) ||
                a.Sha256 != Sha(raw) || a.ByteLength != raw.LongLength))
            throw Refuse("CWSP1303: Exporter artifact identity/hash mismatch.");

        if (request.Backend is { Accepted: true } backend)
        {
            if (backend.Files is null || backend.Files.Any(f => f is null))
                throw Refuse("CWSP1303: Missing backend output file.");
            HashSet<string> rtlPaths = new HashSet<string>(StringComparer.Ordinal);
            int index = 0;
            foreach (RtlSourceFile? rtl in backend.Files.OrderBy(f => f.Path, StringComparer.Ordinal))
            {
                if (rtl is null || string.IsNullOrWhiteSpace(rtl.Path) ||
                    !rtl.Path.EndsWith(".sv", StringComparison.OrdinalIgnoreCase) &&
                    !rtl.Path.EndsWith(".v", StringComparison.OrdinalIgnoreCase))
                    throw Refuse("Backend RTL must be a named .sv or .v source.");
                if (!rtlPaths.Add(rtl.Path))
                    throw Refuse("CWSP1303: Duplicate backend RTL output path.");
                if (rtl.Content is null || Path.IsPathRooted(rtl.Path) ||
                    rtl.Path.Split('/').Any(x => x is "" or "." or "..") ||
                    rtl.Path.Contains('\\'))
                    throw Refuse("CWSP1306: Backend RTL path is unsafe.");
                byte[] bytes = Encoding.UTF8.GetBytes(rtl.Content);
                if (!Digest(rtl.Sha256) || Sha(bytes) != rtl.Sha256)
                    throw Refuse("RTL bytes do not match backend SHA-256.");
                string fileName = $"rtl-{index++:D3}.sv";
                AddPayload(fileName, bytes);
                rtlEntries.Add(new(rtl.Path, fileName, rtl.Sha256));
                artifacts.Add(Reference("rtl-" + (index - 1).ToString("D3"),
                    StudioArtifactKind.SystemVerilog, fileName, "text/x-systemverilog", bytes));
            }
        }
        if (request.Supplements is not null)
        {
            HashSet<string> ids = new HashSet<string>(artifacts.Select(a => a.Id), StringComparer.Ordinal);
            foreach (StudioSupplementArtifact? item in request.Supplements.OrderBy(a => a.Id, StringComparer.Ordinal))
            {
                if (item is not null && item.Id is "producer-build-state" or "producer-provenance" or "producer-rtl-mapping")
                    throw Refuse("CWSP1303: Supplement ID is reserved for producer artifacts.");
                if (item is null || !ValidName(item.Id) || !ValidFileName(item.FileName) ||
                    !SupplementalKinds.Contains(item.Kind) ||
                    !ids.Add(item.Id) || !Digest(item.Sha256) ||
                    item.Bytes is null || Sha(item.Bytes) != item.Sha256)
                    throw Refuse("Supplement is unsafe, duplicated, unrecognized or hash-mismatched.");
                if (item.Kind == StudioArtifactKind.VerificationReport)
                    throw Refuse("CWSP1302: Caller-supplied verification reports cannot assert proof.");
                if (item.Unindexed && item.Kind != StudioArtifactKind.CandidateRunProvenance)
                    throw Refuse("CWSP1302: Only unqualified raw candidate provenance may remain unindexed.");
                bool cycleTrace = StudioCandidateEvidenceGate.TraceSupplement(item);
                AddPayload(item.FileName, item.Bytes);
                byte[] frozenBytes = payloads[item.FileName];
                if (Sha(frozenBytes) != item.Sha256)
                    throw Refuse("CWSP1303: Supplement changed while being copied.");
                // Cycle schema has no artifact enum value in Studio v1. Reusing
                // RetireTrace in the root manifest would mislead a v1 consumer.
                // Keep cycle JSONL content-addressed but unindexed until schema parity.
                if (!cycleTrace && !item.Unindexed)
                    artifacts.Add(Reference(item.Id, item.Kind, item.FileName,
                        ContentType(item.Kind), frozenBytes));
            }
        }
        StudioBuildState buildState = new StudioBuildState(
            StudioPublishingSchemas.BuildState, request.ProjectId, request.BuildId,
            publicationStatus,
            request.ValidatedDesign.CanonicalDigest,
            request.SourceDigest, request.BindingsLockDigest,
            request.Target.Name, request.Target.Family,
            request.ValidatedDesign.Design.Toolchain.BackendId,
            request.Target.ToolchainDigest,
            request.Stages.OrderBy(s => s.Stage).Select(s => new StudioCompilationStageView(
                s.Stage.ToString(), System.Text.Json.JsonNamingPolicy.CamelCase.ConvertName(s.Status.ToString()), s.Message)).ToArray(),
            "STRUCTURAL ONLY — an artifact digest or a backend status does not certify C#↔RTL.");
        byte[] buildStateBytes = StudioVisualizationJson.Serialize(buildState);
        AddPayload("studio-build-state.json", buildStateBytes);
        // Producer metadata is deliberately NOT indexed as VerificationReport:
        // a v1 consumer might treat that enum as an independently verified badge.
        // These immutable, versioned sidecars require a separately gated consumer.

        byte[] provenance = StudioCandidateEvidenceGate.Provenance(request,
            publicationStatus, payloads, rtlEntries);
        AddPayload("studio-provenance.json", provenance);
        // The provenance sidecar remains candidate-only and unindexed in Studio v1.

        if (request.MappingCandidates is not null)
        {
            if (request.Backend is not { Accepted: true })
                throw Refuse("CWSP1306: Candidate mapping requires actual backend RTL output.");
            byte[] mappingBytes = StudioCandidateEvidenceGate.Mapping(request, bundle.Graph,
                request.Backend.Files);
            AddPayload("rtl-mapping-candidate.json", mappingBytes);
            // A lexical mapping proposal is not a VerificationReport.
        }
        if (artifacts.Select(a => a.Id).Distinct(StringComparer.Ordinal).Count() != artifacts.Count ||
            artifacts.Select(a => a.RelativePath).Distinct(StringComparer.OrdinalIgnoreCase).Count() != artifacts.Count ||
            !artifacts.Any(a => a.Id == bundle.Project.DefaultGraphArtifactId))
            throw Refuse("CWSP1303: Ambiguous artifact inventory or missing default graph.");

        if (payloads.Values.Sum(x => (long)x.Length) > MaxTotal)
            throw Refuse("Publication exceeds bounded 128 MiB payload budget.");

        StudioProjectManifest snapshotManifest = bundle.Project with
        {
            Artifacts = artifacts.OrderBy(a => a.Id, StringComparer.Ordinal).ToArray()
        };
        byte[] snapshotManifestBytes = StudioVisualizationJson.Serialize(snapshotManifest);
        AddPayload("studio.project.json", snapshotManifestBytes);
        if (payloads.Values.Sum(x => (long)x.Length) > MaxTotal)
            throw Refuse("CWSP1303: Snapshot including its manifest exceeds 128 MiB.");

        // The self-contained manifest is included in the content address.
        StringBuilder digestBuilder = new StringBuilder("CircuitWeave/StudioSnapshot/v2\n");
        foreach ((string? name, byte[]? bytes) in payloads)
            digestBuilder.Append(name).Append(':').Append(bytes.LongLength)
                .Append(':').Append(Sha(bytes)).Append('\n');
        string snapshotDigest = Sha(Encoding.UTF8.GetBytes(digestBuilder.ToString()));
        string relativeFolder = "snapshots/" + snapshotDigest;
        StudioProjectManifest currentManifest = snapshotManifest with
        {
            Artifacts = snapshotManifest.Artifacts.Select(a =>
                a with { RelativePath = relativeFolder + "/" + a.RelativePath }).ToArray()
        };
        byte[] currentManifestBytes = StudioVisualizationJson.Serialize(currentManifest);
        if (currentManifestBytes.Length > StudioCurrentSnapshotIntegrity.MaxManifestBytes ||
            snapshotManifestBytes.Length > StudioCurrentSnapshotIntegrity.MaxManifestBytes)
            throw Refuse("Published manifests must fit the restart reader budget.");

        return new(payloads, currentManifest, currentManifestBytes, snapshotDigest, publicationStatus);

        void AddPayload(string name, byte[] bytes)
        {
            if (!ValidFileName(name) || bytes is null || bytes.Length == 0 ||
                bytes.Length > MaxArtifact || payloads.Count >= MaximumSnapshotFiles || !payloadNames.Add(name))
                throw Refuse("Invalid, duplicate, empty or oversized payload: " + name);
            // Do not retain caller-owned mutable arrays across CAS/hash/staging.
            payloads.Add(name, (byte[])bytes.Clone());
        }
    }

    private static async Task<bool> ConfirmPointerAfterMoveErrorAsync(string workspace, string pointer,
        string proposalPath, byte[]? previous, StudioProjectManifest proposed, byte[] proposedBytes, string proposedSha256, Exception moveError,
        FileStream? proposal, long started)
    {
        using CancellationTokenSource reconciliation = new CancellationTokenSource(RemainingPublicationTime(started));
        string? observedSha256 = null;
        try
        {
            // Only reads may repeat. The original result, descriptor and lock remain
            // live, and all scans share one deadline and one observation history.
            for (int delayMs = 50; ; delayMs *= 3)
            {
                try
                {
                    RequirePublicationTime(started, reconciliation.Token);
                    bool confirmed = await VerifyAttemptAsync().ConfigureAwait(false);
                    RequirePublicationTime(started, reconciliation.Token);
                    return confirmed;
                }
                catch (IOException unavailable) when (delayMs <= 450 && RetryableRead(unavailable))
                {
                    await Task.Delay(delayMs, reconciliation.Token).ConfigureAwait(false);
                }
            }
        }
        catch (Exception error) when (error is IOException or InvalidDataException or UnauthorizedAccessException or
            JsonException or OperationCanceledException or ArgumentException or InvalidOperationException)
        {
            throw new CompilerPublicationUnconfirmedException(proposedSha256, observedSha256,
                error is IOException read && RetryableRead(read)
                    ? new UnavailablePublicationRead(moveError, read)
                    : new AggregateException(moveError, error));
        }

        async Task<bool> VerifyAttemptAsync()
        {
            byte[] observed;
            try
            {
                observed = await StudioCurrentSnapshotIntegrity.ReadManifestAsync(pointer, reconciliation.Token)
                    .ConfigureAwait(false);
            }
            catch (FileNotFoundException) when (previous is null && observedSha256 is null)
            {
                return RefuseIfProposalStillPrivate();
            }
            bool previouslyObserved = observedSha256 is not null;
            observedSha256 = Sha(observed);
            if (previouslyObserved && !observed.AsSpan().SequenceEqual(proposedBytes))
                throw new InvalidDataException("Publication pointer changed during recovery.");
            if (previous is not null && observed.AsSpan().SequenceEqual(previous))
            {
                if (!observed.AsSpan().SequenceEqual(proposedBytes)) return RefuseIfProposalStillPrivate();
                if (proposal is null)
                    throw new InvalidDataException("The proposed pointer already existed before the interrupted move.");
            }
            if (observed.AsSpan().SequenceEqual(proposedBytes))
            {
                byte[] confirmed = await VerifyInstalledAsync(workspace, pointer, proposed, proposedBytes,
                    proposal, reconciliation.Token).ConfigureAwait(false);
                if (confirmed.AsSpan().SequenceEqual(proposedBytes)) return true;
                observedSha256 = Sha(confirmed);
            }
            throw new InvalidDataException("Publication pointer differs from the original proposal.");
        }

        bool RefuseIfProposalStillPrivate()
        {
            if (proposal is null)
                throw new InvalidDataException("Publication recovery requires the original proposal handle.");
            PublicationFileIdentity.RequireProposal(proposal, proposalPath, proposedBytes, reconciliation.Token);
            return false;
        }
    }

    private static readonly TimeSpan PublicationAttemptTimeout = TimeSpan.FromSeconds(15);

    private static TimeSpan RemainingPublicationTime(long started)
    {
        TimeSpan remaining = PublicationAttemptTimeout - System.Diagnostics.Stopwatch.GetElapsedTime(started);
        return remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    private static void RequirePublicationTime(long started, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (RemainingPublicationTime(started) == TimeSpan.Zero)
            throw new OperationCanceledException("Publication verification exceeded the original attempt deadline.", token);
    }

    private sealed class UnavailablePublicationRead(Exception moveError, IOException readError)
        : AggregateException(moveError, readError);

    private static bool RetryableRead(IOException error) =>
        error is not (StudioVisualizationException or FileNotFoundException or DirectoryNotFoundException or
            EndOfStreamException or PathTooLongException);

    /// <summary>Revalidates the content-addressed snapshot described by already pinned pointer bytes.</summary>
    public static Task VerifySnapshotIntegrityAsync(string workspace, ReadOnlyMemory<byte> pointer,
        CancellationToken token = default)
    {
        token.ThrowIfCancellationRequested();
        if (pointer.Length is < 1 or > StudioCurrentSnapshotIntegrity.MaxManifestBytes)
            throw Refuse("CWSP1309: Invalid Studio manifest length.");
        byte[] owned = pointer.ToArray();
        var options = new JsonSerializerOptions(StudioVisualizationJson.Options) { AllowDuplicateProperties = false };
        var manifest = JsonSerializer.Deserialize<StudioProjectManifest>(owned, options)
            ?? throw Refuse("CWSP1309: Invalid Studio manifest.");
        return StudioCurrentSnapshotIntegrity.VerifyAsync(workspace, manifest, owned, token);
    }

    private static async Task<byte[]> VerifyInstalledAsync(string workspace, string pointer,
        StudioProjectManifest proposed, byte[] proposedBytes, FileStream? witness, CancellationToken token)
    {
        using var installed = PublicationFileIdentity.HoldInstalled(witness, pointer, proposedBytes.Length);
        await StudioCurrentSnapshotIntegrity.VerifyAsync(workspace, proposed, proposedBytes, token).ConfigureAwait(false);
        byte[] confirmed = await StudioCurrentSnapshotIntegrity.ReadManifestAsync(pointer, token).ConfigureAwait(false);
        token.ThrowIfCancellationRequested();
        if (confirmed.AsSpan().SequenceEqual(proposedBytes))
            PublicationFileIdentity.RequireProposal(witness, pointer, proposedBytes, token);
        token.ThrowIfCancellationRequested();
        return confirmed;
    }

    // Private to one publisher call. No path, delegate or result escapes with
    // an unconfirmed exception. There is deliberately no write operation here.
    private sealed class PublicationAttempt<TResult> : IDisposable
    {
        internal IDisposable? CommitLock;
        internal FileStream? Writer;
        internal FileStream? Witness;
        private sealed record Pending(CompilerPublicationUnconfirmedException Failure, long Started,
            TResult Result, string Workspace, string Pointer, StudioProjectManifest Manifest, byte[] Bytes);
        private Pending? _pending;

        internal void Retain(CompilerPublicationUnconfirmedException failure, long started, TResult result,
            string workspace, string pointer, StudioProjectManifest manifest, byte[] bytes) =>
            _pending = new(failure, started, result, workspace, pointer, manifest, bytes);

        internal bool Owns(CompilerPublicationUnconfirmedException failure) =>
            ReferenceEquals(_pending?.Failure, failure);

        internal async Task<TResult> ClaimAsync(CompilerPublicationUnconfirmedException failure, CancellationToken caller,
            Func<Guid, CancellationToken, Task<bool>>? authorizeClaim)
        {
            var pending = Interlocked.Exchange(ref _pending, null);
            if (pending is null || !ReferenceEquals(pending.Failure, failure) || Witness is null || CommitLock is null)
                throw failure;
            TimeSpan remaining = RemainingPublicationTime(pending.Started);
            TimeSpan minimum = authorizeClaim is null ? TimeSpan.FromMilliseconds(1350) : TimeSpan.Zero;
            if (remaining <= minimum || caller.IsCancellationRequested) throw failure;
            using var deadline = CancellationTokenSource.CreateLinkedTokenSource(caller);
            deadline.CancelAfter(remaining);
            var token = deadline.Token;
            string? observed = failure.ObservedManifestSha256;
            try
            {
                if (authorizeClaim is null)
                    await Task.Delay(minimum, token).ConfigureAwait(false);
                else
                {
                    if (failure.PublicationAttemptId is not { } id || id == Guid.Empty)
                        throw failure;
                    bool authorized;
                    try { authorized = await authorizeClaim(id, token).WaitAsync(token).ConfigureAwait(false); }
                    catch (Exception error) when (error is not OutOfMemoryException)
                    {
                        authorized = false;
                    }
                    if (!authorized) throw failure;
                }
                RequirePublicationTime(pending.Started, token);
                byte[] current = await StudioCurrentSnapshotIntegrity.ReadManifestAsync(pending.Pointer, token)
                    .ConfigureAwait(false);
                observed = Sha(current);
                if (observed != failure.ProposedManifestSha256 || !current.AsSpan().SequenceEqual(pending.Bytes))
                    throw new InvalidDataException("Original publication proposal is no longer installed.");
                byte[] final = await VerifyInstalledAsync(pending.Workspace, pending.Pointer, pending.Manifest,
                    pending.Bytes, Witness, token).ConfigureAwait(false);
                observed = Sha(final);
                if (!final.AsSpan().SequenceEqual(pending.Bytes))
                    throw new InvalidDataException("Publication changed during the original result claim.");
                RequirePublicationTime(pending.Started, token);
                return pending.Result;
            }
            catch (Exception error) when (!ReferenceEquals(error, failure) && error is
                (IOException or InvalidDataException or UnauthorizedAccessException or JsonException or
                    OperationCanceledException or ArgumentException or InvalidOperationException))
            {
                throw new CompilerPublicationUnconfirmedException(failure.ProposedManifestSha256, observed,
                    new AggregateException(failure, error))
                {
                    PublicationAttemptId = failure.PublicationAttemptId,
                    PredecessorManifestSha256 = failure.PredecessorManifestSha256
                };
            }
        }

        internal void CloseFiles()
        {
            try { Witness?.Dispose(); }
            finally { if (!ReferenceEquals(Witness, Writer)) Writer?.Dispose(); }
            Witness = Writer = null;
        }

        public void Dispose()
        {
            _pending = null;
            try { CloseFiles(); }
            finally { CommitLock?.Dispose(); }
        }
    }

    private static void CleanupAbandonedStaging(string root, CancellationToken token)
    {
        string[] rootEntries = Directory.EnumerateFileSystemEntries(root)
            .Take(MaximumSnapshotFiles + 1).ToArray();
        if (rootEntries.Length > MaximumSnapshotFiles)
            throw Refuse("Publisher workspace inventory exceeds the bounded recovery limit.");
        string[] abandoned = rootEntries.Where(p =>
            {
                token.ThrowIfCancellationRequested();
                string name = Path.GetFileName(p);
                string? id = null;
                if (name.StartsWith(".studio-staging-", StringComparison.Ordinal))
                    id = name[".studio-staging-".Length..];
                else if (name.StartsWith(".studio-project-", StringComparison.Ordinal) &&
                    name.EndsWith(".tmp", StringComparison.Ordinal))
                    id = name[".studio-project-".Length..^".tmp".Length];
                return id is { Length: 32 } &&
                    id.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
            }).ToArray();
        if (abandoned.Length > MaximumSnapshotFiles)
            throw Refuse("Abandoned publisher staging exceeds the root marker limit.");
        foreach (string path in abandoned)
        {
            FileAttributes attributes = File.GetAttributes(path);
            bool directory = Path.GetFileName(path).StartsWith(".studio-staging-", StringComparison.Ordinal);
            if ((attributes & FileAttributes.ReparsePoint) != 0 ||
                ((attributes & FileAttributes.Directory) != 0) != directory)
                throw Refuse("Unexpected abandoned publisher staging entry.");
            if (!directory)
            {
                if (new FileInfo(path).Length > StudioCurrentSnapshotIntegrity.MaxManifestBytes)
                    throw Refuse("Oversized abandoned manifest proposal.");
                // Reopen the abandoned marker and delete only that same file
                // identity. A path-only delete could remove a replacement that
                // appeared after the bounded directory scan.
                try
                {
                    // Recovery must permit the conditional delete helper to
                    // open the same marker with DELETE access on Windows.
                    // WriterShare is intentionally stricter for live proposals;
                    // this read-only abandoned-marker handle is a separate path.
                    FileShare recoveryShare = PublicationFileIdentity.WriterShare | FileShare.Delete;
                    using FileStream writer = new(path, FileMode.Open, FileAccess.Read,
                        recoveryShare);
                    PublicationFileIdentity.TryRemoveProposal(writer, null, path);
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or
                    InvalidDataException or ObjectDisposedException) { }
                continue;
            }

            // Publisher staging is flat. Never recursively delete an unexpected
            // tree merely because its parent resembles a reserved staging name.
            using var witness = new PublicationDirectoryWitness(path);
            string[] files = Directory.EnumerateFileSystemEntries(path).Take(MaximumSnapshotFiles + 1).ToArray();
            if (files.Length > MaximumSnapshotFiles)
                throw Refuse("Abandoned publisher staging exceeds the file limit.");
            long total = 0;
            foreach (string file in files)
            {
                token.ThrowIfCancellationRequested();
                FileInfo info = new(file);
                if (!ValidFileName(info.Name) || (info.Attributes & (FileAttributes.Directory | FileAttributes.ReparsePoint)) != 0 ||
                    info.Length > MaxArtifact || (total += info.Length) > MaxTotal)
                    throw Refuse("Unexpected abandoned publisher staging content.");
            }
            token.ThrowIfCancellationRequested();
            // Child paths have no retained file identity. A replacement
            // between enumeration and delete could remove another file;
            // leave populated stages for a recovery owner with a
            // conditional child-unlink primitive.
            witness.RequireSource(path);
            if (files.Length != 0)
                continue;
            if (OperatingSystem.IsLinux())
                continue;
            Directory.Delete(path, recursive: false);
        }
    }

    private static async Task VerifyExistingAsync(
        string folder, IReadOnlyDictionary<string, byte[]> expected,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        StudioCurrentSnapshotIntegrity.RequireUnlinkedDirectory(folder);
        string[] actual = Directory.EnumerateFileSystemEntries(folder).Take(expected.Count + 1).ToArray();
        if (actual.Length != expected.Count ||
            actual.Any(path => !expected.ContainsKey(Path.GetFileName(path))))
            throw Refuse("An existing content-addressed snapshot differs from the expected file set.");
        Dictionary<string, (long Length, DateTime Written, string Sha256)> inventory = new(StringComparer.Ordinal);
        foreach ((string? name, byte[]? bytes) in expected)
        {
            string path = Path.Combine(folder, name);
            string digest = await StudioCurrentSnapshotIntegrity.ReadArtifactShaAsync(path, bytes.LongLength,
                cancellationToken).ConfigureAwait(false);
            if (digest != Sha(bytes))
                throw Refuse("Existing snapshot bytes differ from their content address.");
            inventory.Add(name, (bytes.LongLength, File.GetLastWriteTimeUtc(path), digest));
        }
        await StudioCurrentSnapshotIntegrity.RequireUnchangedInventoryAsync(folder, inventory, cancellationToken)
            .ConfigureAwait(false);
    }

    private static StudioArtifactReference Reference(
        string id, StudioArtifactKind kind, string path, string contentType, byte[] bytes) =>
        new(id, kind, path, Sha(bytes), bytes.LongLength, contentType);

    private static string ContentType(StudioArtifactKind kind) => kind switch
    {
        StudioArtifactKind.SystemVerilog => "text/x-systemverilog",
        StudioArtifactKind.Mlir => "text/plain",
        StudioArtifactKind.VcdWaveform => "text/plain",
        StudioArtifactKind.FstWaveform => "application/octet-stream",
        StudioArtifactKind.RetireTrace => "application/x-ndjson",
        StudioArtifactKind.HardwareBindings or StudioArtifactKind.VerificationReport
            or StudioArtifactKind.ToolchainLock or StudioArtifactKind.SourceInventory or StudioArtifactKind.BridgeProvenance or StudioArtifactKind.CapturedSources or StudioArtifactKind.SourceDependencies or StudioArtifactKind.CandidateRunProvenance => "application/json",
        _ => "application/octet-stream"
    };

    private static bool ValidName(string? value) =>
        value is { Length: >= 1 and <= 64 } &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    private static bool ValidFileName(string? value) =>
        value is { Length: >= 1 and <= 120 } &&
        !value.StartsWith('.') && !value.EndsWith('.') &&
        value.All(c => char.IsAsciiLetterOrDigit(c) || c is '_' or '-' or '.');

    private static bool Digest(string? sha) =>
        sha is { Length: 64 } && sha.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    private static string Sha(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();

    private static StudioVisualizationException Refuse(string reason) => new(reason);
}
