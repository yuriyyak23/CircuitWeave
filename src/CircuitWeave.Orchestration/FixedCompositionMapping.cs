using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

internal sealed record FixedSourceOrigin(string FileId, int SpanStart, int SpanLength, string SourceSha256);

internal sealed record FixedCompositionMappingRow(string InstancePathId, string LogicalNodeId,
    FixedSourceOrigin SourceOrigin, string PhysicalResourceId, string? PortId, string BackingId,
    string? MemoryVersionId, string SelectionId, string TimingUnit, int StartCycle,
    int LatencyCycles, int OccupancyCycles, int IssueIntervalCycles);

internal sealed record FixedCompositionMappingRowV4(string? InstancePathId, string LogicalNodeId,
    FixedSourceOrigin SourceOrigin, string PhysicalResourceId, string? PortId, string BackingId,
    string? MemoryVersionId, string SelectionId, string TimingUnit, int StartCycle,
    int LatencyCycles, int OccupancyCycles, int IssueIntervalCycles, string RootId,
    string PhysicalNodeId, string CertifiedResourceId, int CertifiedResourceInstance);

/// <summary>Opt-in scalar projection. No hierarchy or memory channel is inferred from scalar roots.</summary>
internal static class FixedCompositionMapping
{
    internal static byte[] EncodeV4(FixedBindingReport report, string request, string snapshot, string bir)
    {
        static bool Digest(string? value) => value is { Length: 64 } &&
            value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
        if (!Digest(request) || !Digest(snapshot) || !Digest(bir) || report.AdmittedBirSha256 != bir ||
            report.Certificate is not { } certificate || report.Roots.IsDefaultOrEmpty || report.Roots.Length > 16 ||
            (report.HwirSha256 is null) != (report.InstancePathId is null) ||
            report.HwirSha256 is not null && (!Digest(report.HwirSha256) ||
                report.InstancePathId is not { } pathId || !pathId.StartsWith("instance-path:", StringComparison.Ordinal) ||
                !Digest(pathId["instance-path:".Length..])))
            throw new InvalidDataException("Missing or inconsistent admitted composition pins.");
        if (certificate.Assignments.IsDefault || report.Operations.IsDefault ||
            certificate.ProblemDigest != report.ProblemDigest || certificate.Assignments.Length != report.Operations.Length)
            throw new InvalidDataException("Incomplete admitted certificate assignment.");
        Dictionary<string, ScheduleAssignment> assignments = certificate.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
        Dictionary<string, FixedOperationBinding> operations = report.Operations.ToDictionary(op => op.OperationId, StringComparer.Ordinal);
        Dictionary<string, FixedOperationBinding> logical = report.Operations.ToDictionary(op => op.LogicalValue, StringComparer.Ordinal);
        foreach (FixedOperationBinding op in operations.Values)
        {
            if (!assignments.TryGetValue(op.OperationId, out ScheduleAssignment? assignment) || op.Issue != assignment ||
                !op.Unit.Feasible || assignment.ResourceId != op.Unit.ResourceId ||
                assignment.ResourceInstance is not int lane || lane < 0 || lane >= op.Unit.Capacity ||
                assignment.StartCycle < 0 || op.ReadyCycle != op.Unit.ReadyCycle(assignment.StartCycle))
                throw new InvalidDataException("Physical operation does not match the certificate assignment.");
            if (op.LogicalValue == op.PhysicalNode)
            {
                if (lane != op.Unit.Instance)
                    throw new InvalidDataException("Representative lane differs from its certificate.");
            }
            else if (!logical.TryGetValue(op.PhysicalNode, out FixedOperationBinding? representative) ||
                representative.PhysicalNode != op.PhysicalNode || representative.Unit != op.Unit ||
                representative.Issue.StartCycle != assignment.StartCycle || representative.ReadyCycle != op.ReadyCycle ||
                representative.Issue.ResourceId != assignment.ResourceId ||
                representative.Issue.ResourceInstance != op.Unit.Instance)
                throw new InvalidDataException("Alias does not match its certified physical representative.");
        }
        List<FixedCompositionMappingRowV4> rows = new List<FixedCompositionMappingRowV4>();
        HashSet<string> paths = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> mappedOperations = new HashSet<string>(StringComparer.Ordinal);
        foreach (ScheduledRootImplementation root in report.Roots)
        {
            string path = root.Interface.RootId;
            if (string.IsNullOrWhiteSpace(path) || !paths.Add(path) || root.Operations.IsDefault)
                throw new InvalidDataException("Duplicate or missing scalar root.");
            HashSet<string> logicalIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (ScheduledOperationBinding source in root.Operations)
            {
                if (!logicalIds.Add(source.SourceOperationId) || source.MappingOrigin is not { } origin ||
                    !Digest(origin.SourceSha256) || origin.SpanStart < 0 || origin.SpanLength <= 0 ||
                    (long)origin.SpanStart + origin.SpanLength > int.MaxValue ||
                    !operations.TryGetValue(source.ScheduledOperationId, out FixedOperationBinding? op) || op.PhysicalNode != source.PhysicalNode)
                    throw new InvalidDataException("Missing admitted source origin or physical operation assignment.");
                mappedOperations.Add(source.ScheduledOperationId);
                string backing = op.Unit.ResourceId;
                string physical = FormattableString.Invariant($"{backing}#{op.Unit.Instance}");
                rows.Add(new(report.InstancePathId, source.SourceOperationId, origin, physical, null, backing, null, path,
                    "enabledEdges", op.Issue.StartCycle, op.Unit.ResultLatency, op.Unit.Occupancy, op.Unit.IssueInterval,
                    path, op.PhysicalNode, op.Issue.ResourceId!, op.Issue.ResourceInstance!.Value));
            }
        }
        CoverConditionalOperandRoutes(report, logical, mappedOperations);
        if (!mappedOperations.SetEquals(operations.Keys))
            throw new InvalidDataException("The root mappings do not cover the certified operations.");
        string certificateSha256 = Convert.ToHexStringLower(SHA256.HashData(
            JsonSerializer.SerializeToUtf8Bytes(certificate, JsonSerializerOptions.Web)));
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(new
        {
            schema = "circuitweave.fixed-bindings/v4", bindings = report, roots = report.Roots,
            conditionalUnits = report.ConditionalUnits, scope = "StandaloneScalarRoots",
            requestSha256 = request, snapshotSha256 = snapshot, birSha256 = bir,
            certificateSha256, certificate, mappings = rows, hwirSha256 = report.HwirSha256,
            instancePathId = report.InstancePathId
        }, JsonSerializerOptions.Web);
        if (bytes.Length > 96 * 1024) throw new InvalidDataException("Scalar composition exceeds the inline budget.");
        return bytes;
    }

