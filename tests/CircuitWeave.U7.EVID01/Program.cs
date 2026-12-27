using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Bindings.Resolution;
using CircuitWeave.Contracts;
using CircuitWeave.Verification;
using CircuitWeave.Verification.IndependentLadder;

static void Check(bool value, string message)
{
    if (!value) throw new InvalidOperationException(message);
}
static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static string H(char c) => new string(c, 64);
static void Refuse(Action action, string message)
{
    try { action(); }
    catch (InvalidOperationException) { return; }
    throw new InvalidOperationException(message);
}

var root = Path.Combine(Path.GetTempPath(), "cw-u7-evid01-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(root);
try
{
    var fileA = Path.Combine(root, "proof-a.bin");
    var fileB = Path.Combine(root, "proof-b.bin");
    byte[] bytesA = Encoding.UTF8.GetBytes("synthetic independently emitted proof artifact A");
    byte[] bytesB = Encoding.UTF8.GetBytes("synthetic independently emitted proof artifact B");
    File.WriteAllBytes(fileA, bytesA);
    File.WriteAllBytes(fileB, bytesB);
    var files = new[]
    {
        new VerificationRtlFile("proof-a.bin", Hash(bytesA)),
        new VerificationRtlFile("proof-b.bin", Hash(bytesB))
    };
    byte[] rawOutput = Encoding.UTF8.GetBytes("synthetic raw stdout receipt; not the artifact set");
    // A real, correctly signed P06 authority document is still not a P02 authority
    // receipt. Keep both authority domains explicit in this cross-gate fixture.
    var p06Authority = new SignedVerificationAuthorityDocument(
        SignedVerificationAuthorityDocument.Schema, "stage-attestation",
        "fixture-p06-authority", "synthetic.scalar.fixture", "GoldenVectors",
        H('a'), H('4'), H('f'), H('0'), H('b'), H('c'), H('e'), H('2'), H('d'),
        "fixture-1", "tool --check", H('5'), H('6'), "scalar-combinational", null,
        H('7'), "", "", "");
    using var fixtureAuthorityKey = System.Security.Cryptography.ECDsa.Create(
        System.Security.Cryptography.ECCurve.NamedCurves.nistP256);
    byte[] authoritySignature = fixtureAuthorityKey.SignData(p06Authority.SigningBytes(),
        System.Security.Cryptography.HashAlgorithmName.SHA256,
        System.Security.Cryptography.DSASignatureFormat.IeeeP1363FixedFieldConcatenation);
    p06Authority = p06Authority with { SignatureBase64 = Convert.ToBase64String(authoritySignature) };
    byte[] authorityPayload = p06Authority.CanonicalBytes();
    Check(fixtureAuthorityKey.VerifyData(p06Authority.SigningBytes(), authoritySignature,
        System.Security.Cryptography.HashAlgorithmName.SHA256,
        System.Security.Cryptography.DSASignatureFormat.IeeeP1363FixedFieldConcatenation),
        "P06 fixture authority signature must verify in its own domain");
    Check(SignedVerificationAuthorityDocument.ParseCanonical(authorityPayload) is not null,
        "P06 fixture authority receipt must be canonical");
    Check(SignedBindingEvidenceAuthorityReceipt.ParseCanonical(authorityPayload) is null,
        "a signed P06 authority document must not be interpreted as a P02 authority receipt");
    string artifactSet = ImmutableVerificationEvidence.HashText(string.Concat(files
        .OrderBy(x => x.RelativePath, StringComparer.Ordinal)
        .Select(x => x.RelativePath + "\0" + x.Sha256 + "\n")));
    Check(Hash(rawOutput) != artifactSet, "fixture must keep raw payload and ordered artifact-set domains distinct");

    var evidence = new VerificationEvidence("", VerificationStage.GoldenVectors,
        VerificationDisposition.Passed, H('a'), H('b'), H('c'), H('d'), "fixture-command", 0,
        artifactSet, null)
    {
        TargetDigest = H('e'), LockDigest = H('f'), InputSha256 = H('1'),
        OutputSha256 = Hash(rawOutput), ToolBinarySha256 = H('2'), ToolVersion = "fixture-1",
        RawOutputPayload = rawOutput.ToArray(),
        AuthorityId = "independent-fixture-review", AuthorityEvidenceSha256 = Hash(authorityPayload)
    };
    evidence = evidence with { EvidenceId = ImmutableVerificationEvidence.ComputeId(evidence) };

    const string bindingId = "synthetic.scalar.fixture";
    string symbol = H('4');
    var mapped = P06P02ReceiptMappingV1.Map(evidence, bindingId, symbol, rawOutput,
        authorityPayload, root, files);
    var replayed = P06P02ReceiptMappingV1.Map(evidence, bindingId, symbol, rawOutput,
        authorityPayload, root, files);
    Check(mapped.Payload.AsSpan().SequenceEqual(replayed.Payload),
        "repeating P06-to-P02 mapping over identical fixture inputs produces byte-identical payload");
    Check(mapped.Reference == replayed.Reference &&
          mapped.Reference.EvidenceId == replayed.Reference.EvidenceId &&
          mapped.Reference.Digest == replayed.Reference.Digest &&
          mapped.Reference.Level == replayed.Reference.Level &&
          mapped.Reference.SourceDigest == replayed.Reference.SourceDigest &&
          mapped.Reference.HwirDigest == replayed.Reference.HwirDigest &&
          mapped.Reference.RtlDigest == replayed.Reference.RtlDigest &&
          mapped.Reference.ToolchainDigest == replayed.Reference.ToolchainDigest,
        "repeating P06-to-P02 mapping preserves every evidence-reference field");
    var read = P06P02ReceiptMappingV1.ReadAndValidate(mapped.Payload, mapped.Reference,
        bindingId, symbol);
    Check(mapped.Reference.Digest == Hash(mapped.Payload), "P02 reference pins exact versioned mapping bytes");
    Check(read.RawOutputSha256 == Hash(rawOutput) && read.ArtifactSetSha256 == artifactSet,
        "receipt preserves raw-output and ordered-artifact digest domains separately");
    Check(Convert.FromBase64String(read.RawOutputPayloadBase64).AsSpan().SequenceEqual(rawOutput),
        "receipt transports exact raw P06 output bytes for replay");
    Check(read.RawOutputSha256 != read.ArtifactSetSha256,
        "receipt never aliases raw payload SHA to aggregate artifact SHA");

    byte[] maximumRawOutput = new byte[16_777_216];
    var maximumEvidence = evidence with
    {
        OutputSha256 = Hash(maximumRawOutput),
        RawOutputPayload = maximumRawOutput
    };
    maximumEvidence = maximumEvidence with
        { EvidenceId = ImmutableVerificationEvidence.ComputeId(maximumEvidence) };
    var maximumMapped = P06P02ReceiptMappingV1.Map(maximumEvidence, bindingId, symbol,
        maximumRawOutput, authorityPayload, root, files);
    var maximumRead = P06P02ReceiptMappingV1.ReadAndValidate(maximumMapped.Payload,
        maximumMapped.Reference, bindingId, symbol);
    Check(Convert.FromBase64String(maximumRead.RawOutputPayloadBase64).AsSpan()
        .SequenceEqual(maximumRawOutput),
        "exact 16 MiB raw P06 payload must map, round-trip and retain canonical bytes");
    byte[] oversizedRawOutput = new byte[16_777_218];
    Refuse(() => P06P02ReceiptMappingV1.Map(maximumEvidence with
        { RawOutputPayload = oversizedRawOutput }, bindingId, symbol, oversizedRawOutput,
        authorityPayload, root, files),
        "raw P06 payload above the established 16 MiB bound must refuse before evidence revalidation");

    using (var cancelledRead = new CancellationTokenSource())
    {
        cancelledRead.Cancel();
        bool observedCancellation = false;
        try
        {
            P06P02ReceiptMappingV1.ReadAndValidate(mapped.Payload, mapped.Reference,
                bindingId, symbol, cancelledRead.Token);
        }
        catch (OperationCanceledException) { observedCancellation = true; }
        Check(observedCancellation,
            "pre-cancelled canonical receipt read must preserve caller cancellation");
    }

    Refuse(() => P06P02ReceiptMappingV1.Map(evidence with { OutputSha256 = artifactSet },
        bindingId, symbol, rawOutput, authorityPayload, root, files),
        "aggregate substituted for raw output SHA must refuse");
    Refuse(() => P06P02ReceiptMappingV1.Map(evidence with { ArtifactDigest = Hash(rawOutput) },
        bindingId, symbol, rawOutput, authorityPayload, root, files),
        "raw output SHA substituted for artifact aggregate must refuse");
    Refuse(() => P06P02ReceiptMappingV1.Map(evidence, bindingId, symbol,
        Encoding.UTF8.GetBytes("mutated raw output"), authorityPayload, root, files),
        "mutated raw output bytes must refuse");
    Refuse(() => P06P02ReceiptMappingV1.Map(evidence with
        { RawOutputPayload = Encoding.UTF8.GetBytes("mutated retained raw evidence") },
        bindingId, symbol, rawOutput, authorityPayload, root, files),
        "raw bytes detached from the P06 evidence envelope must refuse");
    Refuse(() => P06P02ReceiptMappingV1.Map(evidence, bindingId, symbol, rawOutput,
        Encoding.UTF8.GetBytes("wrong authority bytes"), root, files),
        "unbound authority bytes must refuse");
    Refuse(() => P06P02ReceiptMappingV1.ReadAndValidate(mapped.Payload,
        mapped.Reference with { RtlDigest = H('9') }, bindingId, symbol),
        "wrong P02 scope must refuse");
    Refuse(() => P06P02ReceiptMappingV1.ReadAndValidate(mapped.Payload,
        mapped.Reference, "other.binding", symbol), "wrong binding subject must refuse");
    Refuse(() => P06P02ReceiptMappingV1.Map(evidence with { Disposition = VerificationDisposition.NotRun },
        bindingId, symbol, rawOutput, authorityPayload, root, files),
        "NotRun must not map as evidence");
    Refuse(() => P06P02ReceiptMappingV1.Map(evidence, bindingId, symbol, rawOutput,
        authorityPayload, root, new[] { new VerificationRtlFile("../proof-a.bin", Hash(bytesA)) }),
        "artifact traversal must refuse");
    Refuse(() => P06P02ReceiptMappingV1.Map(evidence, bindingId, symbol, rawOutput,
        authorityPayload, root, new[] { files[0], files[0] }),
        "duplicate artifact path must refuse");
    if (OperatingSystem.IsWindows())
        Refuse(() => P06P02ReceiptMappingV1.Map(evidence, bindingId, symbol, rawOutput,
            authorityPayload, root, new[]
            {
                files[0], new VerificationRtlFile("PROOF-A.BIN", Hash(bytesA))
            }), "Windows case-aliased artifact path must refuse");
    Refuse(() => P06P02ReceiptMappingV1.Map(evidence, bindingId, symbol, rawOutput,
        authorityPayload, root, new[] { new VerificationRtlFile(fileA, Hash(bytesA)) }),
        "absolute artifact path must refuse");
    byte[] unknownProperty = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(mapped.Payload)
        .Replace("{\"schema\":", "{\"ignored\":true,\"schema\":", StringComparison.Ordinal));
    Refuse(() => P06P02ReceiptMappingV1.ReadAndValidate(unknownProperty,
        mapped.Reference with { Digest = Hash(unknownProperty) }, bindingId, symbol),
        "unknown JSON property must refuse");
    string serialized = Encoding.UTF8.GetString(mapped.Payload);
    byte[] duplicateProperty = Encoding.UTF8.GetBytes(serialized.Replace(
        "\"schema\":\"cw.p06-p02.receipt-map/v1\"",
        "\"schema\":\"cw.p06-p02.receipt-map/v1\",\"schema\":\"cw.p06-p02.receipt-map/v1\"",
        StringComparison.Ordinal));
    Refuse(() => P06P02ReceiptMappingV1.ReadAndValidate(duplicateProperty,
        mapped.Reference with { Digest = Hash(duplicateProperty) }, bindingId, symbol),
        "duplicate JSON property must refuse");
    byte[] noncanonical = Encoding.UTF8.GetBytes(" " + serialized);
    Refuse(() => P06P02ReceiptMappingV1.ReadAndValidate(noncanonical,
        mapped.Reference with { Digest = Hash(noncanonical) }, bindingId, symbol),
        "noncanonical JSON bytes must refuse");
    byte[] numericStage = Encoding.UTF8.GetBytes(serialized.Replace(
        "\"stage\":\"GoldenVectors\"", "\"stage\":\"3\"", StringComparison.Ordinal));
    Refuse(() => P06P02ReceiptMappingV1.ReadAndValidate(numericStage,
        mapped.Reference with { Digest = Hash(numericStage) }, bindingId, symbol),
        "numeric/undefined enum stage must refuse");
    byte[] forgedScope = Encoding.UTF8.GetBytes(serialized.Replace(
        "\"targetSha256\":\"" + H('e') + "\"",
        "\"targetSha256\":\"" + H('8') + "\"", StringComparison.Ordinal));
    Refuse(() => P06P02ReceiptMappingV1.ReadAndValidate(forgedScope,
        mapped.Reference with { Digest = Hash(forgedScope) }, bindingId, symbol),
        "descriptor/P06 scope substitution must refuse");
    byte[] forgedRawEvidence = Encoding.UTF8.GetBytes(serialized.Replace(
        Convert.ToBase64String(rawOutput), Convert.ToBase64String(Encoding.UTF8.GetBytes("other raw bytes")),
        StringComparison.Ordinal));
    Refuse(() => P06P02ReceiptMappingV1.ReadAndValidate(forgedRawEvidence,
        mapped.Reference with { Digest = Hash(forgedRawEvidence) }, bindingId, symbol),
        "raw evidence bytes changed under a freshly recomputed outer digest must refuse");

    File.WriteAllText(fileA, "stale artifact bytes");
    Refuse(() => P06P02ReceiptMappingV1.Map(evidence, bindingId, symbol, rawOutput,
        authorityPayload, root, files),
        "stale artifact bytes must refuse before receipt mapping");

    // Cross-gate fixture: only synthetic data and separate ephemeral authority
    // keys. The actual P02 reader and verifier consume a P06-mapped payload, but
    // this does not exercise the full admission gate or establish any proof.
    string crossRoot = Path.Combine(root, "p06-p02-cross-gate");
    Directory.CreateDirectory(crossRoot);
    byte[] crossSource = "synthetic source bytes"u8.ToArray();
    byte[] crossHwir = "synthetic HWIR bytes"u8.ToArray();
    byte[] crossRtl = "synthetic RTL bytes"u8.ToArray();
    byte[] crossTool = "synthetic tool bytes; never executed"u8.ToArray();
    byte[] crossRaw = "synthetic verifier stdout bytes"u8.ToArray();
    string crossSourceSha = Hash(crossSource);
    string crossHwirSha = Hash(crossHwir);
    string crossRtlSha = Hash(crossRtl);
    string crossToolSha = Hash(crossTool);
    const string crossBindingId = "synthetic.p06-p02.binding";
    string crossSymbolSha = H('5');
    string crossToolchainSha = H('6');
    var crossTarget = new HwTargetDescription("portable", "fixture", "fixture-backend",
        ToolchainDigest: crossToolchainSha);
    string crossTargetSha = BindingResolutionDigests.Target(crossTarget);
    byte[] crossManifest = "synthetic canonical manifest bytes"u8.ToArray();
    byte[] crossLock = "synthetic canonical lock bytes"u8.ToArray();
    string crossManifestSha = Hash(crossManifest);
    string crossLockSha = Hash(crossLock);
    string crossContractSha = H('7');
    string crossImplementationSha = H('8');
    byte[] crossProof = "independently reviewed fixture proof bytes; no native run"u8.ToArray();
    string crossProofSha = Hash(crossProof);
    var crossOutputFiles = new[]
    {
        new VerificationRtlFile("proof-a.bin", Hash(bytesA)),
        new VerificationRtlFile("proof-b.bin", Hash(bytesB))
    };
    string crossArtifactSet = ImmutableVerificationEvidence.HashText(string.Concat(crossOutputFiles
        .OrderBy(x => x.RelativePath, StringComparer.Ordinal)
        .Select(x => x.RelativePath + "\0" + x.Sha256 + "\n")));
    var crossFilesRoot = Path.Combine(crossRoot, "outputs");
    Directory.CreateDirectory(crossFilesRoot);
    File.WriteAllBytes(Path.Combine(crossFilesRoot, "proof-a.bin"), bytesA);
    File.WriteAllBytes(Path.Combine(crossFilesRoot, "proof-b.bin"), bytesB);
    using var p06AuthorityKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    using var p02AuthorityKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    Check(p06AuthorityKey.ExportSubjectPublicKeyInfoPem() != p02AuthorityKey.ExportSubjectPublicKeyInfoPem(),
        "P06 and P02 authority trust keys must be distinct");
    var crossP06Authority = new SignedVerificationAuthorityDocument(
        SignedVerificationAuthorityDocument.Schema, "stage-attestation", "fixture-p06-cross-authority",
        crossBindingId, VerificationStage.GoldenVectors.ToString(), crossSourceSha,
        crossSymbolSha, crossLockSha, H('9'), crossHwirSha, crossRtlSha, crossTargetSha,
        crossToolSha, crossToolchainSha, "fixture-1", "fixture-only command",
        Hash(crossRaw), crossArtifactSet, "scalar-combinational", null, crossProofSha, "", "", "");
    crossP06Authority = crossP06Authority with
    {
        SignatureBase64 = Convert.ToBase64String(p06AuthorityKey.SignData(
            crossP06Authority.SigningBytes(), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
    };
    byte[] crossP06AuthorityBytes = crossP06Authority.CanonicalBytes();
    Check(SignedVerificationAuthorityDocument.ParseCanonical(crossP06AuthorityBytes) is not null &&
        p06AuthorityKey.VerifyData(crossP06Authority.SigningBytes(),
            Convert.FromBase64String(crossP06Authority.SignatureBase64), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation),
        "P06 cross-gate fixture authority must verify under the distinct P06 trust key");
    string crossP06AuthoritySha = Hash(crossP06AuthorityBytes);
    var crossP06Evidence = new VerificationEvidence("", VerificationStage.GoldenVectors,
        VerificationDisposition.Passed, crossSourceSha, crossHwirSha, crossRtlSha,
        crossToolchainSha, "fixture-only oracle", 0, crossArtifactSet, null)
    {
        TargetDigest = crossTargetSha,
        LockDigest = crossLockSha,
        InputSha256 = H('a'),
        OutputSha256 = Hash(crossRaw),
        ToolBinarySha256 = crossToolSha,
        ToolVersion = "fixture-1",
        RawOutputPayload = crossRaw.ToArray(),
        AuthorityId = "fixture-p06-cross-authority",
        AuthorityEvidenceSha256 = crossP06AuthoritySha
    };
    crossP06Evidence = crossP06Evidence with
    {
        EvidenceId = ImmutableVerificationEvidence.ComputeId(crossP06Evidence)
    };
    var crossMapped = P06P02ReceiptMappingV1.Map(crossP06Evidence, crossBindingId,
        crossSymbolSha, crossRaw, crossP06AuthorityBytes, crossFilesRoot, crossOutputFiles);
    _ = P06P02ReceiptMappingV1.ReadAndValidate(crossMapped.Payload,
        crossMapped.Reference, crossBindingId, crossSymbolSha);

    var crossPayloadDir = Path.Combine(crossRoot, "evidence", "sha256");
    Directory.CreateDirectory(crossPayloadDir);
    string crossPayloadPath = Path.Combine(crossPayloadDir, crossMapped.Reference.Digest);
    string SaveCross(string name, byte[] bytes)
    {
        string path = Path.Combine(crossRoot, name);
        File.WriteAllBytes(path, bytes);
        return path;
    }
    File.WriteAllBytes(crossPayloadPath, crossMapped.Payload);
    string crossSourcePath = SaveCross("source.bin", crossSource);
    string crossHwirPath = SaveCross("hwir.bin", crossHwir);
    string crossRtlPath = SaveCross("rtl.bin", crossRtl);
    string crossToolPath = SaveCross("tool.bin", crossTool);
    string crossManifestPath = SaveCross("manifest.json", crossManifest);
    string crossLockPath = SaveCross("lock.json", crossLock);
    string crossTargetPath = SaveCross("target.json", Encoding.UTF8.GetBytes(
        System.Text.Json.JsonSerializer.Serialize(crossTarget)));
    string crossP02ProofPath = SaveCross("p02-proof.bin", crossProof);
    string crossP02ReceiptPath = SaveCross("p02-authority.json", Array.Empty<byte>());
    var crossPacket = new IndependentBindingEvidence(
        crossMapped.Reference.EvidenceId, VerificationStage.GoldenVectors.ToString(),
        "fixture/p06-runner", "fixture-p06-tool", "fixture-1", crossToolSha,
        crossBindingId, crossManifestSha, crossLockSha, crossTargetSha,
        crossSourceSha, crossSymbolSha, crossContractSha, crossImplementationSha,
        crossHwirSha, crossRtlSha, crossToolchainSha,
        "evidence/sha256/" + crossMapped.Reference.Digest, crossMapped.Reference.Digest,
        crossMapped.Payload, Array.Empty<BindingEvidenceInput>(),
        new VerifiedBindingArtifact(crossSourceSha, crossSource),
        new VerifiedBindingArtifact(crossHwirSha, crossHwir),
        new VerifiedBindingArtifact(crossRtlSha, crossRtl),
        new VerifiedBindingArtifact(crossToolSha, crossTool), crossTarget,
        crossManifest, crossLock);
    var crossFileSet = new BindingEvidenceFileSet(crossPayloadPath, crossSourcePath,
        crossHwirPath, crossRtlPath, crossToolPath, crossManifestPath, crossLockPath,
        crossTargetPath);
    var crossReader = new FileSystemBindingEvidenceArtifactReader(
        new Dictionary<string, BindingEvidenceArtifactRegistration>(StringComparer.Ordinal)
        {
            [crossMapped.Reference.EvidenceId] = new(crossPacket, crossFileSet)
        });
    var crossP02Receipt = SignedBindingEvidenceAuthorityReceipt.Unsigned(crossPacket,
        "fixture-p02-independent-authority", "fixture/p02-owner-domain", crossProofSha,
        "scalar-combinational");
    crossP02Receipt = crossP02Receipt with
    {
        SignatureBase64 = Convert.ToBase64String(p02AuthorityKey.SignData(
            crossP02Receipt.SigningBytes(), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
    };
    byte[] crossP02ReceiptBytes = crossP02Receipt.CanonicalBytes();
    File.WriteAllBytes(crossP02ReceiptPath, crossP02ReceiptBytes);
    var crossP02Verifier = new SignedBindingEvidenceVerifier(crossReader,
        p02AuthorityKey.ExportSubjectPublicKeyInfoPem(), "fixture-p02-independent-authority",
        "fixture/p02-owner-domain", new Dictionary<string, BindingEvidenceAuthorityFiles>(StringComparer.Ordinal)
        {
            [crossMapped.Reference.EvidenceId] = new(crossP02ReceiptPath, crossP02ProofPath)
        });
    var crossBinding = new HardwareBindingEntry { BindingId = crossBindingId };
    var crossBindingLock = new HardwareBindingsLock("fixture-lock/v1", crossManifestSha,
        H('b'), crossToolchainSha, crossTargetSha, Array.Empty<LockedBinding>());
    var crossRead = crossReader.Read(crossMapped.Reference);
    Check(crossRead is not null && crossRead.Payload.Span.SequenceEqual(crossMapped.Payload),
        "real P02 artifact reader must read exact P06-mapped payload bytes");
    Check(crossP02Verifier.Verify(crossBinding, crossBindingLock, crossMapped.Reference,
        crossRead!) is { Passed: true },
        "real P02 verifier accepts fixture P02 authority signature over the P06-mapped receipt");

    File.WriteAllBytes(crossP02ReceiptPath, crossP06AuthorityBytes);
    Check(crossP02Verifier.Verify(crossBinding, crossBindingLock, crossMapped.Reference,
        crossRead!) is null,
        "a P06 authority signature/document cannot substitute for P02 authority receipt");
    File.WriteAllBytes(crossP02ReceiptPath, crossP02ReceiptBytes);
    var wrongP02Scope = crossP02Receipt with { Scope = "different-scope" };
    wrongP02Scope = wrongP02Scope with
    {
        SignatureBase64 = Convert.ToBase64String(p02AuthorityKey.SignData(
            wrongP02Scope.SigningBytes(), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
    };
    File.WriteAllBytes(crossP02ReceiptPath, wrongP02Scope.CanonicalBytes());
    Check(crossP02Verifier.Verify(crossBinding, crossBindingLock, crossMapped.Reference,
        crossRead!) is null, "valid P02 signature with wrong scope must refuse");
    File.WriteAllBytes(crossP02ReceiptPath, crossP02ReceiptBytes);
    var wrongP02Binding = crossP02Receipt with { BindingId = "other.synthetic.binding" };
    wrongP02Binding = wrongP02Binding with
    {
        SignatureBase64 = Convert.ToBase64String(p02AuthorityKey.SignData(
            wrongP02Binding.SigningBytes(), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
    };
    File.WriteAllBytes(crossP02ReceiptPath, wrongP02Binding.CanonicalBytes());
    Check(crossP02Verifier.Verify(crossBinding, crossBindingLock, crossMapped.Reference,
        crossRead!) is null, "valid P02 signature with wrong binding must refuse");
    var wrongP02Lock = crossP02Receipt with { LockDigest = H('c') };
    wrongP02Lock = wrongP02Lock with
    {
        SignatureBase64 = Convert.ToBase64String(p02AuthorityKey.SignData(
            wrongP02Lock.SigningBytes(), HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation))
    };
    File.WriteAllBytes(crossP02ReceiptPath, wrongP02Lock.CanonicalBytes());
    Check(crossP02Verifier.Verify(crossBinding, crossBindingLock, crossMapped.Reference,
        crossRead!) is null, "valid P02 signature with wrong lock digest must refuse");
    File.WriteAllBytes(crossP02ReceiptPath, crossP02ReceiptBytes);
    File.WriteAllBytes(crossSourcePath, "mutated source after P02 read"u8.ToArray());
    Check(crossP02Verifier.Verify(crossBinding, crossBindingLock, crossMapped.Reference,
        crossRead!) is null, "source bytes mutated after P02 read must refuse on re-read");
    File.WriteAllBytes(crossSourcePath, crossSource);
    File.WriteAllBytes(crossRtlPath, "mutated RTL after P02 read"u8.ToArray());
    Check(crossP02Verifier.Verify(crossBinding, crossBindingLock, crossMapped.Reference,
        crossRead!) is null, "RTL bytes mutated after P02 read must refuse on re-read");

    Console.WriteLine("U7 EVID-01: P06→P02 mapped payload passed real P02 reader/verifier fixture checks with distinct ephemeral trust keys.");
    Console.WriteLine("P02 admission-gate integration, P08 promotion, native tools, and qualification: NotRun.");
}
finally
{
    Directory.Delete(root, recursive: true);
}
