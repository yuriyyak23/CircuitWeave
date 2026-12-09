using System.Diagnostics;
using System.Diagnostics.Tracing;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.CscAssemblyLoadStartupHookV1;

internal static class Observer
{
    private const int MaximumAssemblyCount = 4096;
    private const int MaximumBinderEventCount = 8192;
    private const int MaximumOutputBytes = 4 * 1024 * 1024;
    private const int MaximumImageBytesToHash = 64 * 1024 * 1024;
    private const int MaximumLocationLength = 4096;
    private static readonly object Gate = new();
    private static readonly HashSet<Assembly> Seen = new(ReferenceEqualityComparer.Instance);
    private static readonly List<AssemblyRow> Rows = [];
    private static readonly List<BinderEventRow> BinderEvents = [];
    private static string? _outputPath;
    private static BinderEventListener? _binderEventListener;
    private static int _started;
    private static bool _truncated;
    private static bool _binderEventsTruncated;

    public static void TryStart()
    {
        if (Interlocked.Exchange(ref _started, 1) != 0 || !IsCscProcess()) return;
        string? configuredPath = Environment.GetEnvironmentVariable("CW_CSC_LOAD_OBSERVATION_PATH");
        if (string.IsNullOrWhiteSpace(configuredPath)) return;

        try
        {
            if (!Path.IsPathFullyQualified(configuredPath)) return;
            string fullPath = Path.GetFullPath(configuredPath);
            if (!string.Equals(fullPath, configuredPath, StringComparison.OrdinalIgnoreCase)) return;
            string? parent = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent) || File.Exists(fullPath)) return;
            _outputPath = fullPath;
            AppDomain.CurrentDomain.AssemblyLoad += OnAssemblyLoad;
            _binderEventListener = new BinderEventListener();
            foreach (Assembly assembly in AppDomain.CurrentDomain.GetAssemblies()) Observe(assembly);
            AppDomain.CurrentDomain.ProcessExit += OnProcessExit;
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            _outputPath = null;
        }
    }

    private static bool IsCscProcess()
    {
        string processPath = Environment.ProcessPath ?? string.Empty;
        string commandLine = Environment.CommandLine;
        if (Path.GetFileName(processPath).Equals("csc.exe", StringComparison.OrdinalIgnoreCase) ||
            Path.GetFileName(processPath).Equals("csc", StringComparison.OrdinalIgnoreCase))
            return true;

        // The SDK's apphost and `dotnet exec csc.dll` both name the compiler image.
        // Require a path/token boundary so an arbitrary source argument named `mycsc.dll`
        // cannot activate the observer.
        return commandLine.Contains("\\csc.dll", StringComparison.OrdinalIgnoreCase) ||
               commandLine.Contains("/csc.dll", StringComparison.OrdinalIgnoreCase) ||
               commandLine.Contains("\\csc.exe", StringComparison.OrdinalIgnoreCase) ||
               commandLine.Contains("/csc.exe", StringComparison.OrdinalIgnoreCase);
    }

    private static void OnAssemblyLoad(object? sender, AssemblyLoadEventArgs args) => Observe(args.LoadedAssembly);

    private static void Observe(Assembly assembly)
    {
        lock (Gate)
        {
            if (_outputPath is null || !Seen.Add(assembly)) return;
            if (Rows.Count >= MaximumAssemblyCount)
            {
                _truncated = true;
                return;
            }
            Rows.Add(Capture(assembly));
        }
    }

    private static AssemblyRow Capture(Assembly assembly)
    {
        string? identity;
        try { identity = assembly.GetName().FullName; }
        catch (Exception ex) when (IsExpected(ex)) { identity = null; }

        string? location;
        try { location = assembly.IsDynamic ? null : assembly.Location; }
        catch (Exception ex) when (IsExpected(ex)) { location = null; }

        AssemblyLoadContext? loadContext = AssemblyLoadContext.GetLoadContext(assembly);
        string? loadContextName = loadContext?.Name;
        if (location is null || location.Length > MaximumLocationLength)
            return new(identity, location is { Length: > MaximumLocationLength } ? null : location,
                null, null, "Unavailable", loadContextName);

        try
        {
            var info = new FileInfo(location);
            if (!info.Exists || info.Length < 0 || info.Length > MaximumImageBytesToHash)
                return new(identity, location, info.Exists ? info.Length : null, null,
                    info.Exists ? "ImageTooLarge" : "PathMissing", loadContextName);

            long lengthBeforeRead = info.Length;
            using var stream = new FileStream(location, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete, 81_920, FileOptions.SequentialScan);
            using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            byte[] buffer = new byte[81_920];
            long total = 0;
            while (true)
            {
                int read = stream.Read(buffer, 0, buffer.Length);
                if (read == 0) break;
                total += read;
                if (total > MaximumImageBytesToHash)
                    return new(identity, location, total, null, "ImageTooLarge", loadContextName);
                hash.AppendData(buffer, 0, read);
            }
            stream.Dispose();
            long lengthAfterRead = new FileInfo(location).Length;
            if (lengthBeforeRead != total || lengthAfterRead != total)
                return new(identity, location, total, null, "FileChangedDuringRead", loadContextName);
            return new(identity, location, total,
                Convert.ToHexStringLower(hash.GetHashAndReset()), "FileBytesHashed", loadContextName);
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            return new(identity, location, null, null, "ReadFailed", loadContextName);
        }
    }

    private static void OnProcessExit(object? sender, EventArgs args)
    {
        string? outputPath = _outputPath;
        if (outputPath is null) return;

        try
        {
            AssemblyRow[] rows;
            bool truncated;
            BinderEventRow[] binderEvents;
            bool binderEventsTruncated;
            lock (Gate)
            {
                rows = Rows.OrderBy(row => row.Identity, StringComparer.Ordinal)
                    .ThenBy(row => row.Location, StringComparer.Ordinal).ToArray();
                truncated = _truncated;
                binderEvents = BinderEvents.ToArray();
                binderEventsTruncated = _binderEventsTruncated;
            }

            var document = new ObservationDocument(
                "circuitweave.csc-managed-assembly-load-observation/v3",
                "DiagnosticOnly",
                "FileBytesHashed identifies bytes read from Assembly.Location during the load observer; it does not attest bytes mapped by the CLR.",
                new TerminalRecord("ProcessExit", DateTimeOffset.UtcNow, Environment.ExitCode),
                Environment.ProcessId,
                Environment.ProcessPath,
                Environment.CommandLine,
                rows.Length,
                MaximumAssemblyCount,
                truncated,
                rows,
                binderEvents,
                binderEventsTruncated);
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(document, JsonOptions);
            if (bytes.Length is < 1 or > MaximumOutputBytes) return;
            WriteNewAtomic(outputPath, bytes);
        }
        catch (Exception ex) when (IsExpected(ex))
        {
            // A missing observation is safer than replacing an existing file or emitting
            // a partial JSON document when the diagnostic path or bounds are invalid.
        }
    }

    private static void WriteNewAtomic(string outputPath, byte[] bytes)
    {
        if (File.Exists(outputPath)) return;
        string temporaryPath = outputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                       FileShare.None, 4096, FileOptions.WriteThrough))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }
            File.Move(temporaryPath, outputPath, overwrite: false);
        }
        finally
        {
            try { if (File.Exists(temporaryPath)) File.Delete(temporaryPath); }
            catch (Exception ex) when (IsExpected(ex)) { }
        }
    }

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false,
        MaxDepth = 8
    };

    private static bool IsExpected(Exception ex) => ex is IOException or UnauthorizedAccessException or
        ArgumentException or NotSupportedException or System.Security.SecurityException;

    private sealed record ObservationDocument(string Schema, string Qualification, string HashScope,
        TerminalRecord Terminal,
        int ProcessId, string? ProcessPath, string CommandLine, int AssemblyCount, int MaximumAssemblyCount,
        bool Truncated, IReadOnlyList<AssemblyRow> Assemblies,
        IReadOnlyList<BinderEventRow> BinderEvents, bool BinderEventsTruncated);

    private sealed record TerminalRecord(string Event, DateTimeOffset ObservedAtUtc,
        int EnvironmentExitCodeAtEvent);

    private sealed record AssemblyRow(string? Identity, string? Location, long? FileByteLength,
        string? FileSha256, string FileCaptureStatus, string? LoadContextName);

    private sealed record BinderEventRow(int EventId, string? EventName,
        IReadOnlyList<string?> PayloadNames, IReadOnlyList<string?> PayloadValues,
        string? ActivityId, string? RelatedActivityId);

    private sealed class BinderEventListener : EventListener
    {
        protected override void OnEventSourceCreated(EventSource eventSource)
        {
            if (eventSource.Name == "Microsoft-Windows-DotNETRuntime")
            {
                try { EnableEvents(eventSource, EventLevel.Informational, (EventKeywords)0x4); }
                catch (Exception ex) when (IsExpected(ex) || ex is ArgumentOutOfRangeException) { }
            }
        }

        protected override void OnEventWritten(EventWrittenEventArgs eventData)
        {
            // Binder 290/291/292 report request, result and resolution-stage data. Keep
            // the runtime's raw ordered fields; do not infer a pairing across events.
            if (eventData.EventId is not (290 or 291 or 292)) return;
            lock (Gate)
            {
                if (_outputPath is null) return;
                if (BinderEvents.Count >= MaximumBinderEventCount)
                {
                    _binderEventsTruncated = true;
                    return;
                }

                string?[] names = eventData.PayloadNames?.Select(static value => (string?)value).ToArray() ?? [];
                string?[] values = eventData.Payload?.Select(static value =>
                    value is null ? null : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture))
                    .ToArray() ?? [];
                BinderEvents.Add(new(eventData.EventId, eventData.EventName, names, values,
                    FormatActivityId(eventData.ActivityId), FormatActivityId(eventData.RelatedActivityId)));
            }
        }
    }

    private static string? FormatActivityId(Guid activityId) => activityId == Guid.Empty
        ? null
        : activityId.ToString("D").ToLowerInvariant();
}
