using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class WindowsCscGeneratorObservationAttestationV1Fixtures
{
    public static int Run()
    {
        using ECDsa signer = ECDsa.Create(ECCurve.CreateFromFriendlyName("nistP256"));
        byte[] publicKey = Encoding.UTF8.GetBytes(signer.ExportSubjectPublicKeyInfoPem());
        string publicKeySha = Convert.ToHexStringLower(SHA256.HashData(publicKey));
        var unsigned = new CSharpHlsWindowsCscGeneratorObservationAttestationV1(
            CSharpHlsWindowsCscGeneratorObservationAttestationReaderV1.Schema, "test-windows-csc-v1",
            "fixture-run-001", "capture-root:fixture", "1".Repeat64(), "2".Repeat64(), "3".Repeat64(),
            "Complete", "Complete", "Complete", "4".Repeat64(), "5".Repeat64(), "6".Repeat64(),
            "7".Repeat64(), "8".Repeat64(), "9".Repeat64(), "a".Repeat64(),
            CSharpHlsWindowsCscGeneratorObservationAttestationReaderV1.EmptyOutputSetSha256, 0,
            1200, 1201, 134096846000000000, true, 0, false, false, "b".Repeat64(),
            "c".Repeat64(), "d".Repeat64(), 4, 1_610_612_736, true, true, true,
            "2026-12-08T08:30:00.0000000+00:00", "pending");
        byte[] bytes = Sign(unsigned, signer);
        var pins = new CSharpHlsWindowsCscGeneratorObservationExpectedPinsV1(
            "fixture-run-001", "capture-root:fixture", "1".Repeat64(), "2".Repeat64(),
            "3".Repeat64(), "4".Repeat64(), "5".Repeat64(), "6".Repeat64(),
            "7".Repeat64(), "8".Repeat64(), "9".Repeat64(), "a".Repeat64(),
            CSharpHlsWindowsCscGeneratorObservationAttestationReaderV1.EmptyOutputSetSha256,
            "b".Repeat64(), "c".Repeat64(), "d".Repeat64(), 4, 1_610_612_736);
        DateTimeOffset now = DateTimeOffset.Parse("2026-12-08T08:35:00Z", System.Globalization.CultureInfo.InvariantCulture);

        if (!Read(bytes, pins, publicKey, publicKeySha, now, out var result) ||
            result is not { VerificationStatus: "VerifiedObservationNotAdmitted", ZeroOutputScope: "AcceptedZeroOutputForCapturedRootOnly" })
            throw new InvalidDataException("Valid fixture did not verify as a non-admitted zero-output observation.");
        if (Read(bytes, pins with { RunId = "other-run" }, publicKey, publicKeySha, now, out _))
            throw new InvalidDataException("Mismatched externally pinned run was accepted.");
        RejectSigned(unsigned with { TimedOut = true }, "timeout");
        RejectSigned(unsigned with { Cancelled = true }, "cancellation");
        RejectSigned(unsigned with { ExitCode = 1 }, "nonzero exit");
        RejectSigned(unsigned with { GeneratedOutputFileCount = 1 }, "nonempty output set");
        RejectSigned(unsigned with { JobCleanupSucceeded = false }, "incomplete cleanup");
        RejectSigned(unsigned with { DependencyClosureStatus = "NotEstablished" }, "incomplete dependency closure");
        RejectSigned(unsigned with { IssuedUtc = "2026-12-08T08:00:00.0000000+00:00" }, "stale observation");

        byte[] badSignature = (byte[])bytes.Clone();
        badSignature[^4] = badSignature[^4] == (byte)'A' ? (byte)'B' : (byte)'A';
        if (Read(badSignature, pins, publicKey, publicKeySha, now, out _))
            throw new InvalidDataException("Mutated signature was accepted.");
        byte[] unknownVersion = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace(
            "windows-csc-generator-observation-attestation/v1", "windows-csc-generator-observation-attestation/v2", StringComparison.Ordinal));
        if (Read(unknownVersion, pins, publicKey, publicKeySha, now, out _))
            throw new InvalidDataException("Unknown attestation version was accepted.");
        byte[] duplicate = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Insert(1, "\"schema\":\"duplicate\","));
        if (Read(duplicate, pins, publicKey, publicKeySha, now, out _))
            throw new InvalidDataException("Duplicate JSON property was accepted.");
        byte[] unknownField = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(bytes).Replace(
            "{\"schema\":", "{\"unreviewed\":true,\"schema\":", StringComparison.Ordinal));
        if (Read(unknownField, pins, publicKey, publicKeySha, now, out _))
            throw new InvalidDataException("Unknown mandatory JSON property was accepted.");
        byte[] nonCanonical = bytes.Concat(Encoding.UTF8.GetBytes(" ")).ToArray();
        if (Read(nonCanonical, pins, publicKey, publicKeySha, now, out _))
            throw new InvalidDataException("Noncanonical trailing whitespace was accepted.");
        if (Read(bytes, pins, publicKey, "0".Repeat64(), now, out _))
            throw new InvalidDataException("Untrusted public-key pin was accepted.");
        byte[] privateKeyPem = Encoding.UTF8.GetBytes(signer.ExportPkcs8PrivateKeyPem());
        if (Read(bytes, pins, privateKeyPem, Convert.ToHexStringLower(SHA256.HashData(privateKeyPem)), now, out _))
            throw new InvalidDataException("Private-key PEM was accepted as an external public-key trust anchor.");

        Console.WriteLine("PASS: signed zero-output fixture verified; external scope, key, signature, version, duplicate/unknown fields and canonical bytes fail closed; admission remains NotAdmitted.");
        return 0;

        void RejectSigned(CSharpHlsWindowsCscGeneratorObservationAttestationV1 mutation, string label)
        {
            if (Read(Sign(mutation, signer), pins, publicKey, publicKeySha, now, out _))
                throw new InvalidDataException($"Signed {label} mutation was accepted.");
        }
    }

    private static bool Read(byte[] bytes, CSharpHlsWindowsCscGeneratorObservationExpectedPinsV1 pins,
        byte[] key, string keySha, DateTimeOffset now, out CSharpHlsWindowsCscGeneratorObservationResultV1? result) =>
        CSharpHlsWindowsCscGeneratorObservationAttestationReaderV1.TryReadAndVerify(bytes, pins,
            key, "test-windows-csc-v1", keySha, now, out result, out _);

    private static byte[] Sign(CSharpHlsWindowsCscGeneratorObservationAttestationV1 value, ECDsa signer)
    {
        byte[] payload = CSharpHlsWindowsCscGeneratorObservationAttestationReaderV1.SerializeSigningPayloadCanonical(value);
        string signature = Convert.ToBase64String(signer.SignData(payload, HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        return CSharpHlsWindowsCscGeneratorObservationAttestationReaderV1.SerializeCanonical(
            value with { SignatureBase64 = signature });
    }

    private static string Repeat64(this string value) => new(value[0], 64);
}
