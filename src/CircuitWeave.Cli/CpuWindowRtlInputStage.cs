using System.Runtime.InteropServices;
using System.Security;
using System.Security.Cryptography;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External;
using CircuitWeave.Verification.External.Simulation;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

/// <summary>Stages only the exact retained CPU inputs into private Linux directories.</summary>
internal static class CpuWindowRtlInputStage
{
    private const int MaximumBytes = 8 * 1024 * 1024;

    [DllImport("libc", EntryPoint = "mkdir", SetLastError = true, CharSet = CharSet.Ansi)]
    private static extern int MakeDirectory(string path, uint mode);

    internal static (ExternalSimulationRequest Dedicated, ExternalSimulationRequest Shared) Stage(
        CpuWindowCheckpointSnapshot snapshot, ExternalSimulationRequest dedicated,
        ExternalSimulationRequest shared, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        static void Require(bool condition, string reason)
        {
            if (!condition) throw new VerificationRefusal("FG-CPU-WINDOW-RTL-STAGE", reason);
        }
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

        try
        {
            Require(OperatingSystem.IsLinux(), "CPU RTL input staging requires Linux.");
            Require(snapshot?.Handle?.Pins is not null && dedicated is not null && shared is not null,
                "A retained snapshot and both approved requests are required.");
            var pins = snapshot!.Handle.Pins;
            Require(pins.Dedicated is not null && pins.Shared is not null &&
                pins.Dedicated.Invocation != Guid.Empty && pins.Shared.Invocation != Guid.Empty &&
                pins.Dedicated.Invocation != pins.Shared.Invocation &&
                !snapshot.StepSource.IsDefaultOrEmpty && snapshot.StepSource.Length <= MaximumBytes &&
                snapshot.Dedicated is not null && snapshot.Shared is not null &&
                !snapshot.Dedicated.Rtl.IsDefaultOrEmpty && snapshot.Dedicated.Rtl.Length <= MaximumBytes &&
                !snapshot.Shared.Rtl.IsDefaultOrEmpty && snapshot.Shared.Rtl.Length <= MaximumBytes,
                "Retained CPU source, RTL or invocation bounds are invalid.");

            byte[] source = snapshot.StepSource.ToArray();
            byte[] rtlA = snapshot.Dedicated.Rtl.ToArray();
            byte[] rtlB = snapshot.Shared.Rtl.ToArray();
            string sourceSha = Hash(source);
            string rtlASha = Hash(rtlA), rtlBSha = Hash(rtlB);
            Require(!snapshot.Observations.IsDefaultOrEmpty &&
                snapshot.Observations.All(f => f.SourceSha256 == sourceSha) &&
                snapshot.Dedicated.Plan.Frames.All(f => f.SourceSha256 == sourceSha) &&
                snapshot.Shared.Plan.Frames.All(f => f.SourceSha256 == sourceSha) &&
                ExternalSimulationDigests.IsSha256(pins.Dedicated.RtlSha256) &&
                ExternalSimulationDigests.IsSha256(pins.Shared.RtlSha256) &&
                rtlASha == pins.Dedicated.RtlSha256 && rtlBSha == pins.Shared.RtlSha256 && rtlASha != rtlBSha,
                "Retained RTL bytes differ from the distinct candidate pins.");

            static void CheckDirectory(string path)
            {
                if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path) ||
                    Path.GetFullPath(path) != path || !Directory.Exists(path))
                    throw new VerificationRefusal("FG-CPU-WINDOW-RTL-STAGE", "Approved working directory must be absolute, canonical and present.");
                for (DirectoryInfo? current = new(path); current is not null; current = current.Parent)
                {
                    if ((current.Attributes & FileAttributes.ReparsePoint) != 0 || current.LinkTarget is not null)
                        throw new VerificationRefusal("FG-CPU-WINDOW-RTL-STAGE", "Working directory contains a symbolic link.");
                }
            }

            void CheckRequest(ExternalSimulationRequest request, string rtlSha)
            {
                Require(request.SourcePath == "" && request.RtlPath == "" &&
                    request.SourceSha256 == sourceSha && request.RtlSetDigest == rtlSha,
                    "Requests must carry independent matching source and RTL pins without supplied paths.");
                CheckDirectory(request.WorkingDirectory);
            }
            CheckRequest(dedicated!, rtlASha);
            CheckRequest(shared!, rtlBSha);
            token.ThrowIfCancellationRequested();

            string NewPrivateDirectory(string parent)
            {
                CheckDirectory(parent);
                for (int attempt = 0; attempt < 8; attempt++)
                {
                    token.ThrowIfCancellationRequested();
                    string path = Path.Combine(parent, "cw-cpu-input-" + Guid.NewGuid().ToString("N"));
                    // mkdir is atomic and refuses an existing path, including a symlink.
                    if (MakeDirectory(path, 0x1C0) == 0) // 0700
                    {
                        CheckDirectory(path);
                        return path;
                    }
                    int error = Marshal.GetLastPInvokeError();
                    if (error != 17) throw new IOException("Cannot create private CPU input directory (errno " + error + ").");
                }
                throw new IOException("Cannot allocate a unique private CPU input directory.");
            }

            void WritePinned(string path, byte[] bytes, string sha)
            {
                token.ThrowIfCancellationRequested();
                CheckDirectory(Path.GetDirectoryName(path)!);
                using (var stream = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    stream.Write(bytes);
                    stream.Flush(flushToDisk: true);
                }
                token.ThrowIfCancellationRequested();
                if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                    throw new IOException("Staged CPU input became a symbolic link.");
                using var read = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
                if (read.Length != bytes.Length ||
                    Convert.ToHexStringLower(SHA256.HashData(read)) != sha)
                    throw new IOException("Staged CPU input read-back differs.");
            }

            ExternalSimulationRequest StageOne(ExternalSimulationRequest request, byte[] rtl, string rtlSha)
            {
                string directory = NewPrivateDirectory(request.WorkingDirectory);
                string sourcePath = Path.Combine(directory, "source.cs");
                string rtlPath = Path.Combine(directory, "candidate.sv");
                WritePinned(sourcePath, source, sourceSha);
                WritePinned(rtlPath, rtl, rtlSha);
                return request with { SourcePath = sourcePath, RtlPath = rtlPath };
            }

            var a = StageOne(dedicated!, rtlA, rtlASha);
            var b = StageOne(shared!, rtlB, rtlBSha);
            token.ThrowIfCancellationRequested();
            return (a, b);
        }
        catch (OperationCanceledException) { throw; }
        catch (VerificationRefusal) { throw; }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or
            NotSupportedException or SecurityException or DllNotFoundException or EntryPointNotFoundException)
        { throw new VerificationRefusal("FG-CPU-WINDOW-RTL-STAGE", "CPU RTL input staging refused: " + ex.Message); }
    }
}
