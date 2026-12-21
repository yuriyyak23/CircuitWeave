using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Runtime.Versioning;
using System.Runtime.InteropServices;
using CircuitWeave.ToolBridge;

namespace CircuitWeave.ToolBridge.External;

public sealed record PrototypeLinuxRtlCandidateVerificationRequestV1(
    string RequestedMode, string RunId, string RequestSha256, string InvocationSha256,
    string SourceSha256, string SelectedSymbolSha256, byte[] CandidateSystemVerilog,
    string CandidateOutputDirectory);

public sealed record PrototypeLinuxRtlCandidateVerificationReceiptV1(
    string Schema, string Qualification, string RequestedMode, string EffectiveMode,
    string RunId, string RequestSha256, string InvocationSha256, string SourceSha256,
    string SelectedSymbolSha256, string CandidateRtlSha256, long CandidateRtlBytes,
    string TestbenchSha256, long TestbenchBytes, string IcarusSha256, string VvpSha256,
    string IcarusStdoutSha256, string IcarusStderrSha256, string VvpStdoutSha256,
    string VvpStderrSha256, string IcarusStdout, string IcarusStderr, string VvpStdout,
    string VvpStderr, int IcarusExitCode, int VvpExitCode, string CgroupCleanup,
    string Isolation, string ProfileSha256, string Result);

