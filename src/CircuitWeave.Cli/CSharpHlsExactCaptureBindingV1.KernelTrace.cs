using System.Text.Json;

namespace CircuitWeave.Cli;

internal static partial class CSharpHlsExactCaptureBindingV1
{
    private sealed record KernelHeader(Guid AttemptId, string IssuedSha256, string ReservationSha256,
        string AppContainerSid, int ExecutorPid, DateTimeOffset Start, DateTimeOffset End);
    private sealed record KernelProcess(int Pid, int Parent, ulong Key, DateTimeOffset Start,
        DateTimeOffset? End, string? CommandLineSha256);
    private sealed record KernelImage(ulong Key, DateTimeOffset Time, string Path);
    private sealed record KernelIo(ulong Key, DateTimeOffset Time, string Operation, string Path, long Offset, long Requested);
    private sealed record KernelCompletion(KernelIo Request, DateTimeOffset Time, uint Status, ulong Information, string Result);
    private sealed record KernelSample(int ParentPid, long ParentCreated, int ChildPid, long ChildCreated,
        DateTimeOffset SeenUtc, string Image, string ImageSha256, string WorkerSid);
    private sealed record KernelRuntime(string Schema, KernelHeader Header, int DroppedEvents,
        KernelProcess[] Processes, KernelImage[] Images, KernelSample[] Samples);
    private sealed record KernelFiles(string Schema, KernelHeader Header, int DroppedEvents, KernelCompletion[] Files);

    private sealed record KernelReplay(KernelCompletion[] Files, Dictionary<ulong, KernelSample> Samples,
        Dictionary<ulong, KernelProcess> Processes);

