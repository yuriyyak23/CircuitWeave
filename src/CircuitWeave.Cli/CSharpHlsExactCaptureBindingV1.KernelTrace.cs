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
        KernelProcess[] Processes, KernelImage[] Images, KernelSample[] Samples)
    {
        public JsonElement GeneratorEvents { get; init; }
    }
    private sealed record KernelFiles(string Schema, KernelHeader Header, int DroppedEvents, KernelCompletion[] Files);

    private sealed record KernelReplay(KernelCompletion[] Files, Dictionary<ulong, KernelSample> Samples,
        Dictionary<ulong, KernelProcess> Processes, ILookup<ulong, KernelImage> Images,
        Dictionary<int, DateTimeOffset>? WitnessStarts);

    private static void CheckWitnessAccess(KernelReplay kernel, Launch launch, JsonElement start,
        string compiler, Dictionary<string, JsonElement> inventory, CompilerWitnessReader witness,
        int nodeLength)
    {
        string? temp = start.GetProperty("childTempDirectory").GetString();
        if (temp is null || !Path.IsPathFullyQualified(temp) || Path.GetFullPath(temp) != temp ||
            launch.LaunchRunId.Length != 32 || !launch.LaunchRunId.All(char.IsAsciiHexDigitLower) ||
            !string.Equals(Path.GetFileName(compiler), "csc.exe", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("Invalid HC launch scope.");
        string request = Path.Combine(temp, "hc-" + launch.LaunchRunId + ".json");
        var child = kernel.Processes[launch.ChildProcessKey];
        var loaded = kernel.Images[child.Key].Select(i => i.Path).ToHashSet(StringComparer.OrdinalIgnoreCase);
        bool requestRead = false;
        List<KernelCompletion> outputReads = new();
        foreach (var file in kernel.Files)
        {
            if (file.Status != 0) continue;
            var io = file.Request;
            if (io.Key == child.Key && io.Operation == "Open") loaded.Add(io.Path);
            if (io.Operation != "Read" || file.Information == 0) continue;
            if (io.Key == child.Key && string.Equals(io.Path, request, StringComparison.OrdinalIgnoreCase))
            {
                if (kernel.WitnessStarts is { } starts &&
                    (io.Time < kernel.Samples[child.Key].SeenUtc || !starts.TryGetValue(child.Pid, out var first) ||
                     file.Time > first)) throw new InvalidDataException("HC request read outside the pre-start interval.");
                requestRead = true;
            }
            if (io.Key == launch.ParentProcessKey && io.Time >= child.End &&
                string.Equals(io.Path, request + ".unsigned.json", StringComparison.OrdinalIgnoreCase))
                outputReads.Add(file);
        }
        if (!requestRead || outputReads.Count == 0) throw new InvalidDataException("Missing HC request or output read.");
        if (kernel.WitnessStarts is { } timeline)
        {
            if (!CoversFile(outputReads, nodeLength))
                throw new InvalidDataException("Incomplete unsigned HC node read in the observed interval.");
            var witnessStart = timeline[child.Pid];
            var reads = kernel.Files.Where(f => f.Status == 0 && f.Request.Key == child.Key &&
                f.Request.Operation == "Read" && f.Information > 0 && f.Request.Time >= witnessStart)
                .ToLookup(f => f.Request.Path, StringComparer.OrdinalIgnoreCase);
            witness.CheckAnalyzerReads(child.Key, start.GetProperty("workingDirectory").GetString()!,
                (path, length, deadline) => CoversFile(reads[path].Where(f => f.Time <= deadline), length));
        }
        foreach (string name in new[] { "csc.dll", "csc.runtimeconfig.json", "HardwareBridge.CSharpCapture.dll",
                     "Microsoft.CodeAnalysis.dll", "Microsoft.CodeAnalysis.CSharp.dll" })
        {
            string path = Path.Combine(Path.GetDirectoryName(compiler)!, name);
            if (!inventory.TryGetValue(path, out var pin) || pin.GetProperty("byteLength").GetInt64() <= 0 ||
                !loaded.Contains(path)) throw new InvalidDataException("Missing pinned HC companion access: " + name);
        }
    }

    private static bool CoversFile(IEnumerable<KernelCompletion> reads, long length)
    {
        long prefix = 0;
        foreach (var file in reads.OrderBy(f => f.Request.Offset))
        {
            long offset = file.Request.Offset;
            if (offset < 0 || offset > prefix || offset > length || file.Information > (ulong)(length - offset))
                return false;
            prefix = Math.Max(prefix, offset + (long)file.Information);
        }
        return prefix == length;
    }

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
        if (runtime.Schema is not ("hardwarebridge/windows-etw-runtime/v2" or "hardwarebridge/windows-etw-runtime/v3") ||
            (runtime.GeneratorEvents.ValueKind != JsonValueKind.Undefined) != (runtime.Schema == "hardwarebridge/windows-etw-runtime/v3") ||
            runtime.Schema == "hardwarebridge/windows-etw-runtime/v3" && interval.CompilerWitnessSha256 is null ||
            files.Schema != "hardwarebridge/windows-etw-files/v1" ||
            runtime.DroppedEvents != 0 || files.DroppedEvents != 0 || header != files.Header ||
            !Guid.TryParseExact(attemptId, "D", out Guid attempt) || header.AttemptId != attempt ||
            !Pin(header.IssuedSha256) || !Pin(header.ReservationSha256) || header.AppContainerSid != appContainerSid || header.ExecutorPid <= 0 ||
            header.Start.Offset != TimeSpan.Zero || header.End.Offset != TimeSpan.Zero || header.Start >= header.End ||
            header.Start > interval.ObservationStartedUtc || header.End < interval.ObservationFinishedUtc ||
            runtime.Processes.Length is < 1 or > 512 || runtime.Images.Length == 0 || files.Files.Length == 0 ||
            runtime.Samples.Length is < 1 or > 65 || observer.Nodes.Length != runtime.Samples.Length ||
            observer.Probes.Length > 65536 || observer.LoadedImages.Length > 20000 || !Pin(compilerSha256) ||
            runtime.Processes.Any(p => p is null) || runtime.Images.Any(image => image is null) ||
            runtime.Samples.Any(sample => sample is null) || observer.Nodes.Any(node => node is null) ||
            observer.Probes.Any(probe => probe is null))
            throw Invalid();
        var processes = runtime.Processes.ToDictionary(p => p.Key);
        var byPid = runtime.Processes.ToDictionary(p => p.Pid);
        if (!processes.TryGetValue(observer.EvaluatorProcessKey, out KernelProcess? evaluator) ||
            evaluator.Start >= interval.EvaluationFinishedUtc || evaluator.End <= interval.EvaluationStartedUtc) throw Invalid();
        foreach (KernelProcess process in runtime.Processes)
        {
            if (process.Key == 0 || process.Pid <= 0 || process.Pid == header.ExecutorPid ||
                process.End is not { } end || process.Start > end ||
                process.Start < header.Start || end > header.End ||
                process.Parent != header.ExecutorPid && (!byPid.TryGetValue(process.Parent, out KernelProcess? parent) ||
                    parent.Start > process.Start || parent.End < end)) throw Invalid();
            // Equal timestamps alone do not rule out a disconnected cycle.
            KernelProcess ancestor = process;
            for (int depth = 1; ancestor.Parent != header.ExecutorPid; depth++)
            {
                if (depth >= processes.Count || !byPid.TryGetValue(ancestor.Parent, out var next)) throw Invalid();
                ancestor = next;
            }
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
        // files/v1 omits FileObject. Replay the necessary path/process/time
        // condition here. The live collector also checks the kernel object.
        var opens = new Dictionary<ulong, Dictionary<string, DateTimeOffset>>();
        foreach (KernelCompletion file in files.Files)
        {
            if (file is null) throw Invalid();
            if (file.Request.Operation != "Open" || file.Status != 0) continue;
            if (!processes.ContainsKey(file.Request.Key)) throw Invalid();
            if (!opens.TryGetValue(file.Request.Key, out var paths))
                opens.Add(file.Request.Key, paths = new(StringComparer.OrdinalIgnoreCase));
            if (!paths.TryGetValue(file.Request.Path, out var first) || first > file.Time)
                paths[file.Request.Path] = file.Time;
        }
        foreach (KernelCompletion file in files.Files)
        {
            KernelIo request = file.Request;
            Lifetime(request.Key, request.Time);
            Lifetime(request.Key, file.Time);
            if (request.Operation != "Open" && (!opens.TryGetValue(request.Key, out var paths) ||
                !paths.TryGetValue(request.Path, out var opened) || opened > request.Time)) throw Invalid();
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
        var imagesByKey = runtime.Images.ToLookup(image => image.Key);
        var compiler = runtime.Samples[0];
        var compilerKeys = runtime.Images.Where(image =>
            string.Equals(image.Path, compiler.Image, StringComparison.OrdinalIgnoreCase)).Select(image => image.Key).ToHashSet();
        foreach (Launch launch in observer.Nodes)
        {
            if (!processes.TryGetValue(launch.ChildProcessKey, out KernelProcess? child) ||
                !processes.TryGetValue(launch.ParentProcessKey, out KernelProcess? parent) || child.Parent != parent.Pid ||
                !compilerKeys.Remove(child.Key) || parent.Start < interval.ObservationStartedUtc ||
                parent.End > interval.ObservationFinishedUtc ||
                !samples.Remove(child.Pid, out KernelSample? sample) || sample.ParentPid != parent.Pid ||
                !string.Equals(sample.Image, compiler.Image, StringComparison.OrdinalIgnoreCase) ||
                string.IsNullOrWhiteSpace(sample.WorkerSid) || sample.WorkerSid != compiler.WorkerSid ||
                sample.ParentCreated <= 0 || sample.ChildCreated < interval.ObservationStartedUtc.ToFileTime() ||
                sample.SeenUtc < child.Start || sample.SeenUtc > child.End || !Absolute(sample.Image) || sample.ImageSha256 != compilerSha256 ||
                sample.ParentCreated > sample.ChildCreated || sample.ChildCreated > sample.SeenUtc.UtcDateTime.ToFileTimeUtc() ||
                !imagesByKey[child.Key].Any(image => image.Time <= sample.SeenUtc &&
                    string.Equals(image.Path, sample.Image, StringComparison.OrdinalIgnoreCase))) throw Invalid();
        }
        if (samples.Count != 0 || compilerKeys.Count != 0) throw Invalid();
        Dictionary<int, DateTimeOffset>? starts = null;
        if (runtime.GeneratorEvents.ValueKind != JsonValueKind.Undefined)
        {
            if (runtime.GeneratorEvents.GetArrayLength() is < 2 or > 131072) throw Invalid();
            starts = new();
            foreach (var row in runtime.GeneratorEvents.EnumerateArray())
                if (row.GetProperty("sequence").GetInt32() == 0 &&
                    (row.GetProperty("text").GetString() != "start" || starts.Count >= runtime.Samples.Length ||
                     !starts.TryAdd(row.GetProperty("pid").GetInt32(), row.GetProperty("time").GetDateTimeOffset())))
                    throw Invalid();
            foreach (var sample in runtime.Samples)
                if (!starts.TryGetValue(sample.ChildPid, out var first) || first < sample.SeenUtc) throw Invalid();
        }
        return new(files.Files, runtime.Samples.ToDictionary(s => byPid[s.ChildPid].Key), processes, imagesByKey, starts);
    }
}
