using System.Collections.Immutable;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Cli;

public sealed record ScheduledStageV1(int Cycle, ImmutableArray<string> Operations);
public sealed record CSharpHlsScheduleV1(ScheduleProblemInput Problem, ScheduleCertificate Certificate,
    ImmutableArray<ScheduledStageV1> Stages);

/// <summary>Feasibility only. The scalar candidate's timing contract is never changed by a solver result.</summary>
public static partial class CSharpHlsScheduling
{
    public static async Task<CSharpHlsScheduleV1> ScheduleAsync(this BoundedRoslynHardwareFrontend frontend,
        HardwareSourceRequest request, HardwareBindingEntry binding, string clockDomain, long periodPicoseconds,
        IReadOnlyList<ScheduleOperationTimingBinding> timing, IReadOnlyList<ScheduleResourceCapacity> resources,
        string toolDirectory, string workspace, CancellationToken cancellationToken = default,
        bool dedicatedPipeline = false)
    {
        ScheduleProblemBuildResult built = frontend.BuildStraightLineScheduleProblem(request, binding, clockDomain,
            periodPicoseconds, timing, resources, cancellationToken);
        ScheduleProblemInput problem = built.Problem ?? throw new InvalidDataException(built.Refusal);
        return await ScheduleProblemAsync(problem, toolDirectory, workspace, dedicatedPipeline, cancellationToken);
    }