public sealed record PrototypeLinuxRtlCandidateVerifierProfileV1(
    string ProfileSha256, string IcarusPath, string IcarusSha256, string VvpPath, string VvpSha256,
    string BubblewrapPath, string BubblewrapSha256, string LauncherPath, string LauncherSha256,
    string CgroupParent, string CandidateOutputRoot, long CpuQuotaMicros, long CpuPeriodMicros,
    long MemoryBytes, int MaximumProcesses, int WallMilliseconds, long MaximumOutputBytes,
    int MaximumOutputInodes, IReadOnlyList<string> ProvenanceGaps)
{
    public const string Schema = "circuitweave.linux-rtl-candidate-verifier-profile/v1";
    public static PrototypeLinuxRtlCandidateVerifierProfileV1 Read(ReadOnlySpan<byte> bytes, string expectedSha)
    {
        if (bytes.Length is < 1 or > 16_384 || !PrototypeLinuxRtlCandidateVerifierV1.ValidSha(expectedSha) || PrototypeLinuxRtlCandidateVerifierV1.Sha(bytes.ToArray()) != expectedSha) throw PrototypeLinuxRtlCandidateVerifierV1.Refuse("profile exact bytes or external SHA pin invalid");
        using JsonDocument doc = JsonDocument.Parse(bytes.ToArray(), new JsonDocumentOptions { MaxDepth = 8, AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow });
        JsonElement r = doc.RootElement;
        CheckKeys(r,"schema","status","requestedMode","effectiveMode","tools","isolation","budget","candidateOutputRoot","provenanceGaps");
        if (Str(r,"schema") != Schema || Str(r,"status") != "Proposed" || Str(r,"requestedMode") != "Prototype" || Str(r,"effectiveMode") != "Prototype") throw PrototypeLinuxRtlCandidateVerifierV1.Refuse("profile status/mode/schema mismatch");
        JsonElement t = r.GetProperty("tools"); CheckKeys(t,"iverilogPath","iverilogSha256","vvpPath","vvpSha256");
        JsonElement iso = r.GetProperty("isolation"); CheckKeys(iso,"mechanism","bubblewrapPath","bubblewrapSha256","launcherPath","launcherSha256","cgroupParent","network","readOnlyInput","boundedTmpfsOutput");
        if (Str(iso,"mechanism") != "cgroup-v2+bubblewrap" || Str(iso,"bubblewrapPath") != "/usr/bin/bwrap" || Str(iso,"launcherPath") != "/usr/bin/dash" || Str(iso,"network") != "disabled" || !iso.GetProperty("readOnlyInput").GetBoolean() || !iso.GetProperty("boundedTmpfsOutput").GetBoolean()) throw PrototypeLinuxRtlCandidateVerifierV1.Refuse("profile isolation differs from fixed contract");
        JsonElement b = r.GetProperty("budget"); CheckKeys(b,"cpuQuotaMicros","cpuPeriodMicros","memoryBytes","processes","wallMilliseconds","maximumOutputBytes","maximumOutputInodes");
        long cpu=Num(b,"cpuQuotaMicros"), period=Num(b,"cpuPeriodMicros"), mem=Num(b,"memoryBytes"), pids=Num(b,"processes"), wall=Num(b,"wallMilliseconds"), max=Num(b,"maximumOutputBytes"), inodes=Num(b,"maximumOutputInodes");
        if(cpu is <1000 or >100000 || period is <10000 or >1000000 || mem is <16777216 or >2147483648 || pids is <1 or >128 || wall is <1000 or >120000 || max is <1024 or >16777216 || inodes is <1 or >4096) throw PrototypeLinuxRtlCandidateVerifierV1.Refuse("profile resource limits outside bounds");
        string[] gaps = r.GetProperty("provenanceGaps").EnumerateArray().Select(x=>x.GetString() ?? "").ToArray();
        if(gaps.Length is <1 or >16 || gaps.Any(string.IsNullOrWhiteSpace) || gaps.Distinct(StringComparer.Ordinal).Count()!=gaps.Length) throw PrototypeLinuxRtlCandidateVerifierV1.Refuse("explicit unique Prototype provenance gaps required");
        string parent=Str(iso,"cgroupParent"), output=Str(r,"candidateOutputRoot");
        if(!Absolute(parent) || !parent.StartsWith("/sys/fs/cgroup/cw.slice/",StringComparison.Ordinal) || parent.Contains("..",StringComparison.Ordinal) || !Absolute(output)) throw PrototypeLinuxRtlCandidateVerifierV1.Refuse("noncanonical profile paths");
        return new(expectedSha, Str(t,"iverilogPath"), Pin(t,"iverilogSha256"), Str(t,"vvpPath"), Pin(t,"vvpSha256"), Str(iso,"bubblewrapPath"), Pin(iso,"bubblewrapSha256"), Str(iso,"launcherPath"), Pin(iso,"launcherSha256"), parent, output, cpu, period, mem, checked((int)pids), checked((int)wall), max, checked((int)inodes), gaps);
    }
    private static void CheckKeys(JsonElement x, params string[] keys) { if(x.ValueKind!=JsonValueKind.Object || x.EnumerateObject().Select(p=>p.Name).Order(StringComparer.Ordinal).SequenceEqual(keys.Order(StringComparer.Ordinal))==false || x.EnumerateObject().Select(p=>p.Name).Distinct(StringComparer.Ordinal).Count()!=x.EnumerateObject().Count()) throw PrototypeLinuxRtlCandidateVerifierV1.Refuse("profile properties missing, duplicated, or unknown"); }
    private static string Str(JsonElement x,string n)=>x.GetProperty(n).GetString() ?? throw PrototypeLinuxRtlCandidateVerifierV1.Refuse("profile string invalid");
    private static long Num(JsonElement x,string n)=>x.GetProperty(n).GetInt64();
    private static string Pin(JsonElement x,string n)=>PrototypeLinuxRtlCandidateVerifierV1.ValidSha(Str(x,n))?Str(x,n):throw PrototypeLinuxRtlCandidateVerifierV1.Refuse("profile SHA pin malformed");
    private static bool Absolute(string s)=>Path.IsPathFullyQualified(s) && Path.GetFullPath(s)==s && !s.Contains('\0');
}

