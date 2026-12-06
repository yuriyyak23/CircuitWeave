using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Bindings.Resolution;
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
    var read = P06P02ReceiptMappingV1.ReadAndValidate(mapped.Payload, mapped.Reference,
        bindingId, symbol);
    Check(mapped.Reference.Digest == Hash(mapped.Payload), "P02 reference pins exact versioned mapping bytes");
    Check(read.RawOutputSha256 == Hash(rawOutput) && read.ArtifactSetSha256 == artifactSet,
        "receipt preserves raw-output and ordered-artifact digest domains separately");
    Check(Convert.FromBase64String(read.RawOutputPayloadBase64).AsSpan().SequenceEqual(rawOutput),
        "receipt transports exact raw P06 output bytes for replay");
    Check(read.RawOutputSha256 != read.ArtifactSetSha256,
        "receipt never aliases raw payload SHA to aggregate artifact SHA");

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

    Console.WriteLine("U7 EVID-01 P06/P02 receipt mapping v1 synthetic checks passed.");
    Console.WriteLine("P08 promotion, signed authority verification, native tools, and qualification: NotRun.");
}
finally
{
    Directory.Delete(root, recursive: true);
}
