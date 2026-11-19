using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Backend;
using CircuitWeave.Bindings;
using CircuitWeave.Bindings.Resolution;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Frontend.Roslyn.Bridge;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

/// <summary>
/// Opt-in, Core-owned Bridge-v2 -> independent Roslyn/P02 -> existing candidate coordinator.
/// External SHA pins and manifest approval are caller-provided prerequisites, NOT a Git
/// attestation; a Bridge Candidate status never authorizes a binding or RTL acceptance.
/// </summary>
public static class QualifiedBridgeCandidatePipeline
{
    private const int MaxRequest = 4 * 1024 * 1024;
    private static readonly UTF8Encoding StrictUtf8 = new(false, true);
    private static readonly JsonSerializerOptions StrictJson = new()
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        PropertyNameCaseInsensitive = false
    };

    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            if (args.Length < 2 || args[0] != "pipeline" || args[1] != "qualified-candidate")
                return 2;
            string[] required =
            [
                "--request", "--request-sha256", "--manifest", "--approved-manifest-sha256",
                "--lock", "--lock-sha256", "--index", "--index-sha256",
                "--closure-sha256", "--bridge-workspace", "--assembly-name",
                "--binding-id", "--sessions-root"
            ];
            var options = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
                if (i + 1 >= args.Length || !required.Contains(args[i], StringComparer.Ordinal) &&
                        args[i] != "--timeout-seconds" ||
                    !options.TryAdd(args[i], args[i + 1]) || string.IsNullOrWhiteSpace(args[i + 1]))
                    throw new InvalidDataException("CW-R3: unknown, empty or repeated option.");
            if (required.Any(key => !options.ContainsKey(key)))
                throw new InvalidDataException("CW-R3: all externally pinned options are required.");
            int timeout = options.TryGetValue("--timeout-seconds", out string? seconds)
                ? int.Parse(seconds, System.Globalization.CultureInfo.InvariantCulture) : 120;
            if (timeout is < 1 or > 3600)
                throw new InvalidDataException("CW-R3: timeout outside 1..3600 seconds.");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeout));
            HardwareBuildReceipt receipt = await ExecuteAsync(options, cts.Token).ConfigureAwait(false);
            byte[] stageBytes = File.ReadAllBytes(receipt.Path);
            if (Convert.ToHexString(SHA256.HashData(stageBytes)).ToLowerInvariant() != receipt.ReceiptSha256)
                throw new InvalidDataException("CW-R3: published stage bytes drifted before reporting.");
            using JsonDocument stageDoc = JsonDocument.Parse(stageBytes);
            JsonElement stageStatuses = stageDoc.RootElement.GetProperty("stages").Clone();
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                schemaVersion = receipt.SchemaVersion,
                profile = receipt.Profile,
                status = receipt.TerminalState,
                receipt = receipt.Path,
                sha256 = receipt.ReceiptSha256,
                accepted = false,
                stages = stageStatuses,
                note = "Core/P02 source qualification is not RTL proof. Native backend/evidence NotRun or Blocked."
            }));
            return receipt.TerminalState == "UnqualifiedCandidate" ? 0 : 2;
        }
        catch (OperationCanceledException)
        {
            Console.Error.WriteLine("CWO0811: qualified candidate cancelled; no cached evidence.");
            return 3;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException
            or ArgumentException or InvalidOperationException or JsonException or FormatException
            or OverflowException or HardwareBindingLockException or HardwareManifestException
            or IndependentBindingSourceRefusal)
        {
            Console.Error.WriteLine("CW-R3: fail-closed (" + ex.GetType().Name + "): " + ex.Message);
            return 2;
        }
    }

    private static async Task<HardwareBuildReceipt> ExecuteAsync(
        IReadOnlyDictionary<string, string> options, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        byte[] requestBytes = Pinned(options["--request"], MaxRequest, options["--request-sha256"]);
        byte[] manifestBytes = Pinned(options["--manifest"], MaxRequest,
            options["--approved-manifest-sha256"]);
        byte[] lockBytes = Pinned(options["--lock"], MaxRequest, options["--lock-sha256"]);
        byte[] indexBytes = Pinned(options["--index"], BridgeSegmentIndexImporterV2.MaxIndexBytes,
            options["--index-sha256"]);
        using (JsonDocument requestDocument = JsonDocument.Parse(requestBytes, new JsonDocumentOptions
        {
            AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 64
        }))
            RejectDuplicateFields(requestDocument.RootElement);
        HardwareCompilationRequest untrustedRequest = JsonSerializer.Deserialize<HardwareCompilationRequest>(
            requestBytes, StrictJson) ?? throw new InvalidDataException("CW-R3: missing request.");
        if (untrustedRequest.Session is not null ||
            !string.IsNullOrEmpty(untrustedRequest.VerificationWorkspace) ||
            untrustedRequest.PreEmissionOptimization is not null ||
            untrustedRequest.BindingLock is not null || untrustedRequest.Manifest is not null ||
            untrustedRequest.Source?.Toolchain is null || untrustedRequest.Binding?.Source is null ||
            untrustedRequest.Target is null || untrustedRequest.BackendOptions is null)
            throw new InvalidDataException("CW-R3: caller cannot supply a session, manifest or lock authority.");
        HardwareBindingsManifest manifest = HardwareManifestCodec.Parse(StrictUtf8.GetString(manifestBytes));
        HardwareBindingsLock locked = HardwareBindingLockCodec.Parse(StrictUtf8.GetString(lockBytes));
        if (manifest.Bindings is null || manifest.Bindings.Count is < 1 or > 128 ||
            (manifest.Bindings.Count > 1 && locked.SchemaVersion !=
                HardwareBindingLockCodec.MultiBindingSchemaVersion))
            throw new InvalidDataException("CW-R3: complete v0.3 lock required for multi-binding.");
        HardwareBindingEntry selected = manifest.Bindings.SingleOrDefault(b =>
            b.BindingId == options["--binding-id"]) ??
            throw new InvalidDataException("CW-R3: selected binding absent from approved manifest.");
        if (HardwareManifestCodec.CanonicalJson(manifest with { Bindings = [selected] }) !=
                HardwareManifestCodec.CanonicalJson(manifest with
                { Bindings = [untrustedRequest.Binding] }) ||
            untrustedRequest.Binding.Status == HwBindingStatus.Blocked ||
            untrustedRequest.Target.ToolchainDigest != HardwareBindingLockCodec.ComputeToolchainDigest(manifest) ||
            untrustedRequest.Target.Backend != manifest.Toolchain.Backend ||
            untrustedRequest.Source.Toolchain.HardwareLanguageProfile !=
                manifest.Toolchain.HardwareLanguageProfile ||
            untrustedRequest.Source.Toolchain.LanguageVersion != manifest.Toolchain.LanguageVersion ||
            untrustedRequest.Source.Toolchain.SdkVersion != manifest.Toolchain.SdkPin)
            throw new InvalidDataException("CW-R3: request, externally approved manifest and toolchain disagree.");

        string workspace = CanonicalDirectory(options["--bridge-workspace"]);
        BridgeV2IndexRequest bridge = new(indexBytes.ToArray(), workspace,
            CanonicalSha(options["--closure-sha256"]).ToUpperInvariant(),
            CanonicalSha(options["--index-sha256"]).ToUpperInvariant());
        BridgeV2IndexResult imported = BridgeSegmentIndexImporterV2.Import(bridge, cancellationToken);
        if (imported.State != BridgeImportState.Candidate || imported.Inputs is null ||
            imported.Roots is null || imported.Inputs.Count == 0)
            throw new InvalidDataException("CW-R3: Bridge-v2 indexed facts rejected: " +
                imported.Diagnostic.Code + " " + imported.Diagnostic.Message);
        if (imported.Roots.Count != manifest.Bindings.Count ||
            manifest.Bindings.Any(binding => !imported.Roots.Any(root =>
                root.TypeName == binding.Source.Type &&
                root.MethodName == binding.Source.Member)))
            throw new InvalidDataException("CW-R3: Bridge root set does not match approved binding selection.");

        // v1 integration scope: one source-owned document, one exact metadata image and
        // one actual compiler PE/PDB. Larger captures are explicitly Blocked, never dropped.
        BridgeCapturedInput source = One(imported.Inputs, "source");
        if (imported.Inputs.Any(x => x.Role is "owned-body" or "unselected"))
            throw new InvalidDataException("CW-R3: multi-document Csc frontend is not qualified.");
        BridgeCapturedInput metadata = One(imported.Inputs, "metadata-only");
        BridgeCapturedInput pe = One(imported.Inputs, "compiler-pe");
        BridgeCapturedInput pdb = One(imported.Inputs, "compiler-pdb");
        byte[] sourceBytes = Child(workspace, source);
        byte[] metadataBytes = Child(workspace, metadata);
        byte[] peBytes = Child(workspace, pe);
        byte[] pdbBytes = Child(workspace, pdb);
        string assembly = options["--assembly-name"];
        if (assembly.Length is < 1 or > 128 ||
            manifest.Bindings.Any(b => b.Source.Assembly != assembly || b.Source.Path != source.RelativePath))
            throw new InvalidDataException("CW-R3: independent Csc assembly/source identity disagrees.");

        var capture = new RoslynIndependentBindingCapture(manifest, untrustedRequest.Target,
            assembly, [new RoslynBindingCapturedFile(source.RelativePath, sourceBytes)],
            [new RoslynBindingCapturedFile(metadata.RelativePath, metadataBytes)],
            peBytes, pdbBytes, untrustedRequest.Source.Toolchain.RoslynVersion ?? "");
        var verifier = new RoslynIndependentBindingSourceVerifier(capture);
        var resolver = new HardwareBindingResolver(verifier);
        var actualClosures = new Dictionary<string, CircuitWeave.Contracts.HwSourceClosure>(StringComparer.Ordinal);
        foreach (HardwareBindingEntry b in manifest.Bindings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            actualClosures.Add(b.BindingId, verifier.Capture(b, cancellationToken).Closure);
        }
        IReadOnlyList<BindingResolutionResult> resolutions =
            manifest.Bindings.Count > 1
                ? resolver.ResolveAll(manifest, actualClosures, cancellationToken)
                : [resolver.Resolve(selected, actualClosures[selected.BindingId], cancellationToken)];
        HardwareBindingLockCodec.RequireCurrent(locked, manifest, resolutions, untrustedRequest.Target);

        var inputs = new PinnedRoslynCandidateInputs(source.RelativePath, assembly,
            sourceBytes, metadataBytes);
        string selector = selected.Source.Type + "." + selected.Source.Member + "(" +
            string.Join(",", selected.Source.ParameterTypes) + "):" + selected.Source.ReturnType;
        var sourceRequest = inputs.CreateRequest(untrustedRequest.Source.Toolchain, selector);
        if (JsonSerializer.Serialize(untrustedRequest.Source) != JsonSerializer.Serialize(sourceRequest))
            throw new InvalidDataException("CW-R3: captured Csc/sourceInputsDigest/root selector stale.");
        string sourcePin = inputs.ComputeInputsDigest(untrustedRequest.Source.Toolchain);
        string lockPin = HardwareBindingLockCodec.Sha256(locked);
        string targetPin = locked.TargetDigest;
        HardwareBuildSessionFactory.RequireCanonicalDirectory(options["--sessions-root"]);

        void CheckLive()
        {
            cancellationToken.ThrowIfCancellationRequested();
            _ = Pinned(options["--request"], MaxRequest, options["--request-sha256"]);
            _ = Pinned(options["--manifest"], MaxRequest, options["--approved-manifest-sha256"]);
            _ = Pinned(options["--lock"], MaxRequest, options["--lock-sha256"]);
            _ = Pinned(options["--index"], BridgeSegmentIndexImporterV2.MaxIndexBytes,
                options["--index-sha256"]);
            BridgeV2IndexResult live = BridgeSegmentIndexImporterV2.Import(bridge, cancellationToken);
            if (live.State != BridgeImportState.Candidate ||
                live.WorkspaceCaptureSha256 != imported.WorkspaceCaptureSha256 ||
                live.IndexSha256 != imported.IndexSha256)
                throw new InvalidDataException("CW-R3: live source/reference/PE/PDB closure drift.");
            // Repeat independent semantic verification, including every parent of a multi-lock.
            var again = manifest.Bindings.Select(b => resolver.Resolve(
                b, verifier.Capture(b, cancellationToken).Closure, cancellationToken)).ToArray();
            HardwareBindingLockCodec.RequireCurrent(locked, manifest, again, untrustedRequest.Target);
            if (inputs.ComputeInputsDigest(untrustedRequest.Source.Toolchain) != sourcePin ||
                HardwareBindingLockCodec.Sha256(locked) != lockPin ||
                locked.TargetDigest != targetPin)
                throw new InvalidDataException("CW-R3: source/toolchain/lock/target pin drift.");
        }

        CheckLive();
        using var host = ProductionCompilerComposition.CreateQualified(inputs, verifier);
        HardwareBuildSession session = host.SessionFactory.Create(options["--sessions-root"],
            untrustedRequest.Source.Toolchain, sourcePin, lockPin, targetPin);
        HardwareCompilationRequest request = untrustedRequest with
        {
            Binding = selected, BindingLock = locked, Manifest = manifest,
            OwnedSourceClosure = actualClosures[selected.BindingId],
            Source = sourceRequest, Session = session, VerificationWorkspace = session.WorkspaceRoot
        };
        // Always the existing P08 coordinator's research path. No accepted API is reachable.
        HardwareCandidateResearchResult result =
            await host.Coordinator.ResearchCandidateAsync(request, cancellationToken).ConfigureAwait(false);
        CheckLive();
        HardwareBuildSessionFactory.Recheck(session);
        HardwareBuildReceipt receipt = HardwareBuildReceiptCodec.Publish(session, "candidate",
            result.Stages, false, result.CandidateRtl?.Files);
        CheckLive();
        HardwareBuildSessionFactory.Recheck(session);
        return receipt;
    }

    private static void RejectDuplicateFields(JsonElement node)
    {
        if (node.ValueKind == JsonValueKind.Object)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (JsonProperty property in node.EnumerateObject())
            {
                if (!names.Add(property.Name))
                    throw new InvalidDataException("CW-R3: duplicate request JSON field.");
                RejectDuplicateFields(property.Value);
            }
        }
        else if (node.ValueKind == JsonValueKind.Array)
            foreach (JsonElement item in node.EnumerateArray())
                RejectDuplicateFields(item);
    }

    private static BridgeCapturedInput One(IReadOnlyList<BridgeCapturedInput> inputs, string role)
    {
        BridgeCapturedInput[] matches = inputs.Where(x => x.Role == role).ToArray();
        if (matches.Length != 1)
            throw new InvalidDataException("CW-R3: exactly one indexed " + role + " required.");
        return matches[0];
    }

    private static string CanonicalSha(string value)
    {
        if (value.Length != 64 || value.Any(c => c is not (>= '0' and <= '9' or >= 'a' and <= 'f')))
            throw new InvalidDataException("CW-R3: canonical lowercase SHA-256 required.");
        return value;
    }

    private static string CanonicalDirectory(string path)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !string.Equals(path, Path.GetFullPath(path),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
            !Directory.Exists(path))
            throw new InvalidDataException("CW-R3: existing canonical absolute directory required.");
        RejectLinks(path);
        return path;
    }

    private static void RejectLinks(string path)
    {
        for (FileSystemInfo? item = File.Exists(path) ? new FileInfo(path) : new DirectoryInfo(path);
             item is not null; item = item is FileInfo file ? file.Directory : ((DirectoryInfo)item).Parent)
            if ((item.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new InvalidDataException("CW-R3: linked input or ancestor refused.");
    }

    private static byte[] Child(string root, BridgeCapturedInput entry)
    {
        if (entry.RelativePath.Length is < 1 or > 1024 ||
            entry.RelativePath.Contains('\\') || entry.RelativePath.Contains(':') ||
            entry.RelativePath.StartsWith('/') ||
            entry.RelativePath.Split('/').Any(x => x is "" or "." or ".."))
            throw new InvalidDataException("CW-R3: unsafe indexed relative path.");
        string path = Path.GetFullPath(Path.Combine(root,
            entry.RelativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!path.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
            OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            throw new InvalidDataException("CW-R3: indexed path escapes owned workspace.");
        if (!File.Exists(path)) throw new FileNotFoundException("CW-R3: indexed input missing.", path);
        RejectLinks(path);
        if (entry.Bytes is < 1 or > 32 * 1024 * 1024 ||
            new FileInfo(path).Length != entry.Bytes)
            throw new InvalidDataException("CW-R3: indexed input size drift.");
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.LongLength != entry.Bytes ||
            !string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), entry.Sha256,
                StringComparison.Ordinal))
            throw new InvalidDataException("CW-R3: indexed input hash drift.");
        return bytes;
    }

    private static byte[] Pinned(string path, int max, string expected)
    {
        CanonicalSha(expected);
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !string.Equals(path, Path.GetFullPath(path),
                OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
            !File.Exists(path))
            throw new InvalidDataException("CW-R3: existing canonical absolute pin file required.");
        RejectLinks(path);
        if (new FileInfo(path).Length is < 1 || new FileInfo(path).Length > max)
            throw new InvalidDataException("CW-R3: pinned input size out of bounds.");
        byte[] bytes = File.ReadAllBytes(path);
        if (bytes.Length is < 1 || bytes.Length > max ||
            Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() != expected)
            throw new InvalidDataException("CW-R3: external pinned input SHA mismatch.");
        return bytes;
    }
}
