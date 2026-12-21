using System.Security.Cryptography;
using System.Text;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.Backend.Circt;

/// <summary>Runs the pinned scheduling pass in a caller-owned, isolated Linux workspace.</summary>
public static class CirctSspRunner
{
    private const string SchedulingLibrarySha256 =
        "8da574733d73dbf553a92e979ea878feb19af8f7ba0cd57fb82ff4cec6028eb8";

    public static async Task<string> ScheduleAsync(string toolDirectory, string workspace, string mlir,
        CancellationToken cancellationToken = default)
    {
        if (!OperatingSystem.IsLinux())
            throw new PlatformNotSupportedException("The pinned CIRCT scheduling distribution requires Linux.");
        if (!Path.IsPathFullyQualified(toolDirectory) || !Path.IsPathFullyQualified(workspace) ||
            mlir is not { Length: > 0 and <= 262144 })
            throw new ArgumentException("Expected absolute tool/workspace paths and bounded SSP input.");
        string executable = Path.Combine(toolDirectory, "bin", "circt-opt");
        string library = Path.Combine(toolDirectory, "lib", "libCIRCTScheduling.so");
        const string pin = CirctScalarCandidateEmitter.QualifiedCirctOptExecutableSha256;
        PinnedProcessToolBridge bridge = new PinnedProcessToolBridge([new("circt-opt", executable, pin)]);
        await using FileStream libraryFile = File.OpenRead(library);
        if (!CryptographicOperations.FixedTimeEquals(await SHA256.HashDataAsync(libraryFile, cancellationToken),
            Convert.FromHexString(SchedulingLibrarySha256)))
            throw new InvalidDataException("CIRCT scheduling library pin mismatch.");

        async Task<string> Invoke(IReadOnlyList<string> arguments)
        {
            ToolInvocationResult result = await bridge.InvokeAsync(new("circt-opt", arguments, workspace,
                TimeSpan.FromMinutes(2), 1_048_576), cancellationToken).ConfigureAwait(false);
            if (!result.Succeeded || result.ToolId != "circt-opt" || result.ExecutableSha256 != pin ||
                result.Audit is null || !string.IsNullOrWhiteSpace(result.StandardError))
                throw new InvalidDataException("Pinned CIRCT scheduling invocation failed or returned incomplete output.");
            return result.StandardOutput;
        }

        string version = await Invoke(["--version"]);
        if (!version.Split('\n').Any(line => line.TrimEnd() == "CIRCT " + CirctScalarCandidateEmitter.QualifiedRelease))
            throw new InvalidDataException("Unexpected circt-opt version.");

        string name = "cw_ssp_" + Guid.NewGuid().ToString("N") + ".mlir";
        string path = Path.Combine(workspace, name);
        bool created = false;
        try
        {
            await using (FileStream stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None,
                4096, FileOptions.Asynchronous))
            {
                created = true;
                await stream.WriteAsync(Encoding.UTF8.GetBytes(mlir), cancellationToken);
            }
            return await Invoke(["--ssp-schedule", "--ssp-roundtrip", name]);
        }
        finally
        {
            if (created) File.Delete(path);
        }
    }
}