/// <summary>Prototype-only isolated simulation of one exact candidate.sv. It never maps source declarations or promotes evidence.</summary>
public sealed class PrototypeLinuxRtlCandidateVerifierV1
{
    private const string Mode = "Prototype";
    private const string Schema = "circuitweave.linux-rtl-candidate-verification/v1";
    private const string Bench = "module cw_getlow_tb; logic [15:0] value; wire [7:0] result; integer i; get_low_u16 dut(value,result); initial begin for(i=0;i<65536;i=i+1) begin value=i; #1; if(result !== (i & 255)) $fatal(1,\"mismatch %0d got %0d\",i,result); end $display(\"CW_RTL_PASS vectors=65536\"); $finish; end endmodule\n";
    private const string Launch = "printf '%s\\n' \"$$\" > \"$1/cgroup.procs\"; shift; exec \"$@\"";
    private const int AtFdcwd = -100, AtSymlinkNoFollow = 0x100;
    private const uint BasicStats = 0x7ff;
    private const int FileTypeMask = 0xF000, DirectoryType = 0x4000, GroupOrOtherWrite = 0x12;
    [StructLayout(LayoutKind.Explicit, Size = 256)] private struct StatxInfo { [FieldOffset(20)] public uint UserId; [FieldOffset(28)] public ushort Mode; }
    [DllImport("libc", EntryPoint = "statx", SetLastError = true, CharSet = CharSet.Ansi)] private static extern int Statx(int dirfd, string path, int flags, uint mask, out StatxInfo info);
    [DllImport("libc", EntryPoint = "mount", SetLastError = true, CharSet = CharSet.Ansi)] private static extern int Mount(string? source, string target, string? fs, nuint flags, string? data);
    [DllImport("libc", EntryPoint = "umount2", SetLastError = true, CharSet = CharSet.Ansi)] private static extern int Umount2(string target, int flags);

    [SupportedOSPlatform("linux")]
    public async Task<PrototypeLinuxRtlCandidateVerificationReceiptV1> VerifyAsync(
        ReadOnlyMemory<byte> exactProfileBytes, string expectedProfileSha256,
        string iverilogSha256, string vvpSha256,
        PrototypeLinuxRtlCandidateVerificationRequestV1 request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        byte[] profileBytes = exactProfileBytes.ToArray();
        string profileSha = Sha(profileBytes);
        PrototypeLinuxRtlCandidateVerifierProfileV1 profile;
        try { profile = PrototypeLinuxRtlCandidateVerifierProfileV1.Read(profileBytes, expectedProfileSha256); }
        catch (Exception error) when (error is InvalidDataException or JsonException or ArgumentException) { throw Refuse("exact externally pinned profile refused: " + error.Message); }
        if (!OperatingSystem.IsLinux() || request.RequestedMode != Mode || iverilogSha256 != profile.IcarusSha256 || vvpSha256 != profile.VvpSha256 ||
            request.CandidateSystemVerilog is null || request.CandidateSystemVerilog.Length is < 1 or > 1_048_576 || !ValidRunId(request.RunId) ||
            request.CandidateOutputDirectory is null || Path.GetDirectoryName(request.CandidateOutputDirectory) != profile.CandidateOutputRoot ||
            Directory.Exists(request.CandidateOutputDirectory) || File.Exists(request.CandidateOutputDirectory))
            throw Refuse("unsupported host, mode, pin, bytes, or destination");
        byte[] rtl = request.CandidateSystemVerilog.ToArray();
        byte[] tb = Encoding.UTF8.GetBytes(Bench);
        string calculated = ComputeInvocationSha256(request, rtl, tb);
        if (calculated != request.InvocationSha256 || !ValidSha(request.RequestSha256) || !ValidSha(request.SourceSha256) || !ValidSha(request.SelectedSymbolSha256))
            throw Refuse("invocation or upstream pins differ from exact bytes");
        (ToolInvocationResult? compile, ToolInvocationResult? simulate) = await RunIsolatedAsync(profile, rtl, tb, null, cancellationToken)
            .ConfigureAwait(false);
        string icarusOut = compile.StandardOutput, icarusErr = compile.StandardError;
        string vvpOut = simulate.StandardOutput, vvpErr = simulate.StandardError;
        int icarusExit = compile.ExitCode, vvpExit = simulate.ExitCode;
        PrototypeLinuxRtlCandidateVerificationReceiptV1 receipt = new PrototypeLinuxRtlCandidateVerificationReceiptV1("circuitweave.linux-rtl-candidate-verification-receipt/v1", "CandidateOnly", Mode, Mode, request.RunId, request.RequestSha256, calculated, request.SourceSha256, request.SelectedSymbolSha256, Sha(rtl), rtl.Length, Sha(tb), tb.Length, iverilogSha256, vvpSha256, Sha(Encoding.UTF8.GetBytes(icarusOut)), Sha(Encoding.UTF8.GetBytes(icarusErr)), Sha(Encoding.UTF8.GetBytes(vvpOut)), Sha(Encoding.UTF8.GetBytes(vvpErr)), icarusOut, icarusErr, vvpOut, vvpErr, icarusExit, vvpExit, "PopulatedZeroAndRemoved", "cgroup-v2+bubblewrap", profileSha, "PASS-GETLOW-65536");
        Publish(profile, request.CandidateOutputDirectory, rtl, tb, receipt);
        return receipt;
    }

