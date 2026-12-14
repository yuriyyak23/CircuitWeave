using System.Text.Json;
using CircuitWeave.Backend.Circt;
using CircuitWeave.HWIR;
using CircuitWeave.ToolBridge.External;

namespace CircuitWeave.Cli;

internal static partial class CSharpHlsProduceCommand
{
    // Prototype writes only to the profile's dedicated output root. Its receipt is not
    // interchangeable with a scalar production workspace receipt or an accepted backend result.
    private static int DispatchPrototypeRtl(HwValidatedDesign design, Dictionary<string, string> options,
        CSharpHlsToolchainV1 toolchain, string requestPin, string sourcePin, string symbolPin, string snapshotPin)
    {
        try
        {
            if (!OperatingSystem.IsLinux())
                throw new InvalidOperationException("Prototype RTL dispatch requires Linux isolation.");
            string runId = options["--prototype-rtl-run-id"];
            string profilePin = options["--prototype-rtl-profile-sha256"].ToLowerInvariant();
            using var stream = File.OpenRead(options["--prototype-rtl-profile"]);
            if (stream.Length is < 1 or > PrototypeLinuxRtlCandidateProfileV2.MaximumProfileBytes)
                throw new InvalidDataException("Invalid isolation profile length.");
            byte[] bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Isolation profile changed.");
            var profile = PrototypeLinuxRtlCandidateProfileV2.Read(bytes, profilePin);
            if (toolchain.CirctExecutableSha256 != profile.EmitterSha256 ||
                toolchain.CirctExecutablePath != Path.Combine(profile.ToolchainDirectory, "bin", "firtool"))
                throw new InvalidDataException("Request and isolation profile must pin the same firtool.");
            string directory = Path.Combine(profile.CandidateOutputRoot, "candidate-" +
                Sha(System.Text.Encoding.UTF8.GetBytes(runId + "\n" + requestPin)));
            var emission = new CirctCliBackend().EmitIsolatedPrototypeCandidateAsync(design, bytes,
                profilePin, runId, requestPin, sourcePin, symbolPin, directory).GetAwaiter().GetResult();
            Console.WriteLine(JsonSerializer.Serialize(new { status = emission.Qualification,
                code = "CWHLS0000", snapshotDigest = snapshotPin, validatorDigest = design.CanonicalDigest,
                candidateOutputDirectory = directory, rtlEmitted = true, independentlyVerified = false,
                trust = emission.TrustState, receipt = emission.Receipt },
                new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
            return 0;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            InvalidOperationException or ArgumentException or JsonException or OverflowException or
            System.ComponentModel.Win32Exception or TimeoutException or OperationCanceledException or NotSupportedException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", code = "CWHLS2105",
                message = BoundMessage(ex.Message) }));
            return 2;
        }
    }
}
