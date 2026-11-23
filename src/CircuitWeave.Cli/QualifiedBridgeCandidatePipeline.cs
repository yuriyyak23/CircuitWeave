using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Backend;
using CircuitWeave.Bindings;
using CircuitWeave.Bindings.Resolution;
using CircuitWeave.Contracts;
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

    private static readonly JsonSerializerOptions StrictProfileJson = new(StrictJson)
    {
        RespectRequiredConstructorParameters = true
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
                "--binding-id", "--sessions-root", "--csc-closure-profile",
                "--csc-closure-profile-sha256"
            ];
            var options = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 2; i < args.Length; i += 2)
                if (i + 1 >= args.Length || !required.Contains(args[i], StringComparer.Ordinal) &&
                        args[i] is not ("--timeout-seconds" or "--csc-profile" or "--csc-profile-sha256") ||
                    !options.TryAdd(args[i], args[i + 1]) || string.IsNullOrWhiteSpace(args[i + 1]))
                    throw new InvalidDataException("CW-R3: unknown, empty or repeated option.");
            if (required.Any(key => !options.ContainsKey(key)))
                throw new InvalidDataException("CW-R3: all externally pinned options are required.");
            if (options.ContainsKey("--csc-profile") != options.ContainsKey("--csc-profile-sha256"))
                throw new InvalidDataException("CW-R3: Csc profile path and external SHA-256 are required together.");
            int timeout = options.TryGetValue("--timeout-seconds", out string? seconds)
                ? int.Parse(seconds, System.Globalization.CultureInfo.InvariantCulture) : 120;
            if (timeout is < 1 or > 3600)
                throw new InvalidDataException("CW-R3: timeout outside 1..3600 seconds.");
            using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(timeout));
            (HardwareBuildReceipt receipt, CscClosureProfileV1.Result closureProfileAudit) =
                await ExecuteAsync(options, cts.Token).ConfigureAwait(false);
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
                cscClosureProfile = new
                {
                    status = closureProfileAudit.Status,
                    profileSha256 = closureProfileAudit.ProfileSha256,
                    coreIndexSha256 = closureProfileAudit.CoreIndexSha256,
                    coreClosureSha256 = closureProfileAudit.CoreClosureSha256,
                    commands = closureProfileAudit.Commands,
                    files = closureProfileAudit.Files,
                    generatedFiles = closureProfileAudit.GeneratedFiles,
                    execution = closureProfileAudit.Execution,
                    provenance = closureProfileAudit.Provenance,
                    admission = closureProfileAudit.Admission
                },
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
            or OverflowException or BadImageFormatException or HardwareBindingLockException or HardwareManifestException
            or IndependentBindingSourceRefusal)
        {
            Console.Error.WriteLine("CW-R3: fail-closed (" + ex.GetType().Name + "): " + ex.Message);
            return 2;
        }
    }

    private static async Task<(HardwareBuildReceipt Receipt, CscClosureProfileV1.Result ClosureProfileAudit)> ExecuteAsync(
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
        byte[] cscClosureProfileBytes = Pinned(options["--csc-closure-profile"], CscClosureProfileV1.MaxProfileBytes,
            options["--csc-closure-profile-sha256"]);
        CscClosureProfileV1.Result cscClosureProfileAudit = CscClosureProfileV1.Audit(workspace,
            cscClosureProfileBytes, options["--csc-closure-profile-sha256"], indexBytes,
            options["--index-sha256"], options["--closure-sha256"], cancellationToken);
        if (cscClosureProfileAudit.Status != "CandidateOnly" ||
            cscClosureProfileAudit.CoreIndexSha256 != CanonicalSha(options["--index-sha256"]) ||
            cscClosureProfileAudit.CoreClosureSha256 != CanonicalSha(options["--closure-sha256"]))
            throw new InvalidDataException("CW-R3: Csc closure profile did not bind to the imported Core index and closure.");
        if (imported.Inputs.Any(x => x.Role == "generated-source"))
            throw new InvalidDataException("CW-R3: captured GeneratorDriver outputs require the separately pinned generated-source order and compiler re-emission profile.");
        if (imported.Roots.Count != manifest.Bindings.Count ||
            manifest.Bindings.Any(binding => !imported.Roots.Any(root =>
                root.TypeName == binding.Source.Type &&
                root.MethodName == binding.Source.Member)))
            throw new InvalidDataException("CW-R3: Bridge root set does not match approved binding selection.");

        RoslynCscProfileV2? profile = null;
        if (options.TryGetValue("--csc-profile", out string? profilePath))
        {
            byte[] profileBytes = Pinned(profilePath, MaxRequest, options["--csc-profile-sha256"]);
            using JsonDocument profileDocument = JsonDocument.Parse(profileBytes);
            RejectDuplicateFields(profileDocument.RootElement);
            profile = JsonSerializer.Deserialize<RoslynCscProfileV2>(profileBytes, StrictProfileJson) ??
                throw new InvalidDataException("CW-R3: missing Csc profile.");
        }

        string assembly = options["--assembly-name"];
        var sourceRows = imported.Inputs.Where(x => x.Role is "source" or "owned-body").ToArray();
        var referenceRows = imported.Inputs.Where(x => x.Role == "metadata-only").ToArray();
        if (assembly.Length is < 1 or > 128 || manifest.Bindings.Any(b =>
                b.Source.Assembly != assembly ||
                !sourceRows.Any(x => x.Role == "source" && x.RelativePath == b.Source.Path)))
            throw new InvalidDataException("CW-R3: independent Csc assembly/source identity disagrees.");
        if (imported.Inputs.Any(x => x.Role == "unselected"))
            throw new InvalidDataException("CW-R3: unsupported unselected input role.");
        if (profile is null &&
            (sourceRows.Length != 1 || referenceRows.Length != 1 || sourceRows[0].Role != "source"))
            throw new InvalidDataException("CW-R3: multi-input Csc requires an externally pinned v2 profile.");

        if (sourceRows.Sum(row => row.Bytes) > 16 * 1024 * 1024 ||
            sourceRows.Any(row => row.Bytes > 4 * 1024 * 1024) ||
            referenceRows.Sum(row => row.Bytes) > 128 * 1024 * 1024)
            throw new InvalidDataException("CW-R3: indexed Csc input byte budget exceeded.");
        RoslynBindingCapturedFile[] sources = ReadCompilerInputs(workspace, sourceRows,
            profile?.SourcePaths, profile is not null);
        RoslynBindingCapturedFile[] references = ReadCompilerInputs(workspace, referenceRows,
            profile?.ReferencePaths, profile is not null);
        byte[] peBytes = Child(workspace, One(imported.Inputs, "compiler-pe"));
        byte[] pdbBytes = Child(workspace, One(imported.Inputs, "compiler-pdb"));
        RequireMethodDefs(imported.Roots, peBytes);
        var capture = new RoslynIndependentBindingCapture(manifest, untrustedRequest.Target,
            assembly, sources, references, peBytes, pdbBytes,
            untrustedRequest.Source.Toolchain.RoslynVersion ?? "", profile);
        var verifier = new RoslynIndependentBindingSourceVerifier(capture);
        var resolver = new HardwareBindingResolver(verifier);
        var actualClosures = new Dictionary<string, HwSourceClosure>(StringComparer.Ordinal);
        var ownedDigests = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (HardwareBindingEntry b in manifest.Bindings)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var verified = verifier.Capture(b, cancellationToken);
            actualClosures.Add(b.BindingId, verified.Closure);
            ownedDigests.UnionWith(verified.OwnedBodyReferences.Select(a => a.Sha256));
        }
        if (sourceRows.Any(row => row.Role == "owned-body" && !ownedDigests.Contains(row.Sha256)))
            throw new InvalidDataException("CW-R3: indexed owned-body role lacks independent call graph ownership.");
        IReadOnlyList<BindingResolutionResult> resolutions =
            manifest.Bindings.Count > 1
                ? resolver.ResolveAll(manifest, actualClosures, cancellationToken)
                : [resolver.Resolve(selected, actualClosures[selected.BindingId], cancellationToken)];
        HardwareBindingLockCodec.RequireCurrent(locked, manifest, resolutions, untrustedRequest.Target);

        var inputs = profile is null
            ? new PinnedRoslynCandidateInputs(sources[0].RelativePath, assembly,
                sources[0].Bytes.ToArray(), references[0].Bytes.ToArray())
            : new PinnedRoslynCandidateInputs(capture, selected.Source.Path);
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
            byte[] liveClosureProfileBytes = Pinned(options["--csc-closure-profile"], CscClosureProfileV1.MaxProfileBytes,
                options["--csc-closure-profile-sha256"]);
            CscClosureProfileV1.Result liveClosureProfileAudit = CscClosureProfileV1.Audit(workspace,
                liveClosureProfileBytes, options["--csc-closure-profile-sha256"], indexBytes,
                options["--index-sha256"], options["--closure-sha256"], cancellationToken);
            if (liveClosureProfileAudit.ProfileSha256 != cscClosureProfileAudit.ProfileSha256)
                throw new InvalidDataException("CW-R3: live Csc closure profile drift.");
            if (profilePath is not null)
                _ = Pinned(profilePath, MaxRequest, options["--csc-profile-sha256"]);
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
        // The last live check runs after staging receipt bytes and before their
        // atomic publication. This is a drift check, not an atomic source snapshot.
        HardwareBuildReceipt receipt = HardwareBuildReceiptCodec.PublishGuarded(session, "candidate",
            result.Stages, false, result.CandidateRtl?.Files, CheckLive);
        return (receipt, cscClosureProfileAudit);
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

    private static RoslynBindingCapturedFile[] ReadCompilerInputs(string workspace,
        BridgeCapturedInput[] rows, IReadOnlyList<string>? orderedPaths, bool profiled)
    {
        if (rows.Length is < 1 or > 128)
            throw new InvalidDataException("CW-R3: indexed Csc input count is out of bounds.");
        if (!profiled)
            return rows.Select(row => new RoslynBindingCapturedFile(row.RelativePath, Child(workspace, row))).ToArray();

        var byPath = rows.ToDictionary(row => row.RelativePath, StringComparer.Ordinal);
        if (orderedPaths is null || orderedPaths.Count != rows.Length ||
            orderedPaths.Any(path => path is null || !byPath.ContainsKey(path)) ||
            orderedPaths.Distinct(StringComparer.Ordinal).Count() != rows.Length)
            throw new InvalidDataException("CW-R3: Csc profile paths differ from indexed compiler inputs.");
        return orderedPaths.Select(path => new RoslynBindingCapturedFile(path, Child(workspace, byPath[path])))
            .ToArray();
    }

    private static void RequireMethodDefs(IReadOnlyList<BridgeRootSelection> roots, byte[] pe)
    {
        if (roots.Any(root => root.TypeArguments.Count != 0 || root.MethodArguments.Count != 0))
            throw new InvalidDataException("CW-R3: generic roots are outside the scalar profile.");
        using var image = new PEReader(new MemoryStream(pe, writable: false));
        MetadataReader metadata = image.GetMetadataReader();
        string TypeName(TypeDefinitionHandle handle)
        {
            TypeDefinition type = metadata.GetTypeDefinition(handle);
            string name = metadata.GetString(type.Name);
            TypeDefinitionHandle declaring = type.GetDeclaringType();
            if (!declaring.IsNil)
            {
                // Bound nested type traversal even for malformed or cyclic metadata.
                var nested = new List<string> { name };
                while (!declaring.IsNil)
                {
                    if (nested.Count > 32)
                        throw new InvalidDataException("CW-R3: root type nesting exceeds bounds.");
                    type = metadata.GetTypeDefinition(declaring);
                    nested.Add(metadata.GetString(type.Name));
                    declaring = type.GetDeclaringType();
                }
                nested.Reverse();
                name = string.Join(".", nested);
            }
            string ns = metadata.GetString(type.Namespace);
            return ns.Length == 0 ? name : ns + "." + name;
        }

        foreach (BridgeRootSelection root in roots)
        {
            // This scalar path requires a uniquely named method. The independent
            // Roslyn verifier separately matches the manifest's complete signature.
            MethodDefinitionHandle[] matches = metadata.TypeDefinitions
                .Where(handle => TypeName(handle) == root.TypeName)
                .SelectMany(handle => metadata.GetTypeDefinition(handle).GetMethods())
                .Where(handle => metadata.GetString(metadata.GetMethodDefinition(handle).Name) == root.MethodName)
                .Take(2).ToArray();
            if (matches.Length != 1 || root.MetadataToken is int token &&
                MetadataTokens.GetToken(matches[0]) != token)
                throw new InvalidDataException("CW-R3: Bridge root does not identify the exact compiled MethodDef.");
        }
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
        byte[] bytes = ReadBounded(path, 32 * 1024 * 1024, entry.Bytes);
        if (!string.Equals(Convert.ToHexString(SHA256.HashData(bytes)), entry.Sha256,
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
        byte[] bytes = ReadBounded(path, max);
        if (Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() != expected)
            throw new InvalidDataException("CW-R3: external pinned input SHA mismatch.");
        return bytes;
    }

    private static byte[] ReadBounded(string path, int maximumBytes, long? exactBytes = null)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read,
            65_536, FileOptions.SequentialScan);
        long size = stream.Length;
        if (size < 1 || size > maximumBytes || exactBytes is long exact && size != exact)
            throw new InvalidDataException("CW-R3: pinned or indexed input size out of bounds.");
        byte[] bytes = new byte[(int)size];
        stream.ReadExactly(bytes);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("CW-R3: input grew while being read.");
        return bytes;
    }
}