    // Shared execution only. The public V1 route keeps the original fixed GetLow bench,
    // pass marker and wire receipt. The synthetic harness owns its separate evidence.
    [SupportedOSPlatform("linux")]
    internal static Task<(ToolInvocationResult Compile, ToolInvocationResult Simulate)> RunSyntheticAluAsync(
        ReadOnlyMemory<byte> exactProfile, string profileSha256, ReadOnlyMemory<byte> rtl,
        ReadOnlyMemory<byte> bench, ReadOnlyMemory<byte> vectors, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        PrototypeLinuxRtlCandidateVerifierProfileV1 profile = PrototypeLinuxRtlCandidateVerifierProfileV1.Read(exactProfile.Span, profileSha256);
        if (vectors.Length != 131_072 * 9 || rtl.Length is < 1 or > 1_048_576 || bench.Length is < 1 or > 16_384)
            throw Refuse("synthetic replay input outside bounds");
        return RunIsolatedAsync(profile, rtl.ToArray(), bench.ToArray(), vectors.ToArray(), cancellationToken);
    }

    [SupportedOSPlatform("linux")]
    private static async Task<(ToolInvocationResult Compile, ToolInvocationResult Simulate)> RunIsolatedAsync(
        PrototypeLinuxRtlCandidateVerifierProfileV1 profile, byte[] rtl, byte[] tb, byte[]? vectors,
        CancellationToken cancellationToken)
    {
        VerifyTool(profile.IcarusPath, profile.IcarusSha256);
        VerifyTool(profile.VvpPath, profile.VvpSha256);
        VerifyTool(profile.LauncherPath, profile.LauncherSha256);
        VerifyTool(profile.BubblewrapPath, profile.BubblewrapSha256);
        string host = "/run/cw-rtl-verify-v1";
        RequireTrustedDirectory("/run");
        Directory.CreateDirectory(host);
        RequireTrustedDirectory(host);
        string run = Path.Combine(host, Guid.NewGuid().ToString("N"));
        string input = Path.Combine(run, "input");
        string output = Path.Combine(run, "output");
        string cgroup = Path.Combine(profile.CgroupParent, "verify-" + Guid.NewGuid().ToString("N"));
        bool cgroupCreated = false;
        bool runCreated = false;
        bool outputMounted = false;
        ToolInvocationResult? compile = null;
        ToolInvocationResult? execution = null;
        try
        {
            RequireTrustedDirectory(profile.CgroupParent);
            string controllers = File.ReadAllText(Path.Combine(profile.CgroupParent, "cgroup.controllers"));
            string delegated = File.ReadAllText(Path.Combine(profile.CgroupParent, "cgroup.subtree_control"));
            foreach (string controller in new[] { "cpu", "memory", "pids" })
                if (!controllers.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains(controller, StringComparer.Ordinal) ||
                    !delegated.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Contains(controller, StringComparer.Ordinal))
                    throw Refuse("cgroup parent does not explicitly delegate cpu, memory, and pids");
            Directory.CreateDirectory(run); runCreated = true;
            File.SetUnixFileMode(run, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            Directory.CreateDirectory(input); Directory.CreateDirectory(output);
            File.SetUnixFileMode(input, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.SetUnixFileMode(output, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            File.WriteAllBytes(Path.Combine(input, "candidate.sv"), rtl);
            File.WriteAllBytes(Path.Combine(input, "testbench.sv"), tb);
            File.SetUnixFileMode(Path.Combine(input, "candidate.sv"), UnixFileMode.UserRead);
            File.SetUnixFileMode(Path.Combine(input, "testbench.sv"), UnixFileMode.UserRead);
            if (vectors is not null)
            {
                string vectorFile = Path.Combine(input, "alu-vectors.hex");
                File.WriteAllBytes(vectorFile, vectors);
                File.SetUnixFileMode(vectorFile, UnixFileMode.UserRead);
            }
            if (Mount("tmpfs", output, "tmpfs", 2 | 4 | 8, $"size={profile.MaximumOutputBytes},nr_inodes={profile.MaximumOutputInodes},mode=0700") != 0)
                throw Refuse("bounded output tmpfs mount failed");
            outputMounted = true;
            Directory.CreateDirectory(cgroup); cgroupCreated = true;
            RequireTrustedDirectory(cgroup);
            File.WriteAllText(Path.Combine(cgroup, "cpu.max"), $"{profile.CpuQuotaMicros} {profile.CpuPeriodMicros}");
            File.WriteAllText(Path.Combine(cgroup, "memory.max"), profile.MemoryBytes.ToString(System.Globalization.CultureInfo.InvariantCulture));
            File.WriteAllText(Path.Combine(cgroup, "memory.swap.max"), "0");
            File.WriteAllText(Path.Combine(cgroup, "pids.max"), profile.MaximumProcesses.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (File.ReadAllText(Path.Combine(cgroup, "cpu.max")).Trim() != $"{profile.CpuQuotaMicros} {profile.CpuPeriodMicros}" ||
                File.ReadAllText(Path.Combine(cgroup, "memory.max")).Trim() != profile.MemoryBytes.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
                File.ReadAllText(Path.Combine(cgroup, "memory.swap.max")).Trim() != "0" ||
                File.ReadAllText(Path.Combine(cgroup, "pids.max")).Trim() != profile.MaximumProcesses.ToString(System.Globalization.CultureInfo.InvariantCulture))
                throw Refuse("cgroup limits did not read back exactly");
            PinnedProcessToolBridge bridge = new PinnedProcessToolBridge([new("cw-rtl-verifier-launcher-v1", profile.LauncherPath, profile.LauncherSha256)], new ToolBridgeSecurityOptions { MaxConcurrentProcesses = 1, MaximumTimeout = TimeSpan.FromMilliseconds(profile.WallMilliseconds + 5000), AllowedEnvironmentKeys = ["LANG", "LC_ALL"] });
            List<string> args = new List<string> { "-c", Launch, "--", cgroup, profile.BubblewrapPath,
                "--die-with-parent", "--new-session", "--unshare-all", "--unshare-net", "--clearenv", "--setenv", "HOME", "/tmp", "--setenv", "LANG", "C", "--setenv", "LC_ALL", "C",
                "--ro-bind", "/usr", "/usr", "--symlink", "usr/bin", "/bin", "--symlink", "usr/lib", "/lib", "--symlink", "usr/lib64", "/lib64",
                "--ro-bind", input, "/input", "--bind", output, "/output", "--size", "67108864", "--tmpfs", "/tmp", "--proc", "/proc", "--dev", "/dev", "--chdir", "/output", "--",
                profile.IcarusPath, "-g2012", "-s", vectors is null ? "cw_getlow_tb" : "synthetic_alu_tb", "-o", "/output/sim.vvp", "/input/candidate.sv", "/input/testbench.sv" };
            execution = await bridge.InvokeAsync(new("cw-rtl-verifier-launcher-v1", args, "/", TimeSpan.FromMilliseconds(profile.WallMilliseconds), 8192, new Dictionary<string,string> { ["LANG"]="C", ["LC_ALL"]="C" }), cancellationToken).ConfigureAwait(false);
            compile = execution;
            if (vectors is not null && !execution.Succeeded)
                throw Refuse($"synthetic Icarus failed ({execution.ExitCode}): {execution.StandardError}");
            if (!execution.Succeeded) throw Refuse("Icarus failed or exceeded bounded capture");
            RequireEmptyCgroup(cgroup);
            // Reuse the empty bounded cgroup with a fresh bubblewrap namespace for VVP.
            List<string> vvpArgs = new List<string> { "-c", Launch, "--", cgroup, profile.BubblewrapPath, "--die-with-parent", "--new-session", "--unshare-all", "--unshare-net", "--clearenv", "--setenv", "HOME", "/tmp", "--setenv", "LANG", "C", "--setenv", "LC_ALL", "C", "--ro-bind", "/usr", "/usr", "--symlink", "usr/bin", "/bin", "--symlink", "usr/lib", "/lib", "--symlink", "usr/lib64", "/lib64", "--ro-bind", input, "/input", "--bind", output, "/output", "--size", "67108864", "--tmpfs", "/tmp", "--proc", "/proc", "--dev", "/dev", "--chdir", vectors is null ? "/output" : "/input", "--", profile.VvpPath, "-n", "/output/sim.vvp" };
            execution = await bridge.InvokeAsync(new("cw-rtl-verifier-launcher-v1", vvpArgs, "/", TimeSpan.FromMilliseconds(profile.WallMilliseconds), 8192, new Dictionary<string,string> { ["LANG"]="C", ["LC_ALL"]="C" }), cancellationToken).ConfigureAwait(false);
            RequireEmptyCgroup(cgroup);
            if (vectors is null && (!execution.Succeeded || !execution.StandardOutput.Contains("CW_RTL_PASS vectors=65536", StringComparison.Ordinal))) throw Refuse("RTL simulation failed the exact 65,536-vector oracle");
            if (execution.OutputTruncated) throw Refuse("simulation exceeded bounded capture");
        }
        finally
        {
            List<Exception> cleanupErrors = new List<Exception>();
            if (cgroupCreated)
            {
                try
                {
                    string kill = Path.Combine(cgroup, "cgroup.kill"); if (File.Exists(kill)) File.WriteAllText(kill, "1");
                    for (int i=0; i<200 && !IsCgroupEmpty(cgroup); i++) await Task.Delay(25).ConfigureAwait(false);
                    if (!IsCgroupEmpty(cgroup)) throw Refuse("cgroup failed to become empty");
                    Directory.Delete(cgroup);
                }
                catch (Exception error) { cleanupErrors.Add(error); }
            }
            if (outputMounted && Umount2(output, 2) != 0) cleanupErrors.Add(Refuse("bounded output tmpfs unmount failed"));
            try { if (runCreated && Directory.Exists(run)) Directory.Delete(run, true); }
            catch (Exception error) { cleanupErrors.Add(error); }
            if (cleanupErrors.Count != 0) throw new AggregateException("RTL verification cleanup failed; no receipt or publication is permitted", cleanupErrors);
        }
        if (compile is null || execution is null || cancellationToken.IsCancellationRequested) throw Refuse("verification cancelled or cleanup incomplete");
        return (compile, execution);
    }

    public static string ComputeInvocationSha256(PrototypeLinuxRtlCandidateVerificationRequestV1 request, byte[] rtl, byte[] testbench)
    {
        var value = new { schema = Schema, mode = request.RequestedMode, runId = request.RunId, requestSha256 = request.RequestSha256, sourceSha256 = request.SourceSha256, selectedSymbolSha256 = request.SelectedSymbolSha256, rtlSha256 = Sha(rtl), rtlBytes = rtl.Length, testbenchSha256 = Sha(testbench), testbenchBytes = testbench.Length, output = request.CandidateOutputDirectory };
        return Sha(Encoding.UTF8.GetBytes("circuitweave.rtl-candidate-verifier-invocation/v1\n" + JsonSerializer.Serialize(value)));
    }
    public static string ComputeInvocationSha256(PrototypeLinuxRtlCandidateVerificationRequestV1 request) =>
        ComputeInvocationSha256(request, request.CandidateSystemVerilog, Encoding.UTF8.GetBytes(Bench));
    private static void VerifyTool(string path,string pin) { LinuxTrustedExecutablePolicy.RequireTrustedExecutable(path); using FileStream f =File.OpenRead(path); if(Convert.ToHexStringLower(SHA256.HashData(f))!=pin) throw Refuse("tool hash mismatch"); }
    private static bool IsCgroupEmpty(string path) => File.Exists(Path.Combine(path,"cgroup.events")) && File.ReadAllLines(Path.Combine(path,"cgroup.events")).Any(x=>x.Trim()=="populated 0");
    private static void RequireEmptyCgroup(string path) { if (!IsCgroupEmpty(path)) throw Refuse("tool left a process in its cgroup"); }
    private static void Publish(PrototypeLinuxRtlCandidateVerifierProfileV1 p,string target,byte[] rtl,byte[] tb,object receipt) { RequireTrustedDirectory(p.CandidateOutputRoot); if (Path.GetDirectoryName(target) != p.CandidateOutputRoot || Directory.Exists(target) || File.Exists(target)) throw Refuse("refusing to overwrite or escape candidate output root"); string stage=Path.Combine(p.CandidateOutputRoot,".verify-"+Guid.NewGuid().ToString("N")); Directory.CreateDirectory(stage); try { File.WriteAllBytes(Path.Combine(stage,"candidate.sv"),rtl); File.WriteAllBytes(Path.Combine(stage,"testbench.sv"),tb); File.WriteAllBytes(Path.Combine(stage,"verification-receipt.json"),JsonSerializer.SerializeToUtf8Bytes(receipt,new JsonSerializerOptions{WriteIndented=true,PropertyNamingPolicy=JsonNamingPolicy.CamelCase})); if(Directory.Exists(target)||File.Exists(target)) throw Refuse("target appeared before atomic move"); Directory.Move(stage,target); } catch { if(Directory.Exists(stage)) Directory.Delete(stage,true); throw; } }
    private static void RequireTrustedDirectory(string path)
    {
        if (!Path.IsPathFullyQualified(path) || Path.GetFullPath(path) != path || !Directory.Exists(path)) throw Refuse("trusted directory missing or noncanonical");
        string current = "/";
        foreach (string part in path.Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Join(current, part);
            if (Statx(AtFdcwd, current, AtSymlinkNoFollow, BasicStats, out StatxInfo stat) != 0 ||
                (stat.Mode & FileTypeMask) != DirectoryType || stat.UserId != 0 || (stat.Mode & GroupOrOtherWrite) != 0)
                throw Refuse("trusted directory chain must be root-owned, non-symlink, and not group/other writable");
        }
    }
    internal static string Sha(byte[] b)=>Convert.ToHexStringLower(SHA256.HashData(b));
    internal static bool ValidSha(string? s)=>s is {Length:64} && s.All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static bool ValidRunId(string? s)=>s is {Length:>0 and <=128} && s.All(c=>char.IsAsciiLetterOrDigit(c)||c is '-' or '_' or '.');
    internal static InvalidOperationException Refuse(string why)=>new("CW-RTL-CANDIDATE-VERIFY-V1: "+why);
}
