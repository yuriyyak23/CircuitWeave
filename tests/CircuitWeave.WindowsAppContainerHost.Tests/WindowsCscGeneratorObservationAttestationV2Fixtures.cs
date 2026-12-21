using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class WindowsCscGeneratorObservationAttestationV2Fixtures
{
    public static int Run()
    {
        ReadSharedCoreHardwareBridgeFixture();
        RunSignedRefusalMutations();
        Console.WriteLine("PASS Windows Csc generator observation attestation v2: pre-observation and owned-symbol pins plus V1-equivalent scope verified; signature, schema/canonical, freshness, crosswalk, closure and cleanup refusals passed; VerifiedObservationNotAdmitted.");
        return 0;
    }

    private static void ReadSharedCoreHardwareBridgeFixture()
    {
        string root = Path.Combine(AppContext.BaseDirectory, "fixtures", "windows-csc-zero-output-v2");
        byte[] attestation = File.ReadAllBytes(Path.Combine(root, "positive-attestation.json"));
        byte[] pinsBytes = File.ReadAllBytes(Path.Combine(root, "external-pins.json"));
        byte[] publicKey = File.ReadAllBytes(Path.Combine(root, "trusted-public-key.pem"));
        if (Convert.ToHexStringLower(SHA256.HashData(attestation)) != "06ab60104c842111067085374e1758c5dc00d3481e20cd854e333aa7a7f07b37" ||
            Convert.ToHexStringLower(SHA256.HashData(pinsBytes)) != "a6fbbeff35f1838a50644f1f9c19d1b37086db67e99dd0c45089f30a59955c58" ||
            Convert.ToHexStringLower(SHA256.HashData(publicKey)) != "a012421905a112d7ccd060bb38bc1eb3932326e07ddbba81d4b342ab634a165e")
            throw new InvalidDataException("Shared Core/HB zero-output v2 fixture byte pins changed.");

        using JsonDocument document = JsonDocument.Parse(pinsBytes);
        JsonElement row = document.RootElement.GetProperty("pins");
        CSharpHlsWindowsCscGeneratorObservationExpectedPinsV2 pins = ParseExpectedPins(row);
        string keyId = document.RootElement.GetProperty("keyId").GetString()!;
        string keySha = document.RootElement.GetProperty("trustedPublicKeySha256").GetString()!;
        DateTimeOffset now = DateTimeOffset.Parse("2026-12-08T08:35:00.0000000+00:00", System.Globalization.CultureInfo.InvariantCulture);
        if (!Read(attestation, pins, publicKey, keyId, keySha, now, out CSharpHlsWindowsCscGeneratorObservationResultV2? result, out string error) ||
            result is not { VerificationStatus: "VerifiedObservationNotAdmitted",
                ZeroOutputScope: "AcceptedZeroOutputForPreObservationRequestAndOwnedSymbol" } ||
            result.PreObservationRequestSha256 != pins.PreObservationRequestSha256 ||
            result.ResolvedOwnedSymbolBindingSha256 != pins.ResolvedOwnedSymbolBindingSha256)
            throw new InvalidDataException("Shared Core/HB V2 fixture failed verification or promoted admission: " + error);

        (string Label, CSharpHlsWindowsCscGeneratorObservationExpectedPinsV2 Pins)[] pinMutations = new (string Label, CSharpHlsWindowsCscGeneratorObservationExpectedPinsV2 Pins)[]
        {
            ("pre-observation request", pins with { PreObservationRequestSha256 = "f".Repeat64() }),
            ("owned-symbol binding", pins with { ResolvedOwnedSymbolBindingSha256 = "e".Repeat64() }),
            ("run", pins with { InvocationPins = pins.InvocationPins with { RunId = "other-run" } }),
            ("project node", pins with { InvocationPins = pins.InvocationPins with { ProjectNodeId = "other-node" } }),
            ("project capture", pins with { InvocationPins = pins.InvocationPins with { ProjectCaptureSha256 = "f".Repeat64() } }),
            ("Csc input capture", pins with { InvocationPins = pins.InvocationPins with { CscInputCaptureSha256 = "f".Repeat64() } }),
            ("analyzer crosswalk", pins with { InvocationPins = pins.InvocationPins with { AnalyzerCrosswalkSha256 = "f".Repeat64() } }),
            ("dependency closure", pins with { InvocationPins = pins.InvocationPins with { DependencyClosureSha256 = "f".Repeat64() } }),
            ("Csc image", pins with { InvocationPins = pins.InvocationPins with { CscImageSha256 = "f".Repeat64() } }),
            ("probe image", pins with { InvocationPins = pins.InvocationPins with { LaunchProbeImageSha256 = "f".Repeat64() } }),
            ("Csc argv", pins with { InvocationPins = pins.InvocationPins with { CscArgvSha256 = "f".Repeat64() } }),
            ("Csc response", pins with { InvocationPins = pins.InvocationPins with { CscResponseSha256 = "f".Repeat64() } }),
            ("launch observation", pins with { InvocationPins = pins.InvocationPins with { LaunchObservationSha256 = "f".Repeat64() } }),
            ("output receipt", pins with { InvocationPins = pins.InvocationPins with { GeneratedOutputReceiptSha256 = "f".Repeat64() } }),
            ("output set", pins with { InvocationPins = pins.InvocationPins with { EmptyGeneratedOutputSetSha256 = "f".Repeat64() } }),
            ("isolation receipt", pins with { InvocationPins = pins.InvocationPins with { IsolationReceiptSha256 = "f".Repeat64() } }),
            ("read grants", pins with { InvocationPins = pins.InvocationPins with { DeclaredReadGrantSetSha256 = "f".Repeat64() } }),
            ("write grants", pins with { InvocationPins = pins.InvocationPins with { DeclaredWriteGrantSetSha256 = "f".Repeat64() } }),
            ("active-process budget", pins with { InvocationPins = pins.InvocationPins with { AppliedActiveProcessLimit = pins.InvocationPins.AppliedActiveProcessLimit + 1 } }),
            ("job memory budget", pins with { InvocationPins = pins.InvocationPins with { AppliedJobMemoryLimitBytes = pins.InvocationPins.AppliedJobMemoryLimitBytes + 1 } })
        };
        foreach ((string label, CSharpHlsWindowsCscGeneratorObservationExpectedPinsV2 mutation) in pinMutations)
            if (Read(attestation, mutation, publicKey, keyId, keySha, now, out _, out _))
                throw new InvalidDataException($"V2 fixture accepted mismatched external {label} pin.");

        byte[] badSignature = (byte[])attestation.Clone();
        badSignature[^4] = badSignature[^4] == (byte)'A' ? (byte)'B' : (byte)'A';
        if (Read(badSignature, pins, publicKey, keyId, keySha, now, out _, out _))
            throw new InvalidDataException("Mutated V2 signature was accepted.");
        RejectEncoding(pins, publicKey, keyId, keySha, now,
            Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(attestation).Replace(
                "windows-csc-generator-observation-attestation/v2", "windows-csc-generator-observation-attestation/v3", StringComparison.Ordinal)),
            "unknown version");
        RejectEncoding(pins, publicKey, keyId, keySha, now,
            Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(attestation).Insert(1, "\"schema\":\"duplicate\",")),
            "duplicate JSON property");
        RejectEncoding(pins, publicKey, keyId, keySha, now,
            Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(attestation).Replace(
                "{\"schema\":", "{\"unreviewed\":true,\"schema\":", StringComparison.Ordinal)),
            "unknown JSON property");
        RejectEncoding(pins, publicKey, keyId, keySha, now,
            attestation.Concat(Encoding.UTF8.GetBytes(" ")).ToArray(), "noncanonical trailing whitespace");
        if (Read(attestation, pins, publicKey, keyId, "0".Repeat64(), now, out _, out _))
            throw new InvalidDataException("V2 fixture accepted a mismatched trusted public-key hash.");
    }

    private static void RunSignedRefusalMutations()
    {
        using ECDsa signer = ECDsa.Create(ECCurve.CreateFromFriendlyName("nistP256"));
        byte[] publicKey = Encoding.UTF8.GetBytes(signer.ExportSubjectPublicKeyInfoPem());
        string publicKeySha = Convert.ToHexStringLower(SHA256.HashData(publicKey));
        string keyId = "test-windows-csc-v2";
        CSharpHlsWindowsCscGeneratorObservationAttestationV2 unsigned = Base();
        CSharpHlsWindowsCscGeneratorObservationExpectedPinsV2 pins = Expected(unsigned);
        DateTimeOffset now = DateTimeOffset.Parse("2026-12-08T08:35:00Z", System.Globalization.CultureInfo.InvariantCulture);

        RejectSigned(unsigned with { CscAnalyzerRowsCoverage = "Incomplete" }, "incomplete Csc crosswalk");
        RejectSigned(unsigned with { EvaluatedProjectAnalyzerCoverage = "Incomplete" }, "incomplete evaluated crosswalk");
        RejectSigned(unsigned with { DependencyClosureStatus = "NotEstablished" }, "incomplete dependency closure");
        RejectSigned(unsigned with { ProfileCleanupSucceeded = false }, "profile cleanup");
        RejectSigned(unsigned with { JobCleanupSucceeded = false }, "job cleanup");
        RejectSigned(unsigned with { AclCleanupSucceeded = false }, "ACL cleanup");
        RejectSigned(unsigned with { GeneratedOutputFileCount = 1 }, "nonempty output set");
        RejectSigned(unsigned with { TimedOut = true }, "timeout");
        RejectSigned(unsigned with { Cancelled = true }, "cancellation");
        RejectSigned(unsigned with { ExitCode = 1 }, "nonzero child exit");
        RejectSigned(unsigned with { IssuedUtc = "2026-12-08T08:00:00.0000000+00:00" }, "stale timestamp");

        void RejectSigned(CSharpHlsWindowsCscGeneratorObservationAttestationV2 mutation, string label)
        {
            byte[] bytes = Sign(mutation, signer);
            if (Read(bytes, pins, publicKey, keyId, publicKeySha, now, out _, out _))
                throw new InvalidDataException($"Signed {label} mutation was accepted.");
        }
    }

    private static CSharpHlsWindowsCscGeneratorObservationExpectedPinsV2 ParseExpectedPins(JsonElement row)
    {
        JsonElement p = row.GetProperty("invocationPins");
        CSharpHlsWindowsCscGeneratorObservationExpectedPinsV1 invocationPins = new CSharpHlsWindowsCscGeneratorObservationExpectedPinsV1(
            p.GetProperty("runId").GetString()!, p.GetProperty("projectNodeId").GetString()!,
            p.GetProperty("projectCaptureSha256").GetString()!, p.GetProperty("cscInputCaptureSha256").GetString()!,
            p.GetProperty("analyzerCrosswalkSha256").GetString()!, p.GetProperty("dependencyClosureSha256").GetString()!,
            p.GetProperty("cscImageSha256").GetString()!, p.GetProperty("launchProbeImageSha256").GetString()!,
            p.GetProperty("cscArgvSha256").GetString()!, p.GetProperty("cscResponseSha256").GetString()!,
            p.GetProperty("launchObservationSha256").GetString()!, p.GetProperty("generatedOutputReceiptSha256").GetString()!,
            p.GetProperty("emptyGeneratedOutputSetSha256").GetString()!, p.GetProperty("isolationReceiptSha256").GetString()!,
            p.GetProperty("declaredReadGrantSetSha256").GetString()!, p.GetProperty("declaredWriteGrantSetSha256").GetString()!,
            p.GetProperty("appliedActiveProcessLimit").GetInt32(), p.GetProperty("appliedJobMemoryLimitBytes").GetInt64());
        return new(invocationPins, row.GetProperty("preObservationRequestSha256").GetString()!,
            row.GetProperty("resolvedOwnedSymbolBindingSha256").GetString()!);
    }

    private static CSharpHlsWindowsCscGeneratorObservationAttestationV2 Base() => new(
        CSharpHlsWindowsCscGeneratorObservationAttestationReaderV2.Schema, "test-windows-csc-v2",
        "fixture-run-002", "capture-root:fixture", "e".Repeat64(), "f".Repeat64(),
        "1".Repeat64(), "2".Repeat64(), "3".Repeat64(), "Complete", "Complete", "Complete",
        "4".Repeat64(), "5".Repeat64(), "6".Repeat64(), "7".Repeat64(), "8".Repeat64(),
        "9".Repeat64(), "a".Repeat64(), CSharpHlsWindowsCscGeneratorObservationAttestationReaderV2.EmptyOutputSetSha256,
        0, 1200, 1201, 134096846000000000, true, 0, false, false, "b".Repeat64(),
        "c".Repeat64(), "d".Repeat64(), 4, 1_610_612_736, true, true, true,
        "2026-12-08T08:30:00.0000000+00:00", "pending");

    private static CSharpHlsWindowsCscGeneratorObservationExpectedPinsV2 Expected(
        CSharpHlsWindowsCscGeneratorObservationAttestationV2 value) => new(
        new CSharpHlsWindowsCscGeneratorObservationExpectedPinsV1(value.RunId, value.ProjectNodeId,
            value.ProjectCaptureSha256, value.CscInputCaptureSha256, value.AnalyzerCrosswalkSha256,
            value.DependencyClosureSha256, value.CscImageSha256, value.LaunchProbeImageSha256,
            value.CscArgvSha256, value.CscResponseSha256, value.LaunchObservationSha256,
            value.GeneratedOutputReceiptSha256, CSharpHlsWindowsCscGeneratorObservationAttestationReaderV2.EmptyOutputSetSha256,
            value.IsolationReceiptSha256, value.DeclaredReadGrantSetSha256, value.DeclaredWriteGrantSetSha256,
            value.AppliedActiveProcessLimit, value.AppliedJobMemoryLimitBytes),
        value.PreObservationRequestSha256, value.ResolvedOwnedSymbolBindingSha256);

    private static bool Read(byte[] bytes, CSharpHlsWindowsCscGeneratorObservationExpectedPinsV2 pins,
        byte[] key, string keyId, string keySha, DateTimeOffset now,
        out CSharpHlsWindowsCscGeneratorObservationResultV2? result, out string error) =>
        CSharpHlsWindowsCscGeneratorObservationAttestationReaderV2.TryReadAndVerify(bytes, pins,
            key, keyId, keySha, now, out result, out error);

    private static byte[] Sign(CSharpHlsWindowsCscGeneratorObservationAttestationV2 value, ECDsa signer)
    {
        byte[] payload = CSharpHlsWindowsCscGeneratorObservationAttestationReaderV2.SerializeSigningPayloadCanonical(value);
        string signature = Convert.ToBase64String(signer.SignData(payload, HashAlgorithmName.SHA256,
            DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
        return CSharpHlsWindowsCscGeneratorObservationAttestationReaderV2.SerializeCanonical(
            value with { SignatureBase64 = signature });
    }

    private static void RejectEncoding(CSharpHlsWindowsCscGeneratorObservationExpectedPinsV2 pins,
        byte[] key, string keyId, string keySha, DateTimeOffset now, byte[] mutation, string label)
    {
        if (Read(mutation, pins, key, keyId, keySha, now, out _, out _))
            throw new InvalidDataException($"Mutated {label} was accepted.");
    }

    private static string Repeat64(this string value) => new(value[0], 64);
}
