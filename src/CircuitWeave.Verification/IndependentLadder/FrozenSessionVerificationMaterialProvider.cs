using System.Collections.ObjectModel;
using System.Text;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>
/// Inputs supplied by the Core-owned build session. Paths are not authority:
/// every byte is reread, bounded and checked against binding/lock/closure pins.
/// Golden source may be outside WorkspaceRoot; only snapshots are written there.
/// </summary>
public sealed record VerificationSessionCapture
{
    public required string WorkspaceRoot { get; init; }
    public required HardwareBindingsManifest Manifest { get; init; }
    public required IReadOnlyList<BindingResolutionResult> Resolutions { get; init; }
    public required HwTargetDescription Target { get; init; }
    public required string SourceFile { get; init; }
    public required string LockFile { get; init; }
    public required string HwirFile { get; init; }
    public required string OracleSourceFile { get; init; }
    public required IReadOnlyList<string> RtlRelativePaths { get; init; }
    /// <summary>Every primary assembly, body and metadata digest must have an actual file.</summary>
    public required IReadOnlyDictionary<string, string> ClosureFilesBySha256 { get; init; }
    public string? OraclePdbFile { get; init; }
    public VerificationToolPin? SimulatorTool { get; init; }
    public IReadOnlyDictionary<VerificationStage, VerificationToolPin> StageTools { get; init; } =
        new Dictionary<VerificationStage, VerificationToolPin>();
    public IReadOnlyList<VerificationRequirement> Requirements { get; init; } = [];
}

