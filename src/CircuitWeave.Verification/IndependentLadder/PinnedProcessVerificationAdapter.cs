using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>
/// A real no-shell subprocess adapter for simulator / independently qualified
/// property checkers. The executable and argv are pinned; results are read from
/// the process stdout, not inferred from exit=0. Output files must be created anew.
/// The caller must qualify the exact tool binary, protocol and target separately.
/// </summary>
public sealed class PinnedProcessVerificationAdapter :
    IIndependentRtlSimulator, IIndependentVerificationTool
{
    private readonly IReadOnlyDictionary<VerificationStage,IReadOnlyList<string>> _outputPaths;
    private readonly TimeSpan _timeout;

    public PinnedProcessVerificationAdapter(
        IReadOnlyDictionary<VerificationStage,IReadOnlyList<string>> outputPaths,
        TimeSpan? timeout = null)
    {
        _outputPaths = outputPaths ?? throw new ArgumentNullException(nameof(outputPaths));
        _timeout = timeout ?? TimeSpan.FromSeconds(60);
        if (_timeout < TimeSpan.FromMilliseconds(100) ||
            _timeout > TimeSpan.FromMinutes(10))
            throw new ArgumentOutOfRangeException(nameof(timeout), "Timeout must be bounded.");
    }

    Task<VerificationToolRun> IIndependentRtlSimulator.RunAsync(VerificationMaterial material,
        string rtlDirectory, CancellationToken ct) =>
        ExecuteAsync(VerificationStage.RtlSimulation, material, rtlDirectory, ct);

    Task<VerificationToolRun> IIndependentVerificationTool.RunAsync(VerificationStage stage,
        VerificationMaterial material, string rtlDirectory, CancellationToken ct) =>
        ExecuteAsync(stage, material, rtlDirectory, ct);

    private async Task<VerificationToolRun> ExecuteAsync(VerificationStage stage,
        VerificationMaterial material, string rtlDirectory, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        VerificationToolPin? pin = stage == VerificationStage.RtlSimulation ? material.SimulatorTool :
            material.StageTools.TryGetValue(stage, out VerificationToolPin? other) ? other : null;
        if (pin is null || pin.Sha256 !=
            ImmutableVerificationEvidence.ReadPinnedFile(pin.ExecutablePath) ||
            pin.ExactCommandLine != ImmutableVerificationEvidence.CanonicalCommand(pin))
            throw new VerificationRefusal("HWV0608", "Executable SHA or canonical argv changed.");
        if (!_outputPaths.TryGetValue(stage, out IReadOnlyList<string>? outputs) ||
            outputs.Count == 0 || outputs.Count > 128 ||
            outputs.Distinct(StringComparer.Ordinal).Count() != outputs.Count)
            throw new VerificationRefusal("HWV0608", "Missing unique output artifact paths.");

        // Removing old output is essential: an old passing file cannot establish a fresh run.
        foreach (string relative in outputs)
        {
            if (material.RtlFiles.Any(x => x.RelativePath == relative))
                throw new VerificationRefusal("HWV0608", "Output cannot overwrite pinned RTL input.");
            string full = ImmutableVerificationEvidence.ResolveConfined(rtlDirectory, relative);
            if (File.Exists(full)) File.Delete(full);
        }

        ProcessStartInfo start = new ProcessStartInfo
        {
            FileName = pin.ExecutablePath,
            WorkingDirectory = Path.GetFullPath(rtlDirectory),
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (string arg in pin.Arguments) start.ArgumentList.Add(arg);

        using Process process = new Process { StartInfo = start };
        if (!process.Start())
            throw new VerificationRefusal("HWV0608", "Pinned tool process did not start.");
        using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(_timeout);
        try
        {
            Task<byte[]> stdout = ReadBoundedAsync(process.StandardOutput.BaseStream, timeout.Token);
            Task<byte[]> stderr = ReadBoundedAsync(process.StandardError.BaseStream, timeout.Token);
            string input = JsonSerializer.Serialize(material.Vectors);
            await process.StandardInput.WriteAsync(input.AsMemory(), timeout.Token)
                .ConfigureAwait(false);
            process.StandardInput.Close();
            await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            byte[] payload = await stdout.ConfigureAwait(false);
            byte[] errors = await stderr.ConfigureAwait(false);
            if (process.ExitCode != 0)
            {
                string errorText = Encoding.UTF8.GetString(errors);
                throw new VerificationRefusal("HWV0608",
                    $"Pinned tool exited {process.ExitCode}: {errorText[..Math.Min(512, errorText.Length)]}");
            }
            VerificationRtlFile[] pinnedArtifacts = outputs.Select(relative =>
            {
                string path = ImmutableVerificationEvidence.ResolveConfined(rtlDirectory, relative);
                return new VerificationRtlFile(relative, ImmutableVerificationEvidence.ReadPinnedFile(path));
            }).ToArray();
            // Must remain identical even if a tool attempted to replace itself during execution.
            if (ImmutableVerificationEvidence.ReadPinnedFile(pin.ExecutablePath) != pin.Sha256)
                throw new VerificationRefusal("HWV0608", "Tool executable changed during run.");
            return new VerificationToolRun(pin.Sha256, pin.Version, pin.ExactCommandLine,
                process.ExitCode, payload, ImmutableVerificationEvidence.Sha256(payload),
                Array.AsReadOnly(pinnedArtifacts));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new VerificationRefusal("HWV0608", "Pinned tool exceeded time budget.");
        }
        finally
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
        }
    }

    private static async Task<byte[]> ReadBoundedAsync(Stream stream, CancellationToken ct)
    {
        using MemoryStream memory = new MemoryStream();
        byte[] buffer = new byte[8192];
        while (true)
        {
            int count = await stream.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false);
            if (count == 0) return memory.ToArray();
            if (memory.Length + count > 16 * 1024 * 1024)
                throw new VerificationRefusal("HWV0608", "Pinned tool output exceeds 16 MiB.");
            memory.Write(buffer, 0, count);
        }
    }
}
