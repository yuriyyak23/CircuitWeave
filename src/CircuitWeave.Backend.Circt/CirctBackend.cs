using CircuitWeave.Backend;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge.External;
using System.Security.Cryptography;

namespace CircuitWeave.Backend.Circt;

/// <summary>CIRCT is a versioned interchangeable backend, never the authority for C# semantics.</summary>
public sealed class CirctMlirLowerer : IHardwareMlirLowerer
{
    /// <summary>Lower a bounded, emission-only observer of one guarded RAM bank.</summary>
    public HardwareMlirModule LowerGuardedRamProbeToMlir(HwValidatedDesign design, HardwareBackendOptions options,
        int bank, int cells, CancellationToken token = default, bool stateProbe = false, bool intentProbe = false)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(options);
        return new ClockedSeqCirctMlirLowerer().LowerGuardedRamProbeToMlir(design, options, bank, cells, token, stateProbe, intentProbe);
    }

    public HardwareMlirModule LowerToMlir(HwValidatedDesign design,
        HardwareBackendOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(options);
        if (design.Design?.Toolchain.HardwareLanguageProfile is
            "hwp-clocked-sync-enable-v1" or HwClockedProfiles.PerRegisterReset or HwClockedProfiles.TransactionFsm or
            HwClockedProfiles.FixedPipeline)
            return new ClockedSeqCirctMlirLowerer().LowerToMlir(design, options, cancellationToken);
        return new ScalarCirctMlirLowerer().LowerToMlir(design, options, cancellationToken);
    }
}

public sealed class CirctCliBackend : IHardwareBackend
{
    public string BackendId => "circt-cli";