/// <summary>
/// Creates one immutable-by-content snapshot from an existing owned session. Never
/// starts tools, accepts Bridge Observed, resolves arbitrary delegates or promotes RTL.
/// Every source/closure/tool file stays tracked at its original path for final replay.
/// </summary>
public sealed class FrozenSessionVerificationMaterialProvider(VerificationSessionCapture session)
    : IVerificationMaterialProvider
{
    public const string VectorSchema = "cw.verification.addword-vectors/v1";
    // CW-INT-11 scalar transport consumes the exact vector array, not the
    // metadata envelope above. Keep both immutable snapshots with distinct roles.
    public const string ScalarTransportVectorsPath = "golden-vectors.cw-int11.json";
    public const ulong VectorSeed = 0x4c3a9d0217f6b805UL;

    public Task<VerificationMaterial?> CaptureAsync(HardwareBindingEntry binding,
        HwValidatedDesign design, string rtlDirectory, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(design);
        if (binding.Source is null || binding.Hardware is null || binding.Policy is null ||
            !PinnedAddWordOracle.IsSelectedBinding(binding) ||
            session.Manifest is null || session.Target is null ||
            session.Resolutions is null || session.RtlRelativePaths is null ||
            session.ClosureFilesBySha256 is null)
            throw new VerificationRefusal("HWV1001",
                "Only exact, externally bound combinational Golden AddWord is supported.");

        string workspace = Path.GetFullPath(session.WorkspaceRoot);
        CheckNoLinks(workspace, directory: true);
        string rtlRoot = Path.GetFullPath(rtlDirectory);
        CheckNoLinks(rtlRoot, directory: true);
        if (!rtlRoot.StartsWith(workspace.TrimEnd(Path.DirectorySeparatorChar) +
            Path.DirectorySeparatorChar, StringComparison.Ordinal) && rtlRoot != workspace)
            throw new VerificationRefusal("HWV1002", "RTL is not in the owned session workspace.");
        if (session.Manifest.Bindings.Count(x => x.BindingId == binding.BindingId) != 1)
            throw new VerificationRefusal("HWV1003", "Binding is not unique in session manifest.");

        string sourceSha = ReadChecked(session.SourceFile, cancellationToken);
        if (sourceSha != binding.Source.SourceDigest ||
            !ImmutableVerificationEvidence.IsSha256(binding.Source.SymbolDigest))
            throw new VerificationRefusal("HWV1003", "Selected source bytes or symbol pin stale.");
        string lockText = ImmutableVerificationEvidence.ReadBoundedUtf8Text(session.LockFile, cancellationToken: cancellationToken);
        HardwareBindingsLock parsedLock = HardwareBindingLockCodec.Parse(lockText);
        if (lockText != HardwareBindingLockCodec.CanonicalJson(parsedLock))
            throw new VerificationRefusal("HWV1003", "Session lock not canonical.");
        HardwareBindingLockCodec.RequireCurrent(parsedLock, session.Manifest,
            session.Resolutions, session.Target);
        if (parsedLock.Bindings.Count(x => x.BindingId == binding.BindingId) != 1 ||
            parsedLock.Bindings.Single(x => x.BindingId == binding.BindingId)
                .SourceSymbolDigest != binding.Source.SymbolDigest)
            throw new VerificationRefusal("HWV1003", "Exact selected lock binding is stale.");
        if (ReadChecked(session.HwirFile, cancellationToken) != design.CanonicalDigest)
            throw new VerificationRefusal("HWV1004", "Current canonical HWIR digest changed.");

        BindingResolutionResult resolved = session.Resolutions.SingleOrDefault(x =>
            x.Binding.BindingId == binding.BindingId) ??
            throw new VerificationRefusal("HWV1003", "Missing owned resolution.");
        HwSourceClosure closure = resolved.OwnedSourceClosure ??
            throw new VerificationRefusal("HWV1005", "Owned source closure unavailable.");
        if (closure.BodyReferenceDigests is null || closure.MetadataOnlyReferenceDigests is null ||
            closure.BodyReferenceDigests.Count > 128 || closure.MetadataOnlyReferenceDigests.Count > 128)
            throw new VerificationRefusal("HWV1005", "Source reference lists exceed the bounded closure inventory.");
        string[] expectedClosure = new[] { closure.PrimaryAssemblyDigest }
            .Concat(closure.BodyReferenceDigests)
            .Concat(closure.MetadataOnlyReferenceDigests)
            .Distinct(StringComparer.Ordinal).ToArray();
        if (expectedClosure.Length == 0 || expectedClosure.Length > 128 ||
            session.ClosureFilesBySha256.Count != expectedClosure.Length ||
            expectedClosure.Any(d => !ImmutableVerificationEvidence.IsSha256(d) ||
                !session.ClosureFilesBySha256.ContainsKey(d)))
            throw new VerificationRefusal("HWV1005", "Missing exact bounded assembly/reference closure.");
        foreach (string digest in expectedClosure)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ReadChecked(session.ClosureFilesBySha256[digest], cancellationToken) != digest)
                throw new VerificationRefusal("HWV1005", "Stale closure file: " + digest);
        }
        if (session.OraclePdbFile is null)
            throw new VerificationRefusal("HWV1006", "Golden PDB/source-map prerequisite unavailable.");
        string pdbSha = ReadChecked(session.OraclePdbFile, cancellationToken);
        string oracleSha = ReadChecked(session.OracleSourceFile, cancellationToken);
        if (oracleSha != sourceSha)
            throw new VerificationRefusal("HWV1006", "Oracle and selected Golden source are different.");
        if (session.RtlRelativePaths.Count is < 1 or > 128 ||
            session.RtlRelativePaths.Distinct(StringComparer.Ordinal).Count() !=
                session.RtlRelativePaths.Count)
            throw new VerificationRefusal("HWV1007", "RTL file list missing, duplicate or oversized.");

        List<VerificationFilePin> original = new List<VerificationFilePin>();
        List<VerificationFilePin> frozen = new List<VerificationFilePin>();
        void Track(string file, string sha, bool isOriginal) =>
            (isOriginal ? original : frozen).Add(new VerificationFilePin(
                Path.GetFullPath(file), sha));
        void TrackOriginal(string file, string sha) => Track(file, sha, true);

        // No overwrite: a second capture needs a fresh owned workspace/session.
        string capture = Path.Combine(workspace, "cw-int10-frozen");
        if (Directory.Exists(capture) || File.Exists(capture))
            throw new VerificationRefusal("HWV1008", "Frozen session already exists; refusing overwrite.");
        Directory.CreateDirectory(capture);
        string snapshotRtl = Path.Combine(capture, "rtl");
        Directory.CreateDirectory(snapshotRtl);
        string Copy(string originalFile, string relative, string expectedSha)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string srcSha = ReadChecked(originalFile, cancellationToken);
            if (srcSha != expectedSha)
                throw new VerificationRefusal("HWV1009", "Input changed during frozen capture.");
            string destination = ImmutableVerificationEvidence.ResolveConfined(capture, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            byte[] bytes = ReadBytes(originalFile, cancellationToken);
            if (ImmutableVerificationEvidence.Sha256(bytes) != srcSha)
                throw new VerificationRefusal("HWV1009", "Input changed while reading snapshot.");
            cancellationToken.ThrowIfCancellationRequested();
            using (FileStream file = new(destination, FileMode.CreateNew, FileAccess.Write,
                FileShare.None, 4096, FileOptions.WriteThrough))
            {
                file.Write(bytes);
                file.Flush(flushToDisk: true);
            }
            if (ReadChecked(destination, cancellationToken) != expectedSha || ReadChecked(originalFile, cancellationToken) != srcSha)
                throw new VerificationRefusal("HWV1009", "Snapshot/source digest replay failed.");
            TrackOriginal(originalFile, srcSha);
            Track(destination, expectedSha, false);
            return destination;
        }

        string source = Copy(session.SourceFile, "golden/source.cs", sourceSha);
        string oracle = Copy(session.OracleSourceFile, "golden/oracle.cs", sourceSha);
        string locked = Copy(session.LockFile, "binding.lock.json",
            ImmutableVerificationEvidence.HashText(lockText));
        string hwir = Copy(session.HwirFile, "design.hwir.json", design.CanonicalDigest);
        string pe = Copy(session.ClosureFilesBySha256[closure.PrimaryAssemblyDigest],
            "oracle/source.dll", closure.PrimaryAssemblyDigest);
        string pdb = Copy(session.OraclePdbFile, "oracle/source.pdb", pdbSha);
        foreach (string digest in expectedClosure.Where(x => x != closure.PrimaryAssemblyDigest))
            Copy(session.ClosureFilesBySha256[digest], "closure/" + digest + ".bin", digest);

        List<VerificationRtlFile> rtl = new List<VerificationRtlFile>();
        foreach (string relative in session.RtlRelativePaths.Order(StringComparer.Ordinal))
        {
            cancellationToken.ThrowIfCancellationRequested();
            string full = ImmutableVerificationEvidence.ResolveConfined(rtlRoot, relative);
            string sha = ReadChecked(full, cancellationToken);
            Copy(full, "rtl/" + relative.Replace('\\', '/'), sha);
            rtl.Add(new VerificationRtlFile(relative, sha));
        }

        IReadOnlyList<GoldenInputVector> vectors = PinnedAddWordOracle.CreateVectors(binding);
        string vectorJson = JsonSerializer.Serialize(new
        {
            schemaVersion = VectorSchema, bindingId = binding.BindingId,
            sourceSha256 = sourceSha, symbolSha256 = binding.Source.SymbolDigest,
            seed = VectorSeed.ToString("x16"), selection = "edge-v1+splitmix64-v1",
            coverage = new[] { "zero", "one", "sign-boundary", "wrap32", "high-half-ignored",
                "negative-sign-extension", "deterministic-seed" }, vectors
        });
        string WriteGenerated(string name, string value)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (Encoding.UTF8.GetByteCount(value) is < 1 or > 4 * 1024 * 1024)
                throw new VerificationRefusal("HWV1009", "Session manifest exceeds 4 MiB budget.");
            byte[] bytes = Encoding.UTF8.GetBytes(value);
            return WriteGeneratedBytes(name, bytes);
        }
        string WriteGeneratedBytes(string name, byte[] bytes)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string destination = ImmutableVerificationEvidence.ResolveConfined(capture, name);
            if (bytes.Length is < 1 or > 4 * 1024 * 1024)
                throw new VerificationRefusal("HWV1009", "Session manifest exceeds 4 MiB budget.");
            bool created = false;
            try
            {
                using (FileStream stream = new(destination, FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, 4096, FileOptions.WriteThrough))
                {
                    created = true;
                    const int chunkBytes = 64 * 1024;
                    for (int offset = 0; offset < bytes.Length;)
                    {
                        cancellationToken.ThrowIfCancellationRequested();
                        int count = Math.Min(chunkBytes, bytes.Length - offset);
                        stream.Write(bytes, offset, count);
                        offset += count;
                    }
                    cancellationToken.ThrowIfCancellationRequested();
                    stream.Flush(flushToDisk: true);
                }
                string sha = ImmutableVerificationEvidence.Sha256(bytes);
                if (ReadChecked(destination, cancellationToken) != sha)
                    throw new VerificationRefusal("HWV1009", "Generated frozen manifest changed.");
                Track(destination, sha, false);
                return sha;
            }
            catch
            {
                if (created)
                {
                    try
                    {
                        // Do not remove a path that was replaced after our
                        // handle was closed; cleanup is limited to our bytes.
                        FileInfo info = new(destination);
                        if (info.Length == bytes.Length && ReadSameBytes(destination, bytes, cancellationToken))
                            File.Delete(destination);
                    }
                    catch { /* Preserve the original cancellation or verification failure. */ }
                }
                throw;
            }
        }
        static bool ReadSameBytes(string path, byte[] expected, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read,
                64 * 1024, FileOptions.SequentialScan);
            byte[] actual = GC.AllocateUninitializedArray<byte>(expected.Length);
            int offset = 0;
            while (offset < actual.Length)
            {
                token.ThrowIfCancellationRequested();
                int read = stream.Read(actual, offset, actual.Length - offset);
                if (read == 0) return false;
                offset += read;
            }
            if (stream.ReadByte() != -1) return false;
            token.ThrowIfCancellationRequested();
            return actual.AsSpan().SequenceEqual(expected);
        }
        string vectorSha = WriteGenerated("vectors.v1.json", vectorJson);
        // The legacy envelope contains source/selection metadata, whereas the
        // verification adapter requires precisely JsonSerializer.Serialize(Vectors).
        // Emit this second input under the owned frozen RTL root. The helper
        // records its SHA-256 among FrozenInputPins for P06 final replay.
        string scalarTransportJson = JsonSerializer.Serialize(vectors);
        string scalarTransportSha = WriteGenerated(
            "rtl/" + ScalarTransportVectorsPath, scalarTransportJson);
        if (scalarTransportSha != ImmutableVerificationEvidence.HashText(scalarTransportJson))
            throw new VerificationRefusal("HWV1009", "Scalar transport vectors were not frozen.");
        byte[] manifestJson = SerializeBounded(session.Manifest, cancellationToken);
        byte[] resolutionJson = SerializeBounded(session.Resolutions, cancellationToken);
        byte[] targetJson = SerializeBounded(session.Target, cancellationToken);
        string manifestSha = WriteGeneratedBytes("manifest.json", manifestJson);
        string resolutionSha = WriteGeneratedBytes("resolution.json", resolutionJson);
        string targetSha = WriteGeneratedBytes("target.json", targetJson);
        // No mutable caller-owned manifest, resolution or target collection is shared
        // with simulator / attestation DI consumers after capture.
        HardwareBindingsManifest frozenManifest =
            JsonSerializer.Deserialize<HardwareBindingsManifest>(manifestJson)!;
        BindingResolutionResult[] frozenResolutions =
            JsonSerializer.Deserialize<BindingResolutionResult[]>(resolutionJson)!;
        HwTargetDescription frozenTarget =
            JsonSerializer.Deserialize<HwTargetDescription>(targetJson)!;
        WriteGenerated("rtl-output-manifest.json", JsonSerializer.Serialize(rtl));

        void PinTool(VerificationToolPin? pin)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (pin is null) return;
            if (pin.Arguments is null || pin.Arguments.Count > 128 ||
                pin.Arguments.Any(a => a is null || a.Length > 8192) ||
                pin.ExactCommandLine != ImmutableVerificationEvidence.CanonicalCommand(pin) ||
                string.IsNullOrWhiteSpace(pin.Version) ||
                ReadChecked(pin.ExecutablePath, cancellationToken) != pin.Sha256)
                throw new VerificationRefusal("HWV1010", "Invalid pinned tool version/command/hash.");
            TrackOriginal(pin.ExecutablePath, pin.Sha256);
        }
        PinTool(session.SimulatorTool);
        foreach (VerificationToolPin pin in session.StageTools.Values) PinTool(pin);
        foreach (VerificationFilePin pin in original)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (ReadChecked(pin.AbsolutePath, cancellationToken) != pin.Sha256)
                throw new VerificationRefusal("HWV1009", "Session input changed during capture.");
        }

        VerificationMaterial material = new VerificationMaterial
        {
            Manifest = frozenManifest,
            Resolutions = Array.AsReadOnly(frozenResolutions),
            Target = frozenTarget, SourceFile = source, LockFile = locked,
            HwirFile = hwir, OracleSourceFile = oracle, OracleSourceSha256 = sourceSha,
            OracleAssemblyFile = pe, OracleAssemblySha256 = closure.PrimaryAssemblyDigest,
            OraclePdbFile = pdb, OraclePdbSha256 = pdbSha,
            FrozenRtlDirectory = snapshotRtl,
            OriginalInputPins = Array.AsReadOnly(original.ToArray()),
            FrozenInputPins = Array.AsReadOnly(frozen.ToArray()),
            VectorSetSha256 = vectorSha,
            ManifestSnapshotSha256 = manifestSha,
            ResolutionSnapshotSha256 = resolutionSha,
            TargetSnapshotSha256 = targetSha,
            ExpectedVectorPayloadSha256 = scalarTransportSha,
            VectorFileRelativePath = ScalarTransportVectorsPath,
            RtlFiles = Array.AsReadOnly(rtl.ToArray()),
            Vectors = vectors, Requirements = Array.AsReadOnly(session.Requirements.ToArray()),
            SimulatorTool = session.SimulatorTool is null ? null : session.SimulatorTool with
            { Arguments = Array.AsReadOnly(session.SimulatorTool.Arguments.ToArray()) },
            StageTools = new ReadOnlyDictionary<VerificationStage, VerificationToolPin>(
                session.StageTools.ToDictionary(x => x.Key, x => x.Value with
                { Arguments = Array.AsReadOnly(x.Value.Arguments.ToArray()) }))
        };
        return Task.FromResult<VerificationMaterial?>(material);
    }

    private static byte[] SerializeBounded<T>(T value, CancellationToken cancellationToken)
    {
        using var buffer = new BoundedJsonStream(cancellationToken);
        JsonSerializer.Serialize(buffer, value);
        cancellationToken.ThrowIfCancellationRequested();
        return buffer.ToArray();
    }

    private sealed class BoundedJsonStream(CancellationToken cancellationToken) : MemoryStream
    {
        public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

        public override void Write(ReadOnlySpan<byte> buffer)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (buffer.Length > 4 * 1024 * 1024 - Length)
                throw new VerificationRefusal("HWV1009", "Session manifest exceeds 4 MiB budget.");
            base.Write(buffer);
        }
    }

    private static string ReadChecked(string path, CancellationToken cancellationToken)
    {
        CheckNoLinks(path, directory: false);
        return ImmutableVerificationEvidence.ReadPinnedFile(path, 32 * 1024 * 1024, cancellationToken);
    }

    internal static byte[] ReadBytes(string path, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        CheckNoLinks(path, directory: false);
        using FileStream stream = new(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        long initialLength = stream.Length;
        if (initialLength is <= 0 or > 32 * 1024 * 1024)
            throw new VerificationRefusal("HWV1009", "Artifact exceeds 32 MiB snapshot budget.");
        byte[] output = new byte[(int)initialLength];
        int offset = 0;
        while (offset < output.Length)
        {
            cancellationToken.ThrowIfCancellationRequested();
            int count = stream.Read(output, offset, Math.Min(8192, output.Length - offset));
            if (count == 0)
                throw new VerificationRefusal("HWV1009", "Artifact length changed during snapshot.");
            offset += count;
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (stream.ReadByte() != -1 || output.Length != stream.Length)
            throw new VerificationRefusal("HWV1009", "Artifact length changed during snapshot.");
        return output;
    }

    private static void CheckNoLinks(string path, bool directory)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
            !(directory ? Directory.Exists(path) : File.Exists(path)))
            throw new VerificationRefusal("HWV1002", "Missing absolute session artifact.");
        for (FileSystemInfo? entry = directory ?
                new DirectoryInfo(Path.GetFullPath(path)) : new FileInfo(Path.GetFullPath(path));
             entry is not null;
             entry = entry is DirectoryInfo info ? info.Parent :
                new FileInfo(entry.FullName).Directory)
        {
            if ((entry.Attributes & FileAttributes.ReparsePoint) != 0)
                throw new VerificationRefusal("HWV1002", "Symlink in artifact ancestry.");
        }
    }
}
