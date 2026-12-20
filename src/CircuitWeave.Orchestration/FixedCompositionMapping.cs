using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Orchestration;

internal sealed record FixedSourceOrigin(string FileId, int SpanStart, int SpanLength, string SourceSha256);

internal sealed record FixedCompositionMappingRow(string InstancePathId, string LogicalNodeId,
    FixedSourceOrigin SourceOrigin, string PhysicalResourceId, string? PortId, string BackingId,
    string? MemoryVersionId, string SelectionId, string TimingUnit, int StartCycle,
    int LatencyCycles, int OccupancyCycles, int IssueIntervalCycles);

/// <summary>Opt-in scalar projection. No hierarchy or memory channel is inferred from scalar roots.</summary>
internal static class FixedCompositionMapping
{
    internal static byte[] Encode(FixedBindingReport report, string request, string snapshot, string bir)
    {
        static bool Digest(string? value) => value is { Length: 64 } &&
            value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
        if (!Digest(request) || !Digest(snapshot) || !Digest(bir) || report.AdmittedBirSha256 != bir ||
            report.Certificate is not { } certificate || report.Roots.IsDefaultOrEmpty || report.Roots.Length > 16)
            throw new InvalidDataException("Missing or inconsistent admitted composition pins.");
        if (certificate.Assignments.IsDefault || report.Operations.IsDefault ||
            certificate.ProblemDigest != report.ProblemDigest || certificate.Assignments.Length != report.Operations.Length)
            throw new InvalidDataException("Incomplete admitted certificate assignment.");
        var assignments = certificate.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
        var operations = report.Operations.ToDictionary(op => op.OperationId, StringComparer.Ordinal);
        foreach (var op in operations.Values)
        {
            if (!assignments.TryGetValue(op.OperationId, out var assignment) || op.Issue != assignment ||
                !op.Unit.Feasible || assignment.ResourceId != op.Unit.ResourceId ||
                assignment.ResourceInstance != op.Unit.Instance || assignment.StartCycle < 0 ||
                op.ReadyCycle != op.Unit.ReadyCycle(assignment.StartCycle))
                throw new InvalidDataException("Physical operation does not match the exact certificate assignment.");
        }
        var rows = new List<FixedCompositionMappingRow>();
        var paths = new HashSet<string>(StringComparer.Ordinal);
        var mappedOperations = new HashSet<string>(StringComparer.Ordinal);
        foreach (var root in report.Roots)
        {
            string path = root.Interface.RootId;
            if (string.IsNullOrWhiteSpace(path) || !paths.Add(path) || root.Operations.IsDefault)
                throw new InvalidDataException("Duplicate or missing scalar instance path.");
            var logicalIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var source in root.Operations)
            {
                if (!logicalIds.Add(source.SourceOperationId) || source.MappingOrigin is not { } origin ||
                    !Digest(origin.SourceSha256) || origin.SpanStart < 0 || origin.SpanLength <= 0 ||
                    (long)origin.SpanStart + origin.SpanLength > int.MaxValue ||
                    !operations.TryGetValue(source.ScheduledOperationId, out var op) || op.PhysicalNode != source.PhysicalNode)
                    throw new InvalidDataException("Missing admitted source origin or physical operation assignment.");
                mappedOperations.Add(source.ScheduledOperationId);
                string backing = op.Unit.ResourceId;
                string physical = FormattableString.Invariant($"{backing}#{op.Unit.Instance}");
                rows.Add(new(path, source.SourceOperationId, origin, physical, null, backing, null, path,
                    "enabledEdges", op.Issue.StartCycle, op.Unit.ResultLatency, op.Unit.Occupancy, op.Unit.IssueInterval));
            }
        }
        if (!mappedOperations.SetEquals(operations.Keys))
            throw new InvalidDataException("The root mappings do not cover the certified operations.");
        string certificateSha256 = Convert.ToHexStringLower(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(certificate, JsonSerializerOptions.Web)));
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.fixed-bindings/v3", bindings = report, roots = report.Roots,
            conditionalUnits = report.ConditionalUnits, scope = "StandaloneScalarRoots",
            requestSha256 = request, snapshotSha256 = snapshot, birSha256 = bir,
            certificateSha256, certificate, mappings = rows
        }, JsonSerializerOptions.Web);
        if (bytes.Length > 96 * 1024) throw new InvalidDataException("Scalar composition exceeds the inline budget.");
        return bytes;
    }
}
