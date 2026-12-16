using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Cli;

string digest = new('a', 64);
var binding = new CSharpHlsVerifierAttestationBindingV1(
    digest, digest, digest, digest, digest, digest, digest, digest,
    digest, digest, digest, digest, digest, 65536, "PASS");
DateTimeOffset now = DateTimeOffset.UtcNow;
using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
string privatePem = key.ExportECPrivateKeyPem();
byte[] publicPem = Encoding.UTF8.GetBytes(key.ExportSubjectPublicKeyInfoPem());
string pin = Convert.ToHexStringLower(SHA256.HashData(publicPem));
var receipt = CSharpHlsVerifierAttestationV1Codec.Sign("unit-test", privatePem, binding, now);
if (!CSharpHlsVerifierAttestationV1Codec.VerifyBound(receipt, "unit-test", publicPem, pin, binding, now) ||
    CSharpHlsVerifierAttestationV1Codec.VerifyBound(receipt, "unit-test", publicPem, pin,
        binding with { RtlSha256 = new string('b', 64) }, now))
    throw new Exception("P-256 positive or binding refusal failed.");

try
{
    using var other = ECDsa.Create(ECCurve.CreateFromFriendlyName("secP256k1"));
    var payload = System.Text.Json.Nodes.JsonNode.Parse(CSharpHlsVerifierAttestationV1Codec.SerializeCanonical(receipt))!.AsObject();
    payload.Remove("signatureBase64");
    byte[] signedPayload = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(payload);
    var reSigned = receipt with { SignatureBase64 = Convert.ToBase64String(key.SignData(signedPayload, HashAlgorithmName.SHA256)) };
    if (!CSharpHlsVerifierAttestationV1Codec.VerifyBound(reSigned, "unit-test", publicPem, pin, binding, now))
        throw new Exception("Test payload serialization differs from signed payload.");
    var otherReceipt = receipt with { SignatureBase64 = Convert.ToBase64String(other.SignData(signedPayload, HashAlgorithmName.SHA256)) };
    byte[] otherPublic = Encoding.UTF8.GetBytes(other.ExportSubjectPublicKeyInfoPem());
    string otherPin = Convert.ToHexStringLower(SHA256.HashData(otherPublic));
    if (CSharpHlsVerifierAttestationV1Codec.VerifyBound(otherReceipt, "unit-test", otherPublic, otherPin, binding, now))
        throw new Exception("Non-P-256 verification accepted.");
    bool refused = false;
    try
    {
        _ = CSharpHlsVerifierAttestationV1Codec.Sign("unit-test", other.ExportECPrivateKeyPem(), binding, now);
    }
    catch (InvalidDataException) { refused = true; }
    if (!refused) throw new Exception("Non-P-256 key accepted.");
    Console.WriteLine("Non-P-256 refusal PASS.");
}
catch (PlatformNotSupportedException) { Console.WriteLine("Non-P-256 curve unavailable on this platform."); }
Console.WriteLine("P-256 signature and binding refusal PASS. Unit-test keys only.");