    internal static async Task<CSharpHlsScheduleV1> ScheduleProblemAsync(ScheduleProblemInput problem,
        string toolDirectory, string workspace, bool dedicatedPipeline, CancellationToken cancellationToken = default)
    {
        string digest = problem.ComputeDigest(cancellationToken);
        ImmutableArray<ScheduleOperationProfile> operations = problem.Operations;
        if (operations.Any(op => op.RequiredResourceId is null || op.ResourceOccupancyCycles != 1 ||
            op.ResultLatencyCycles is not (>= 0 and <= 1_000_000)) ||
            problem.Resources.Any(resource => resource.Capacity > 128 || resource.IssueIntervalCycles != 1))
            throw new InvalidDataException("SSP requires unit issue interval, single-cycle occupancy and bounded latency.");

        Dictionary<string, int> resourceIndex = problem.Resources.Select((r, i) => (r.Id, i))
            .ToDictionary(row => row.Id, row => row.i, StringComparer.Ordinal);
        if (dedicatedPipeline && (problem.Resources.Any(resource => resource.IssueIntervalCycles != 1) ||
            operations.GroupBy(op => op.RequiredResourceId!, StringComparer.Ordinal)
                .Any(group => group.Count() > problem.Resources[resourceIndex[group.Key]].Capacity)))
            throw new InvalidDataException("Fixed II=1 requires a dedicated instance for each operation.");
        Dictionary<string, int> index = operations.Select((op, i) => (op.Id, i))
            .ToDictionary(row => row.Id, row => row.i, StringComparer.Ordinal);
        ILookup<string, int> inputs = problem.Dependences.ToLookup(d => d.ConsumerId, d => index[d.ProducerId]);
        string instanceHeader = $"ssp.instance @cw_{digest} of \"SharedOperatorsProblem\" {{";
        StringBuilder text = new StringBuilder("module {\n  ").Append(instanceHeader).Append("\n    library {\n");
        for (int i = 0; i < operations.Length; i++)
            text.Append(CultureInfo.InvariantCulture, $"      operator_type @T{i} [latency<{operations[i].ResultLatencyCycles}>]\n");
        text.Append("    }\n    resource {\n");
        for (int i = 0; i < problem.Resources.Length; i++)
            text.Append(CultureInfo.InvariantCulture, $"      resource_type @R{i} [limit<{problem.Resources[i].Capacity}>]\n");
        text.Append("    }\n    graph {\n");
        for (int i = 0; i < operations.Length; i++)
        {
            ScheduleOperationProfile op = operations[i];
            string args = string.Join(", ", inputs[op.Id].Select(p => "%" + p.ToString(CultureInfo.InvariantCulture)));
            int resource = resourceIndex[op.RequiredResourceId!];
            text.Append(CultureInfo.InvariantCulture, $"      %{i} = operation<@T{i}> @O{i}({args}) uses[@R{resource}]\n");
        }
        text.Append("    }\n  }\n}\n");
        string output = await CirctSspRunner.ScheduleAsync(toolDirectory, workspace, text.ToString(), cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();

        // Bind times by operator identity, never by printed order or SSA numbering.
        Dictionary<int, int> start = new Dictionary<int, int>();
        Regex pattern = new Regex(@"^\s*%[0-9]+\s*=\s*operation<@T([0-9]+)>\s+@O([0-9]+)\([^()]*\)\s+uses\[@R([0-9]+)\]\s+\[t<([0-9]+)>\]\s*$",
            RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);
        int instances = 0;
        using StringReader lines = new StringReader(output);
        while (lines.ReadLine() is { } line)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (line.Contains("ssp.instance", StringComparison.Ordinal))
            {
                if (instances != 0 || !line.AsSpan().Trim().SequenceEqual(instanceHeader))
                    throw new InvalidDataException("SSP returned a malformed, duplicate or different scheduling instance.");
                instances++;
                continue;
            }
            if (!line.Contains("operation<", StringComparison.Ordinal)) continue;
            if (instances == 0)
                throw new InvalidDataException("SSP operation precedes the scheduling instance.");
            Match match = pattern.Match(line);
            if (!match.Success || !int.TryParse(match.Groups[2].Value, CultureInfo.InvariantCulture, out int i) ||
                i >= operations.Length || match.Groups[1].Value != match.Groups[2].Value ||
                match.Groups[3].Value != resourceIndex[operations[i].RequiredResourceId!].ToString(CultureInfo.InvariantCulture) ||
                !int.TryParse(match.Groups[4].Value, CultureInfo.InvariantCulture, out int cycle) || !start.TryAdd(i, cycle))
                throw new InvalidDataException("Malformed, duplicate or unbound SSP operation.");
        }
        if (instances != 1 || start.Count != operations.Length)
            throw new InvalidDataException("Incomplete SSP schedule.");

        // SSP limits aggregate issue counts. Assign interchangeable physical instances
        // deterministically within each cycle and check the original problem independently.
        FunctionalUnitReservation.Calendar calendar = new FunctionalUnitReservation.Calendar(dedicatedPipeline ? 1 : problem.InitiationInterval);
        ImmutableArray<ScheduleAssignment>.Builder assignments = ImmutableArray.CreateBuilder<ScheduleAssignment>(operations.Length);
        for (int i = 0; i < operations.Length; i++)
        {
            string resource = operations[i].RequiredResourceId!;
            // Concurrent transactions overlap across cycles of a fixed II=1 pipeline.
            cancellationToken.ThrowIfCancellationRequested();
            ScheduleResourceCapacity pool = problem.Resources[resourceIndex[resource]];
            FunctionalUnitReservation binding = new FunctionalUnitReservation(resource, pool.Capacity, 0,
                operations[i].ResultLatencyCycles!.Value, operations[i].ResourceOccupancyCycles,
                pool.IssueIntervalCycles, dedicatedPipeline ? 1 : problem.InitiationInterval);
            ResourceDescriptor descriptor = new ResourceDescriptor(resource, ResourceKind.FunctionalUnit,
                ResourceTimeDomain.ClockCycles, resource, pool.Capacity);
            if (!calendar.TryPlace(binding, descriptor, start[i], start[i], cancellationToken, out _, out int instance))
                throw new InvalidDataException("No free physical instance for the returned SSP assignment.");
            assignments.Add(new(operations[i].Id, start[i], resource, instance));
        }
        ScheduleCertificate certificate = new ScheduleCertificate(digest, assignments.MoveToImmutable());
        return CheckedSchedule(problem, certificate, cancellationToken);
    }

    private static CSharpHlsScheduleV1 CheckedSchedule(ScheduleProblemInput problem,
        ScheduleCertificate certificate, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ScheduleCertificateCheck check = ScheduleCertificateVerifier.Verify(problem, certificate, cancellationToken);
        if (!check.Feasible) throw new InvalidDataException(check.Refusal);
        return ProjectVerifiedSchedule(problem, certificate);
    }

    private static CSharpHlsScheduleV1 ProjectVerifiedSchedule(ScheduleProblemInput problem, ScheduleCertificate certificate)
    {
        ImmutableArray<ScheduledStageV1> stages = certificate.Assignments.GroupBy(a => a.StartCycle).OrderBy(g => g.Key)
            .Select(g => new ScheduledStageV1(g.Key, g.Select(a => a.OperationId).ToImmutableArray())).ToImmutableArray();
        return new(problem, certificate, stages);
    }
}