    /// <summary>
    /// Dispatch an explicitly requested Prototype RTL emission through the pinned Linux
    /// isolation runner. The return value remains CandidateOnly and is never backend acceptance.
    /// </summary>
    public async Task<CirctIsolatedCandidateDispatchResult> EmitIsolatedPrototypeCandidateAsync(
        HwValidatedDesign design, ReadOnlyMemory<byte> exactProfileBytes, string expectedProfileSha256,
        string runId, string requestSha256, string sourceSha256, string selectedSymbolSha256,
        string candidateOutputDirectory, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        cancellationToken.ThrowIfCancellationRequested();
        if (!IsSha(requestSha256) || !IsSha(sourceSha256) || !IsSha(selectedSymbolSha256) ||
            !IsSha(expectedProfileSha256) || string.IsNullOrWhiteSpace(runId) || runId.Length > 128 ||
            string.IsNullOrWhiteSpace(candidateOutputDirectory))
            throw new InvalidDataException("CWHLS1017: isolation dispatch requires pinned request, source, symbol and profile identities.");

        if (!OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("Prototype isolation requires Linux.");
        if (exactProfileBytes.Length is < 1 or > PrototypeLinuxRtlCandidateProfileV2.MaximumProfileBytes)
            throw new InvalidDataException("Isolation profile exceeds its byte budget.");
        byte[] frozenProfile = exactProfileBytes.ToArray();
        PrototypeLinuxRtlCandidateProfileV2 profile = PrototypeLinuxRtlCandidateProfileV2.Read(frozenProfile, expectedProfileSha256);
        HardwareMlirModule mlir = new ScalarCirctMlirLowerer().LowerToMlir(design,
            new HardwareBackendOptions(BackendId, "", null, new Dictionary<string, string>()), cancellationToken);
        HwModule module = design.Design.Modules.Single();
        if (!string.Equals(module.Origin?.IdentityDigest, selectedSymbolSha256, StringComparison.Ordinal))
            throw new InvalidDataException("CWHLS1017: selected symbol pin differs from admitted HWIR origin.");

        PrototypeLinuxRtlCandidateRequestV2 request = new PrototypeLinuxRtlCandidateRequestV2("Prototype", runId, requestSha256,
            "", sourceSha256, selectedSymbolSha256, System.Text.Encoding.UTF8.GetBytes(mlir.Text),
            candidateOutputDirectory);
        string invocation = PrototypeLinuxRtlCandidateIsolationV2.ComputeInvocationSha256(request);
        request = request with { InvocationSha256 = invocation };
        PrototypeLinuxRtlCandidateReceiptV2 receipt = await new PrototypeLinuxRtlCandidateIsolationV2()
            .EmitAsync(frozenProfile, expectedProfileSha256, request, cancellationToken).ConfigureAwait(false);

        cancellationToken.ThrowIfCancellationRequested();
        string root = Path.GetFullPath(candidateOutputDirectory);
        string rtlPath = Path.Combine(root, "candidate.sv");
        string receiptPath = Path.Combine(root, "toolbridge-candidate-receipt.json");
        byte[] rtl = await ReadExactAsync(rtlPath, receipt.OutputBytes, profile.MaximumOutputBytes, cancellationToken);
        byte[] expectedReceipt = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(receipt,
            new System.Text.Json.JsonSerializerOptions
            {
                WriteIndented = true,
                PropertyNamingPolicy = System.Text.Json.JsonNamingPolicy.CamelCase
            });
        byte[] savedReceipt = await ReadExactAsync(receiptPath, expectedReceipt.Length, 131072, cancellationToken);
        if (receipt.Schema != "circuitweave.linux-rtl-candidate-receipt/v2" ||
            receipt.Qualification != "CandidateOnly" || receipt.RequestedMode != "Prototype" ||
            receipt.EffectiveMode != "Prototype" || receipt.RunId != runId ||
            receipt.RequestSha256 != requestSha256 || receipt.InvocationSha256 != invocation ||
            receipt.SourceSha256 != sourceSha256 || receipt.SelectedSymbolSha256 != selectedSymbolSha256 ||
            receipt.ProfileSha256 != expectedProfileSha256 ||
            receipt.MlirSha256 != mlir.ContentDigest || receipt.MlirBytes != System.Text.Encoding.UTF8.GetByteCount(mlir.Text) ||
            receipt.CgroupCleanup != "PopulatedZeroAndRemoved" || receipt.Isolation != "cgroup-v2+bubblewrap" ||
            receipt.ExitCode != 0 || receipt.OutputFile != "candidate.sv" ||
            receipt.OutputBytes != rtl.LongLength || receipt.OutputSha256 != Sha(rtl) ||
            receipt.EmitterSha256 != profile.EmitterSha256 || receipt.LauncherSha256 != profile.LauncherSha256 ||
            receipt.BubblewrapSha256 != profile.BubblewrapSha256 ||
            receipt.ToolchainPackageArchiveSha256 != profile.PackageArchiveSha256 ||
            !savedReceipt.AsSpan().SequenceEqual(expectedReceipt))
            throw new InvalidDataException("CWHLS1017: isolated RTL receipt or candidate bytes do not match the pinned request.");

        string content = new System.Text.UTF8Encoding(false, true).GetString(rtl);
        return new(new RtlSourceFile(receipt.OutputFile, content, receipt.OutputSha256), receipt,
            "CandidateOnly", "IsolationExecuted/RTLNotVerified");
    }

    private static async Task<byte[]> ReadExactAsync(string path, long expected, long limit, CancellationToken token)
    {
        if (expected < 1 || expected > limit || new FileInfo(path).LinkTarget is not null)
            throw new InvalidDataException("Isolated artifact is outside the profile budget or is a link.");
        await using FileStream stream = File.OpenRead(path);
        if (stream.Length != expected) throw new InvalidDataException("Isolated artifact size differs.");
        byte[] bytes = new byte[checked((int)expected)];
        await stream.ReadExactlyAsync(bytes, token).ConfigureAwait(false);
        if (stream.ReadByte() != -1) throw new InvalidDataException("Isolated artifact grew during capture.");
        return bytes;
    }

    private static bool IsSha(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
    private static string Sha(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));

    // The generic SPI has no run/request/profile pins. Its refusal prevents
    // callers from accidentally treating an unisolated invocation as accepted RTL.
    // Explicit Prototype dispatch is available through EmitIsolatedPrototypeCandidateAsync.
    public Task<HardwareBackendResult> EmitAsync(HwValidatedDesign design,
        HardwareBackendOptions options, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(design);
        ArgumentNullException.ThrowIfNull(options);
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult(new HardwareBackendResult(false, [],
            [new HwDiagnostic("HWC0709", HwDiagnosticSeverity.Error,
                "Generic CIRCT emission lacks run, request, source, symbol and isolation profile pins. " +
                "Use EmitIsolatedPrototypeCandidateAsync for pinned Linux CandidateOnly output. " +
                "Independent RTL evidence is still required for acceptance.")],
            null));
    }
}

/// <summary>Isolated emitter output with explicit candidate-only trust state.</summary>
public sealed record CirctIsolatedCandidateDispatchResult(RtlSourceFile Rtl,
    PrototypeLinuxRtlCandidateReceiptV2 Receipt, string Qualification, string TrustState);

/// <summary>Optional future MLIR.NET adapter, requires qualified CIRCT dialect compatibility.</summary>
public sealed class MlirNetExperimentalBackend : IHardwareBackend
{
    public string BackendId => "mlir-net-experimental";
    public Task<HardwareBackendResult> EmitAsync(HwValidatedDesign design,
        HardwareBackendOptions options, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("No qualified MLIR.NET/CIRCT integration exists.");
}

/// <summary>Optional future CIRCT C API adapter. ABI and ownership must be proven.</summary>
public sealed class CirctNativeExperimentalBackend : IHardwareBackend
{
    public string BackendId => "circt-native-experimental";
    public Task<HardwareBackendResult> EmitAsync(HwValidatedDesign design,
        HardwareBackendOptions options, CancellationToken cancellationToken = default) =>
        throw new NotImplementedException("No qualified CIRCT native binding exists.");
}
