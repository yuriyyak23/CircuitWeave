using System.Text.Json;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using CircuitWeave.ToolBridge.External;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{
    // Isolated output is carried into the ordinary publication as a separately identified candidate.
    // It does not satisfy the audited workspace receipt required by the ordinary RTL status contract.
    private async Task<CSharpHlsRtlAttemptV1> DispatchPrototypeRtlAsync(HwValidatedDesign design,
        Dictionary<string, string> options, CSharpHlsToolchainV1 toolchain, string requestPin,
        string sourcePin, string symbolPin, CSharpHlsRequestResultV2 parsed,
        string producerImageSha256, string producerSourceSnapshotSha256)
    {
        bool dispatched = false;
        try
        {
            if (!OperatingSystem.IsLinux())
                throw new InvalidOperationException("Prototype RTL dispatch requires Linux isolation.");
            string runId = options["--prototype-rtl-run-id"];
            string profilePin = options["--prototype-rtl-profile-sha256"].ToLowerInvariant();
            using FileStream stream = File.OpenRead(options["--prototype-rtl-profile"]);
            if (stream.Length is < 1 or > PrototypeLinuxRtlCandidateProfileV2.MaximumProfileBytes)
                throw new InvalidDataException("Invalid isolation profile length.");
            byte[] profileBytes = new byte[(int)stream.Length];
            stream.ReadExactly(profileBytes);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Isolation profile changed.");
            PrototypeLinuxRtlCandidateProfileV2 profile = PrototypeLinuxRtlCandidateProfileV2.Read(profileBytes, profilePin);
            if (toolchain.CirctExecutableSha256 != profile.EmitterSha256 ||
                toolchain.CirctExecutablePath != Path.Combine(profile.ToolchainDirectory, "bin", "firtool"))
                throw new InvalidDataException("Request and isolation profile must pin the same firtool.");
            string directory = Path.Combine(profile.CandidateOutputRoot, "candidate-" +
                Sha(System.Text.Encoding.UTF8.GetBytes(runId + "\n" + requestPin)));
            _token.ThrowIfCancellationRequested();
            dispatched = true;
            CirctIsolatedCandidateDispatchResult emission = await new CirctCliBackend().EmitIsolatedPrototypeCandidateAsync(design, profileBytes,
                profilePin, runId, requestPin, sourcePin, symbolPin, directory, _token).ConfigureAwait(false);
            CSharpHlsRequestV2 request = parsed.Request!;
            string snapshotPin = parsed.SnapshotDigest!;
            byte[] rtl = System.Text.Encoding.UTF8.GetBytes(emission.Rtl.Content);
            if (Sha(rtl) != emission.Receipt.OutputSha256 || emission.Qualification != "CandidateOnly")
                throw new InvalidDataException("Candidate bytes changed before publication.");
            byte[] hwir = new CanonicalHwirSerializer().Serialize(design);
            byte[] evidence = JsonSerializer.SerializeToUtf8Bytes(new
            {
                schema = "circuitweave.isolated-scalar-publication/v1", status = emission.Qualification,
                requestSha256 = requestPin, snapshotSha256 = snapshotPin, captureSha256 = request.CaptureSha256,
                companionSha256 = request.Companion.Sha256, producerImageSha256, producerSourceSnapshotSha256,
                validatorDigest = design.CanonicalDigest, hwirSha256 = Sha(hwir), verification = "NotRun",
                trust = emission.TrustState, receipt = emission.Receipt
            }, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase });
            StudioSupplementArtifact[] supplements = [
                new("isolated-design", StudioArtifactKind.HardwareIr, "isolated.hwir.json", hwir, Sha(hwir)),
                new("isolated-rtl", StudioArtifactKind.SystemVerilog, "isolated.sv", rtl, Sha(rtl)),
                new("isolated-provenance", StudioArtifactKind.CandidateRunProvenance,
                    "isolated-provenance.json", evidence, Sha(evidence))];
            return new("NotRun", "CWHLS2102",
                "Isolated RTL candidate is attached to ordinary publication; audited ordinary RTL receipt is unavailable.",
                IsolationCandidateStatus: "CandidateOnly", IsolationCandidateDirectory: directory,
                IsolationTrust: emission.TrustState, IsolationReceipt: emission.Receipt,
                AdditionalSupplements: supplements);
        }
        catch (OperationCanceledException) when (_token.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            InvalidOperationException or ArgumentException or JsonException or OverflowException or
            System.ComponentModel.Win32Exception or TimeoutException or OperationCanceledException or NotSupportedException)
        {
            _token.ThrowIfCancellationRequested();
            return new(dispatched ? "BackendFailed" : "Refused", "CWHLS2105", BoundMessage(ex.Message));
        }
    }
}
