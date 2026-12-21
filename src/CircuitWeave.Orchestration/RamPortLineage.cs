using System.Collections.Immutable;
using System.Globalization;
using System.Security.Cryptography;
using System.Text.Json;
using CircuitWeave.Frontend;

namespace CircuitWeave.Orchestration;

public sealed record RamPortSourceOrigin(string FileId, int SpanStart, int SpanLength, string SourceSha256);

public sealed record RamPortLineageRow(string InstancePathId, string LogicalNodeId,
    RamPortSourceOrigin SourceOrigin, int Bank, int Phase, int Order, string PhysicalResourceId,
    string PortId, string BackingId, int InputVersion, int? OutputVersion, string SelectionId,
    string TimingUnit, int Cycle, int LatencyCycles, int OccupancyCycles, int IssueIntervalCycles);

public sealed record RamPortLineageSelection(string SelectionId, string ArchitectureCheckpointSha256,
    string HwirCheckpointSha256, string HwirSha256, string Disposition, string? Reason,
    string? ScheduleSha256, JsonElement? Schedule, ImmutableArray<RamPortLineageRow> Rows);

internal static class RamPortLineage
{
    internal static ImmutableArray<RamPortLineageSelection> Build(RamExplorationReport report, CancellationToken token)
    {
        ImmutableArray<RamPortLineageSelection>.Builder result = ImmutableArray.CreateBuilder<RamPortLineageSelection>();
        foreach (RamVariantCheckpoint variant in report.Variants)
        {
            token.ThrowIfCancellationRequested();
            RamStructuralRow row = report.StructuralRows.Single(r => r.Selection == variant.Selection);
            if (variant.BirSha256 != report.BirSha256 || variant.BirCheckpointSha256 != report.BirCheckpointSha256 ||
                row.Allocation is not { } plan || plan.BirSha256 != report.BirSha256 ||
                !plan.MatchesLoop(report.Loop) || (plan.Opcode ?? "dedicated") != variant.Selection ||
                string.IsNullOrWhiteSpace(row.ModuleId))
                throw new InvalidDataException("RAM port lineage differs from its admitted selection.");

            void Unmapped(string reason) => result.Add(new(variant.Selection, variant.ArchitectureCheckpointSha256,
                variant.HwirCheckpointSha256, variant.HwirSha256, "Unmapped", reason, null, null, []));

            if (plan.MemorySchedule is not { } schedule)
            {
                Unmapped("NoPortSchedule");
                continue;
            }
            if (schedule.Accesses.IsDefault || plan.Banks.IsDefault || report.Banks.Length != plan.Banks.Length)
                throw new InvalidDataException("Incomplete RAM port lineage.");
            Dictionary<(int Ordinal, int Phase, int Order), (RamBankLayout bank, RamBankAccess access)> accesses = report.Banks.SelectMany(bank => bank.Accesses.Select(access => (bank, access)))
                .ToDictionary(item => (item.bank.Ordinal, item.access.Phase, item.access.Order));
            if (accesses.Count != schedule.Accesses.Length)
                throw new InvalidDataException("RAM port access inventory differs.");
            ImmutableArray<RamPortLineageRow>.Builder rows = ImmutableArray.CreateBuilder<RamPortLineageRow>();
            bool missing = false;
            HashSet<(int, int, int)> seen = new HashSet<(int, int, int)>();
            foreach (RamScheduledMemoryAccess access in schedule.Accesses)
            {
                token.ThrowIfCancellationRequested();
                (int Bank, int Phase, int Order) key = (access.Bank, access.Phase, access.Order);
                if (!seen.Add(key) || !accesses.TryGetValue(key, out (RamBankLayout bank, RamBankAccess access) item) ||
                    access.Bank < 0 || access.Bank >= plan.Banks.Length ||
                    item.bank.Ordinal != access.Bank || item.bank.Target != plan.Banks[access.Bank].Target ||
                    item.bank.BackingRegion != access.Region || item.access.IndexValue != access.Address ||
                    item.access.DataValue != access.Data || item.access.GuardValueId != access.Guard ||
                    item.access.InputVersion != access.InputVersion || item.access.OutputVersion != access.OutputVersion ||
                    access.Lane < 0 || access.Lane >= (access.OutputVersion.HasValue ? schedule.Policy.WritePorts : 1))
                    throw new InvalidDataException("RAM port access differs from its BIR or physical binding.");
                if (item.access.SourceSpan is not { } origin)
                {
                    missing = true;
                    continue;
                }
                if (string.IsNullOrWhiteSpace(origin.Path) || origin.Start < 0 || origin.Length <= 0 ||
                    (long)origin.Start + origin.Length > int.MaxValue || origin.SourceSha256 is not { Length: 64 } ||
                    origin.SourceSha256.Any(c => !char.IsAsciiHexDigitLower(c)))
                    throw new InvalidDataException("Invalid RAM source origin.");
                bool write = access.OutputVersion.HasValue;
                string resource = (write ? "write/" : "read/") + access.Region;
                rows.Add(new(row.ModuleId!, FormattableString.Invariant($"memory:{access.Bank}:{access.Phase}:{access.Order}"),
                    new(origin.Path, origin.Start, origin.Length, origin.SourceSha256), access.Bank, access.Phase,
                    access.Order, resource, resource + "#" + access.Lane.ToString(CultureInfo.InvariantCulture),
                    access.Region, access.InputVersion, access.OutputVersion, variant.Selection, "enabledEdges",
                    access.Cycle, write ? 0 : 1, 1, 1));
            }
            if (missing)
            {
                Unmapped("SourceOriginUnavailable");
                continue;
            }
            JsonElement element = JsonSerializer.SerializeToElement(schedule, JsonSerializerOptions.Web);
            string hash = Convert.ToHexStringLower(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(element.GetRawText())));
            result.Add(new(variant.Selection, variant.ArchitectureCheckpointSha256, variant.HwirCheckpointSha256,
                variant.HwirSha256, "Mapped", null, hash, element, rows.ToImmutable()));
        }
        return result.ToImmutable();
    }
}