    private static KernelReplay ReviewKernelTraces(byte[] fileBytes, byte[] runtimeBytes, Observer observer,
        Interval interval, string attemptId, string appContainerSid, string compilerSha256)
    {
        static InvalidDataException Invalid() => new("HB execution evidence mismatch: kernel trace replay");
        static bool Pin(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);
        static bool Absolute(string? value) => value is { Length: > 0 and <= 32767 } &&
            !value.Any(char.IsControl) && Path.IsPathFullyQualified(value) && Path.GetFullPath(value) == value;
        static T Parse<T>(byte[] bytes) where T : class => JsonSerializer.Deserialize<T>(bytes, ObserverJson) ?? throw Invalid();
        KernelRuntime runtime = Parse<KernelRuntime>(runtimeBytes);
        KernelFiles files = Parse<KernelFiles>(fileBytes);
        KernelHeader header = runtime.Header;
        if (runtime.Schema != "hardwarebridge/windows-etw-runtime/v2" || files.Schema != "hardwarebridge/windows-etw-files/v1" ||
            runtime.DroppedEvents != 0 || files.DroppedEvents != 0 || header != files.Header ||
            !Guid.TryParseExact(attemptId, "D", out Guid attempt) || header.AttemptId != attempt ||
            !Pin(header.IssuedSha256) || !Pin(header.ReservationSha256) || header.AppContainerSid != appContainerSid || header.ExecutorPid <= 0 ||
            header.Start.Offset != TimeSpan.Zero || header.End.Offset != TimeSpan.Zero || header.Start >= header.End ||
            header.Start > interval.ObservationStartedUtc || header.End < interval.ObservationFinishedUtc ||
            runtime.Processes.Length is < 1 or > 512 || runtime.Images.Length == 0 || files.Files.Length == 0 ||
            runtime.Samples.Length is < 1 or > 65 || !Pin(compilerSha256))
            throw Invalid();
        var processes = runtime.Processes.ToDictionary(p => p.Key);
        var byPid = runtime.Processes.ToDictionary(p => p.Pid);
        if (!processes.TryGetValue(observer.EvaluatorProcessKey, out KernelProcess? evaluator) ||
            evaluator.Start >= interval.EvaluationFinishedUtc || evaluator.End <= interval.EvaluationStartedUtc) throw Invalid();
        foreach (KernelProcess process in runtime.Processes)
        {
            if (process.Key == 0 || process.Pid <= 0 || process.End is not { } end || process.Start > end ||
                process.Start < header.Start || end > header.End ||
                process.Parent != header.ExecutorPid && (!byPid.TryGetValue(process.Parent, out KernelProcess? parent) ||
                    parent.Start > process.Start || parent.End < end)) throw Invalid();
        }
        void Lifetime(ulong key, DateTimeOffset time)
        {
            if (!processes.TryGetValue(key, out KernelProcess? process) || time < process.Start || time > process.End) throw Invalid();
        }
        var images = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (KernelImage image in runtime.Images)
        {
            Lifetime(image.Key, image.Time);
            if (!Absolute(image.Path)) throw Invalid();
            if (image.Key == observer.EvaluatorProcessKey && image.Time <= interval.EvaluationFinishedUtc) images.Add(image.Path);
        }
        if (!images.SetEquals(observer.LoadedImages) || images.Count != observer.LoadedImages.Length) throw Invalid();
        var probes = new Dictionary<(long Time, string Operation, string Result, string Path), int>();
        var reads = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (KernelCompletion file in files.Files)
        {
            KernelIo request = file.Request;
            Lifetime(request.Key, request.Time);
            Lifetime(request.Key, file.Time);
            string expectedResult = file.Status == 0 ? "Present" :
                request.Operation == "Open" && file.Status is 0xc0000034 or 0xc000003a ? "Missing" : "Other";
            if (file.Time < request.Time || !Absolute(request.Path) || file.Result != expectedResult ||
                request.Operation is not ("Open" or "Read" or "Enumerate") || request.Offset < 0 || request.Requested < 0 ||
                request.Operation == "Read" && file.Status == 0 && file.Information > (ulong)request.Requested) throw Invalid();
            if (request.Key != observer.EvaluatorProcessKey || file.Time < interval.EvaluationStartedUtc ||
                request.Time > interval.EvaluationFinishedUtc) continue;
            if (request.Time < interval.EvaluationStartedUtc || file.Time > interval.EvaluationFinishedUtc || file.Result == "Other") throw Invalid();
            if (request.Operation == "Read")
            {
                if (file.Information > 0) reads.Add(request.Path);
                continue;
            }
            var identity = (request.Time.UtcTicks, request.Operation, file.Result, request.Path);
            probes[identity] = probes.GetValueOrDefault(identity) + 1;
        }
        foreach (Probe probe in observer.Probes)
        {
            var identity = (probe.TimestampUtc.UtcTicks, probe.Operation, probe.Result, probe.Path);
            if (probe.ProcessKey != observer.EvaluatorProcessKey || probes.GetValueOrDefault(identity) == 0) throw Invalid();
            probes[identity]--;
            if (probe.Operation == "Open" && probe.Result == "Present") images.Add(probe.Path);
        }
        if (probes.Values.Any(n => n != 0) || !reads.IsSubsetOf(images)) throw Invalid();
        var samples = runtime.Samples.ToDictionary(s => s.ChildPid);
        foreach (Launch launch in observer.Nodes)
        {
            if (!processes.TryGetValue(launch.ChildProcessKey, out KernelProcess? child) ||
                !processes.TryGetValue(launch.ParentProcessKey, out KernelProcess? parent) || child.Parent != parent.Pid ||
                !samples.Remove(child.Pid, out KernelSample? sample) || sample.ParentPid != parent.Pid ||
                sample.SeenUtc < child.Start || sample.SeenUtc > child.End || !Absolute(sample.Image) || sample.ImageSha256 != compilerSha256 ||
                sample.ParentCreated > sample.ChildCreated || sample.ChildCreated > sample.SeenUtc.UtcDateTime.ToFileTimeUtc() ||
                !runtime.Images.Any(image => image.Key == child.Key && image.Time <= sample.SeenUtc &&
                    string.Equals(image.Path, sample.Image, StringComparison.OrdinalIgnoreCase))) throw Invalid();
        }
        if (samples.Count != 0) throw Invalid();
        return new(files.Files, runtime.Samples.ToDictionary(s => byPid[s.ChildPid].Key), processes);
    }
}