    private static void CoverConditionalOperandRoutes(FixedBindingReport report,
        Dictionary<string, FixedOperationBinding> logical, HashSet<string> mappedOperations)
    {
        if (report.ConditionalUnits.IsDefaultOrEmpty) return;
        // A Select introduced by allocation has a physical reservation but
        // no source operation. Its existing conditional-unit row owns it.
        var dependences = report.Dependencies.ToLookup(edge => (edge.ProducerId, edge.ConsumerId));
        HashSet<string> conditionalResults = new(StringComparer.Ordinal);
        HashSet<string> derivedRoutes = new(StringComparer.Ordinal);
        foreach (ConditionalUnitBinding unit in report.ConditionalUnits)
        {
            if (unit is null || unit.Operands.IsDefault || string.IsNullOrWhiteSpace(unit.ResultValue) ||
                !conditionalResults.Add(unit.ResultValue) ||
                !logical.TryGetValue(unit.ResultValue, out var combined) ||
                !mappedOperations.Contains(combined.OperationId) || combined.Unit.ResourceId != unit.ResourceId ||
                combined.Unit.ResultLatency != unit.ResultLatencyCycles || combined.Unit.Capacity != unit.Capacity ||
                combined.Unit.Occupancy != unit.OccupancyCycles || combined.Unit.IssueInterval != unit.IssueIntervalCycles)
                throw new InvalidDataException("Conditional result differs from the certified functional unit reservation.");
            HashSet<int> slots = [];
            foreach (ConditionalOperandBinding operand in unit.Operands)
            {
                if (operand is null || operand.Slot is < 0 or > 1 || !slots.Add(operand.Slot) ||
                    string.IsNullOrWhiteSpace(operand.InputMux) ||
                    !logical.TryGetValue(operand.InputMux, out var route) || !IsOperandSelect(route.Signature) ||
                    dependences[(route.OperationId, combined.OperationId)]
                        .Where(edge => edge.Kind == ScheduleDependenceKind.Value).Take(2).ToArray()
                        is not [{ IterationDistance: 0 } edge] ||
                    edge.MinimumSeparationCycles != route.Unit.ResultLatency ||
                    route.ReadyCycle > combined.Issue.StartCycle || mappedOperations.Contains(route.OperationId) ||
                    !derivedRoutes.Add(route.OperationId))
                    throw new InvalidDataException("Conditional operand route differs from the certified Select and value dependence.");
            }
        }
        mappedOperations.UnionWith(derivedRoutes);

        static bool IsOperandSelect(string signature)
        {
            const string prefix = "Select:";
            int open = signature.IndexOf('(');
            if (open <= prefix.Length || !signature.StartsWith(prefix, StringComparison.Ordinal)) return false;
            string type = signature[prefix.Length..open];
            return signature == $"Select:{type}(bool,{type},{type})";
        }
    }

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
        Dictionary<string, ScheduleAssignment> assignments = certificate.Assignments.ToDictionary(a => a.OperationId, StringComparer.Ordinal);
        Dictionary<string, FixedOperationBinding> operations = report.Operations.ToDictionary(op => op.OperationId, StringComparer.Ordinal);
        foreach (FixedOperationBinding op in operations.Values)
        {
            if (!assignments.TryGetValue(op.OperationId, out ScheduleAssignment? assignment) || op.Issue != assignment ||
                !op.Unit.Feasible || assignment.ResourceId != op.Unit.ResourceId ||
                assignment.ResourceInstance != op.Unit.Instance || assignment.StartCycle < 0 ||
                op.ReadyCycle != op.Unit.ReadyCycle(assignment.StartCycle))
                throw new InvalidDataException("Physical operation does not match the exact certificate assignment.");
        }
        List<FixedCompositionMappingRow> rows = new List<FixedCompositionMappingRow>();
        HashSet<string> paths = new HashSet<string>(StringComparer.Ordinal);
        HashSet<string> mappedOperations = new HashSet<string>(StringComparer.Ordinal);
        foreach (ScheduledRootImplementation root in report.Roots)
        {
            string path = root.Interface.RootId;
            if (string.IsNullOrWhiteSpace(path) || !paths.Add(path) || root.Operations.IsDefault)
                throw new InvalidDataException("Duplicate or missing scalar instance path.");
            HashSet<string> logicalIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (ScheduledOperationBinding source in root.Operations)
            {
                if (!logicalIds.Add(source.SourceOperationId) || source.MappingOrigin is not { } origin ||
                    !Digest(origin.SourceSha256) || origin.SpanStart < 0 || origin.SpanLength <= 0 ||
                    (long)origin.SpanStart + origin.SpanLength > int.MaxValue ||
                    !operations.TryGetValue(source.ScheduledOperationId, out FixedOperationBinding? op) || op.PhysicalNode != source.PhysicalNode)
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
