using System.Collections.ObjectModel;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Bindings;
using CircuitWeave.Bindings.Resolution;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>
/// Independent scalar evaluator for the *one* audited Golden AddWord source blob.
/// It never loads executable user assemblies or accepts an injected Func/delegate.
/// Its output is not RTL equivalence, temporal proof or Bridge Observed authority.
/// </summary>
public sealed class PinnedAddWordOracle : IGoldenHardwareOracle
{
    public const string GoldenRepository = "https://github.com/yuriyyak23/HybridCPU-v2";
    public const string GoldenCommit = "6946ccab9d888f7dae0a4d8e18480f436138acd9";
    public const string GoldenPath =
        "HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs";
    public const string GoldenType = "YAKSys_Hybrid_CPU.Core.ScalarAluOps";
    public const string GoldenBlobSha1 = "c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc";
    public const string SemanticId = "scalar.addw.signextend32.wrap.v1";

    public static bool IsSelectedBinding(HardwareBindingEntry? b) =>
        b?.Source is { } s && b.Hardware is { } h && b.Policy is { } p &&
        b.BindingId == "hybridcpu.scalar.addword.v1" &&
        s.Repository == GoldenRepository && s.Commit == GoldenCommit &&
        s.Path == GoldenPath && s.Type == GoldenType && s.Member == "AddWord" &&
        s.MemberKind == "method" && s.GenericArity == 0 &&
        s.ParameterTypes is { Count: 2 } &&
        s.ParameterTypes.SequenceEqual(["System.UInt64", "System.UInt64"],
            StringComparer.Ordinal) &&
        s.ReturnType == "System.UInt64" &&
        !string.IsNullOrWhiteSpace(s.Assembly) &&
        h.SemanticId == SemanticId && h.Kind == "combinational" &&
        h.ResultWidth == 64 && h.Overflow == "wrap" &&
        h.LatencyCycles == 0 && h.InitiationInterval == 1 &&
        h.Clock is null && h.Reset is null &&
        p.LanguageProfile == "hwp-scalar-v1";

    public Task<GoldenOutputVector> EvaluateAsync(HardwareBindingEntry binding,
        GoldenInputVector vector, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsSelectedBinding(binding) || vector?.Inputs is null ||
            vector.Inputs.Count != 2 ||
            !vector.Inputs.TryGetValue("lhs", out string? left) ||
            !vector.Inputs.TryGetValue("rhs", out string? right) ||
            !TryWord(left, out ulong lhs) || !TryWord(right, out ulong rhs))
            throw new VerificationRefusal("HWV1011", "Unqualified selector or invalid exact 64-bit input.");
        uint low = unchecked((uint)lhs + (uint)rhs);
        ulong output = unchecked((ulong)(long)(int)low);
        ReadOnlyDictionary<string, string> result = new ReadOnlyDictionary<string, string>(
            new Dictionary<string, string>(StringComparer.Ordinal)
            { ["result"] = "0x" + output.ToString("x16") });
        return Task.FromResult(new GoldenOutputVector(result));
    }

    public static IReadOnlyList<GoldenInputVector> CreateVectors(HardwareBindingEntry binding)
    {
        if (!IsSelectedBinding(binding))
            throw new VerificationRefusal("HWV1011", "Unsupported scalar vector selection.");
        List<(ulong A, ulong B)> pairs = new List<(ulong A, ulong B)>
        {
            (0, 0), (0, 1), (1, 0), (1, 1),
            (0x7fffffff, 1), (0x80000000, 0), (0xffffffff, 1),
            (0xffffffff, 0xffffffff), (0x80000000, 0x80000000),
            (0x0000000100000000, 1), (0xffffffffffffffff, 1),
            (0xffffffff7fffffff, 1), (0x1234567880000000, 0),
            (0x00000000ffffffff, 0x0000000000000002)
        };
        ulong state = FrozenSessionVerificationMaterialProvider.VectorSeed;
        static ulong Next(ref ulong s)
        {
            s += 0x9e3779b97f4a7c15UL;
            ulong z = s;
            z = (z ^ (z >> 30)) * 0xbf58476d1ce4e5b9UL;
            z = (z ^ (z >> 27)) * 0x94d049bb133111ebUL;
            return z ^ (z >> 31);
        }
        for (int i = 0; i < 8; i++)
            pairs.Add((Next(ref state), Next(ref state)));
        return Array.AsReadOnly(pairs.Select(pair =>
            new GoldenInputVector(new ReadOnlyDictionary<string, string>(
                new Dictionary<string, string>(StringComparer.Ordinal)
                {
                    ["lhs"] = "0x" + pair.A.ToString("x16"),
                    ["rhs"] = "0x" + pair.B.ToString("x16")
                }))).ToArray());
    }

    private static bool TryWord(string? text, out ulong word)
    {
        word = 0;
        if (text is not { Length: 18 } ||
            !text.StartsWith("0x", StringComparison.Ordinal))
            return false;
        foreach (char c in text.AsSpan(2))
            if (c is not (>= '0' and <= '9' or >= 'a' and <= 'f'))
                return false;
        return ulong.TryParse(text.AsSpan(2), System.Globalization.NumberStyles.HexNumber,
            System.Globalization.CultureInfo.InvariantCulture, out word);
    }
}

