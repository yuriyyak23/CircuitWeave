using CircuitWeave.Orchestration;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Verification.Scheduling;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
{

    private sealed record RetainedSchedule(string Schema, string RequestSha256,
        string ModuleName, string ClockPort, string ResetPort, string EnablePort, string OutputResetBits,
        long PeriodPicoseconds, ScheduleOperationTimingBinding[] Timing,
        ScheduleResourceCapacity[] Resources, ScheduleCertificate? Certificate = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        ScheduledOutput[]? AdditionalResults = null,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        bool DedicatedForwarding = false);
    private static RetainedSchedule? ReadSchedule(Dictionary<string, string> options, string requestSha256,
        out StudioSupplementArtifact? artifact, bool clockedInterfaceOnly = false, byte[]? ownedSchedule = null)
    {
        artifact = null;
        bool supplied = options.TryGetValue("--schedule", out string? path);
        bool automatic = options.ContainsKey("--schedule-circt") || options.ContainsKey("--resume-schedule");
        if (automatic && !supplied)
            throw new InvalidDataException("Automatic scheduling requires pinned constraints.");
        if (!options.TryGetValue("--schedule-sha256", out string? pin) && !supplied && ownedSchedule is null) return null;
        if (!Digest(pin) || supplied == (ownedSchedule is not null))
            throw new InvalidDataException("Expected exactly one pinned schedule source.");
        byte[] bytes;
        if (ownedSchedule is not null)
        {
            if (ownedSchedule.Length is < 1 or > 1024 * 1024)
                throw new InvalidDataException("Retained schedule exceeds the wire budget.");
            bytes = ownedSchedule;
        }
        else
        {
            if (path is null || !Path.IsPathFullyQualified(path))
                throw new InvalidDataException("Expected an absolute schedule path.");
            using FileStream stream = File.OpenRead(path);
            if (stream.Length is < 1 or > 1024 * 1024)
                throw new InvalidDataException("Retained schedule exceeds the wire budget.");
            bytes = new byte[(int)stream.Length];
            stream.ReadExactly(bytes);
            if (stream.ReadByte() != -1) throw new InvalidDataException("Schedule changed while reading.");
        }
        string hash = Sha(bytes);
        if (!StringComparer.OrdinalIgnoreCase.Equals(hash, pin))
            throw new InvalidDataException("Retained schedule pin mismatch.");
        RetainedSchedule? schedule = JsonSerializer.Deserialize<RetainedSchedule>(bytes, new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, MaxDepth = 12,
            AllowDuplicateProperties = false, RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
        });
        static bool Name(string? value) => value is { Length: > 0 and <= 128 } &&
            (char.IsAsciiLetter(value[0]) || value[0] == '_') &&
            value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        // Projection and architecture inspection may use constraints before a solver
        // exists. A retained certificate still takes the strict legacy admission path.
        bool constraintsOnly = schedule?.Schema == "circuitweave.schedule-constraints/v1" &&
            (options.ContainsKey("--resume-stage") || options.ContainsKey("--resume-compatible") || options.GetValueOrDefault("--stop-after") is "bir" or "architecture");
        bool interfaceOnly = clockedInterfaceOnly && schedule?.Schema == "circuitweave.schedule-constraints/v1";
        if (schedule is null || schedule.Schema != (automatic || constraintsOnly || interfaceOnly ? "circuitweave.schedule-constraints/v1" :
                "circuitweave.retained-schedule/v1") ||
            schedule.RequestSha256 != requestSha256 || (interfaceOnly ? schedule.PeriodPicoseconds != 0 : schedule.PeriodPicoseconds <= 0) ||
            !Name(schedule.ModuleName) || !Name(schedule.ClockPort) || !Name(schedule.ResetPort) ||
            !Name(schedule.EnablePort) || schedule.OutputResetBits is not { Length: > 0 and <= 64 } ||
            schedule.OutputResetBits.Any(c => c is not ('0' or '1')) ||
            schedule.AdditionalResults is { } extra && (extra.Length is < 1 or > 15 ||
                extra.Any(r => r is null || string.IsNullOrWhiteSpace(r.RootId) || !Name(r.OutputPort) ||
                    r.ResetBits is not { Length: > 0 and <= 64 } || r.ResetBits.Any(b => b is not ('0' or '1')))) ||
            (interfaceOnly ? schedule.AdditionalResults is not null || schedule.DedicatedForwarding ||
                    schedule.Timing is not { Length: 0 } || schedule.Resources is not { Length: 0 }
                : schedule.Timing is not { Length: >= 1 and <= 128 } || schedule.Timing.Any(x => x is null) ||
                    schedule.Resources is not { Length: >= 1 and <= 32 } || schedule.Resources.Any(x => x is null)) ||
            (automatic || constraintsOnly || interfaceOnly ? schedule.Certificate is not null :
                schedule.Certificate is null || schedule.Certificate.Assignments.IsDefaultOrEmpty ||
                schedule.Certificate.Assignments.Length > 128 || schedule.Certificate.Assignments.Any(x => x is null)))
            throw new InvalidDataException("Invalid retained schedule or request pin.");
        string role = interfaceOnly ? "clocked-interface-constraints" : automatic || constraintsOnly ? "schedule-constraints" : "retained-schedule";
        artifact = new(role, StudioArtifactKind.CandidateRunProvenance, role + ".json", bytes, hash);
        return schedule;
    }
}