/// <summary>
/// Separately instantiated gate. Requires exact historical Golden Git blob, an independently
/// reproducible Roslyn symbol fingerprint, P02 source-closure PE hash and portable PDB
/// mapping tied to that PE. It never reflects over or executes a user assembly.
/// Missing PE/PDB or a source-map mismatch is Blocked, not qualified.
/// </summary>
public sealed class PinnedAddWordOracleProvenanceGate(
    IIndependentBindingSourceVerifier? independentSourceVerifier = null)
    : IIndependentOracleProvenanceGate
{
    private static readonly Guid PdbSha256Guid = new("8829d00f-11b8-4213-878b-770e8597ac16");

    public Task<QualifiedOracleAttestation?> VerifyAsync(IGoldenHardwareOracle oracle,
        VerificationMaterial material, HardwareBindingEntry binding,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (oracle?.GetType() != typeof(PinnedAddWordOracle) ||
                !PinnedAddWordOracle.IsSelectedBinding(binding) ||
                material is null || material.Resolutions is null ||
                material.OracleAssemblyFile is null || material.OraclePdbFile is null ||
                !ImmutableVerificationEvidence.IsSha256(material.OracleAssemblySha256) ||
                !ImmutableVerificationEvidence.IsSha256(material.OraclePdbSha256) ||
                independentSourceVerifier is null)
                return Task.FromResult<QualifiedOracleAttestation?>(null);

            byte[] bytes = FrozenSessionVerificationMaterialProvider.ReadBytes(material.SourceFile, cancellationToken);
            string sourceSha = ImmutableVerificationEvidence.Sha256(bytes);
            string oracleSha = ImmutableVerificationEvidence.ReadPinnedFile(material.OracleSourceFile, cancellationToken: cancellationToken);
            string peSha = ImmutableVerificationEvidence.ReadPinnedFile(material.OracleAssemblyFile,
                32 * 1024 * 1024, cancellationToken);
            string pdbSha = ImmutableVerificationEvidence.ReadPinnedFile(material.OraclePdbFile,
                32 * 1024 * 1024, cancellationToken);
            if (sourceSha != oracleSha || sourceSha != binding.Source.SourceDigest ||
                sourceSha != material.OracleSourceSha256 ||
                peSha != material.OracleAssemblySha256 || pdbSha != material.OraclePdbSha256)
                return Task.FromResult<QualifiedOracleAttestation?>(null);
            BindingResolutionResult? resolution = material.Resolutions.SingleOrDefault(r =>
                r.Binding.BindingId == binding.BindingId);
            if (resolution is null ||
                resolution.OwnedSourceClosure?.PrimaryAssemblyDigest != peSha ||
                resolution.ResolvedSource?.SourceDigest != sourceSha ||
                resolution.ResolvedSource.SymbolDigest != binding.Source.SymbolDigest)
                return Task.FromResult<QualifiedOracleAttestation?>(null);
            byte[] header = Encoding.ASCII.GetBytes("blob " + bytes.Length + "\0");
            using IncrementalHash blobHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            blobHash.AppendData(header);
            for (int offset = 0; offset < bytes.Length; offset += 8192)
            {
                cancellationToken.ThrowIfCancellationRequested();
                blobHash.AppendData(bytes, offset, Math.Min(8192, bytes.Length - offset));
            }
            cancellationToken.ThrowIfCancellationRequested();
            string gitBlob = Convert.ToHexString(blobHash.GetHashAndReset()).ToLowerInvariant();
            if (gitBlob != PinnedAddWordOracle.GoldenBlobSha1)
                return Task.FromResult<QualifiedOracleAttestation?>(null);
            HardwareBindingsLock boundLock = HardwareBindingLockCodec.Parse(
                ImmutableVerificationEvidence.ReadBoundedUtf8Text(material.LockFile, cancellationToken: cancellationToken));
            if (material.Manifest is null || material.Target is null ||
                boundLock.Bindings.SingleOrDefault(x => x.BindingId == binding.BindingId) is not
                    { } locked || locked.SourceSymbolDigest != binding.Source.SymbolDigest)
                return Task.FromResult<QualifiedOracleAttestation?>(null);
            // P02 owns independent source/closure authority. This gate MUST NOT
            // self-certify a PE/PDB pair based only on matching, forgeable hashes.
            IndependentBindingSourceVerification? independent =
                independentSourceVerifier.Verify(binding, resolution.OwnedSourceClosure!,
                    cancellationToken);
            if (independent is null ||
                string.IsNullOrWhiteSpace(independent.VerifierId) ||
                string.IsNullOrWhiteSpace(independent.Origin) ||
                independent.Source.SourceDigest != sourceSha ||
                independent.Source.SymbolDigest != binding.Source.SymbolDigest ||
                independent.Source.Assembly != binding.Source.Assembly ||
                independent.Source.DeclaringType != binding.Source.Type ||
                independent.Source.Member != binding.Source.Member ||
                independent.TargetDigest != boundLock.TargetDigest ||
                independent.ToolchainDigest != boundLock.ToolchainDigest ||
                independent.SemanticContractDigest != locked.SemanticContractDigest ||
                JsonSerializer.Serialize(independent.Target) !=
                    JsonSerializer.Serialize(material.Target) ||
                !VerifiedBytes(independent.SourceFile, sourceSha) ||
                !VerifiedBytes(independent.PrimaryAssembly, peSha) ||
                !VerifiedBytes(independent.PrimaryBody, independent.PrimaryBody.Sha256) ||
                independent.Closure.PrimaryAssemblyDigest != peSha ||
                !independent.Closure.BodyReferenceDigests.SequenceEqual(
                    resolution.OwnedSourceClosure!.BodyReferenceDigests) ||
                !independent.Closure.MetadataOnlyReferenceDigests.SequenceEqual(
                    resolution.OwnedSourceClosure.MetadataOnlyReferenceDigests) ||
                independent.OwnedBodyReferences.Count !=
                    independent.Closure.BodyReferenceDigests.Count ||
                independent.MetadataReferences.Count !=
                    independent.Closure.MetadataOnlyReferenceDigests.Count ||
                independent.OwnedBodyReferences.Where((x,i) =>
                    !VerifiedBytes(x, independent.Closure.BodyReferenceDigests[i])).Any() ||
                independent.MetadataReferences.Where((x,i) =>
                    !VerifiedBytes(x, independent.Closure.MetadataOnlyReferenceDigests[i])).Any())
                return Task.FromResult<QualifiedOracleAttestation?>(null);

            string computedSymbol = ComputeExpectedSymbol(binding, sourceSha);
            if (computedSymbol != binding.Source.SymbolDigest)
                return Task.FromResult<QualifiedOracleAttestation?>(null);
            if (!MatchesPortablePdb(material.OracleAssemblyFile, material.OraclePdbFile,
                binding.Source.Assembly!, sourceSha, binding.Source.Path))
                return Task.FromResult<QualifiedOracleAttestation?>(null);
            string receipt = ImmutableVerificationEvidence.HashText(
                "cw-int10/pinned-addword-oracle-attestation/v1\n" +
                binding.BindingId + "\n" + sourceSha + "\n" + computedSymbol +
                "\n" + peSha + "\n" + pdbSha);
            return Task.FromResult<QualifiedOracleAttestation?>(
                new QualifiedOracleAttestation(
                    "cw-int10/pinned-addword-pe-pdb/v1", receipt, oracleSha,
                    binding.BindingId, sourceSha, computedSymbol));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Any incomplete/malformed metadata closure is a missing qualification,
            // never a positive oracle claim.
            return Task.FromResult<QualifiedOracleAttestation?>(null);
        }
    }

    private static bool VerifiedBytes(VerifiedBindingArtifact artifact, string expected) =>
        ImmutableVerificationEvidence.IsSha256(expected) &&
        artifact.Sha256 == expected && artifact.Bytes.Length is > 0 and <= 32 * 1024 * 1024 &&
        ImmutableVerificationEvidence.Sha256(artifact.Bytes.Span) == expected;

    private static string ComputeExpectedSymbol(HardwareBindingEntry binding, string sourceSha)
    {
        HardwareBindingSource s = binding.Source;
        string json = JsonSerializer.Serialize(new
        {
            s.Repository, s.Commit, s.Path, Assembly = s.Assembly,
            Type = PinnedAddWordOracle.GoldenType, Member = "AddWord",
            MemberKind = "method",
            ParameterTypes = new[] { "System.UInt64", "System.UInt64" },
            ReturnType = "System.UInt64", GenericArity = 0,
            SourceDigest = sourceSha
        });
        return ImmutableVerificationEvidence.HashText(
            "CircuitWeave/roslyn-exact-symbol/v1\n" + json);
    }

    private static bool MatchesPortablePdb(string assemblyPath, string pdbPath,
        string assemblyName, string sourceSha, string sourcePath)
    {
        using FileStream peStream = File.OpenRead(assemblyPath);
        using PEReader pe = new(peStream);
        if (!pe.HasMetadata) return false;
        MetadataReader reader = pe.GetMetadataReader();
        if (!reader.IsAssembly ||
            reader.GetString(reader.GetAssemblyDefinition().Name) != assemblyName)
            return false;
        List<MethodDefinitionHandle> methods = new List<MethodDefinitionHandle>();
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            if (reader.GetString(type.Namespace) + "." + reader.GetString(type.Name) !=
                PinnedAddWordOracle.GoldenType) continue;
            foreach (MethodDefinitionHandle methodHandle in type.GetMethods())
                if (reader.GetString(reader.GetMethodDefinition(methodHandle).Name) == "AddWord")
                    methods.Add(methodHandle);
        }
        if (methods.Count != 1) return false;
        MethodDefinition method = reader.GetMethodDefinition(methods[0]);
        byte[] signature = reader.GetBlobBytes(method.Signature);
        // Managed default signature: two ulong parameters and ulong return.
        if ((method.Attributes & MethodAttributes.Static) == 0 ||
            method.RelativeVirtualAddress == 0 ||
            !signature.SequenceEqual(new byte[] { 0x00, 0x02, 0x0b, 0x0b, 0x0b }))
            return false;

        DebugDirectoryEntry[] codeViewEntries = pe.ReadDebugDirectory()
            .Where(e => e.Type == DebugDirectoryEntryType.CodeView).ToArray();
        if (codeViewEntries.Length != 1) return false;
        CodeViewDebugDirectoryData cv = pe.ReadCodeViewDebugDirectoryData(codeViewEntries[0]);
        if (cv.Age != 1) return false;
        using FileStream pdbStream = File.OpenRead(pdbPath);
        using MetadataReaderProvider provider = MetadataReaderProvider.FromPortablePdbStream(
            pdbStream, MetadataStreamOptions.LeaveOpen);
        MetadataReader pdb = provider.GetMetadataReader();
        byte[] pdbId = pdb.DebugMetadataHeader.Id.ToArray();
        if (pdbId.Length < 16 || new Guid(pdbId.AsSpan(0, 16)) != cv.Guid)
            return false;

        DocumentHandle expectedDocument = default;
        foreach (DocumentHandle handle in pdb.Documents)
        {
            Document document = pdb.GetDocument(handle);
            string path = pdb.GetString(document.Name).Replace('\\', '/');
            if ((path == sourcePath || path.EndsWith("/" + sourcePath,
                StringComparison.Ordinal)) &&
                pdb.GetGuid(document.HashAlgorithm) == PdbSha256Guid &&
                Convert.ToHexString(pdb.GetBlobBytes(document.Hash))
                    .Equals(sourceSha, StringComparison.OrdinalIgnoreCase))
            {
                expectedDocument = handle;
                break;
            }
        }
        if (expectedDocument.IsNil) return false;
        MethodDebugInformationHandle infoHandle =
            MetadataTokens.MethodDebugInformationHandle(MetadataTokens.GetRowNumber(methods[0]));
        MethodDebugInformation info = pdb.GetMethodDebugInformation(infoHandle);
        return info.GetSequencePoints().Any(point => !point.IsHidden &&
            (point.Document.IsNil ? info.Document : point.Document) == expectedDocument);
    }
}
