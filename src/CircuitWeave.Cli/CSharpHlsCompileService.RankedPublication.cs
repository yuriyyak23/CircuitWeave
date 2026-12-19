using System.Collections.Immutable;
using System.Text.Json;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

internal sealed partial class CSharpHlsCompileService
{
    internal static string RankedPublicationCapabilities() => JsonSerializer.Serialize(new
    {
        schema = "circuitweave.ram-ranked-publication-capabilities/v1",
        resultFormat = "ram-ranked-publication-v1", resultSchema = "circuitweave.ram-ranked-publication/v1",
        inputSchema = "circuitweave.ram-ranked/v1", report = "--ranked-report",
        reportPin = "--ranked-report-sha256", maximumBytes = RamArchitectureIntent.MaximumReportBytes,
        scope = "StagedFsm", resume = "Hwir", clockedRtl = "CandidateOnly",
        compilationSchema = CSharpHlsCompilationResult.RamSchemaV2,
        lineage = "circuitweave.ram-ranking-lineage/v1", verification = "NotRun", policy = "NotEstablished"
    });

    private sealed record RankedConstraints(string[] RequestedSelections, RamPhysicalBudget? OperatorBudget,
        int? MaximumEnabledEdges, int? MaximumInitiationInterval);

    private sealed record RankedApproval(string ReportSha256, Guid Invocation, RamVariantCheckpoint Selected,
        string RtlSha256, ImmutableArray<string> Priorities, ImmutableArray<RamStructuralMetric> Objectives,
        RankedConstraints Constraints, JsonElement ApprovedRow);

    private async Task<RankedApproval> ReadRankedApprovalAsync(Dictionary<string, string> options,
        string request, string snapshot, string image, string source, string checkpoint, string selection)
    {
        var bytes = await ReadRequestAsync(options["--ranked-report"], _token,
            RamArchitectureIntent.MaximumReportBytes).ConfigureAwait(false);
        var pin = Sha(bytes);
        if (pin != options["--ranked-report-sha256"].ToLowerInvariant())
            throw new InvalidDataException("Ranked stdout differs from the independent host pin.");
        using var document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { AllowDuplicateProperties = false, MaxDepth = 32 });
        var root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected a ranked report object.");
        string? Text(string name) => root.GetProperty(name).GetString();
        var wire = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true, MaxDepth = 32
        };
        T Read<T>(string name) => root.GetProperty(name).Deserialize<T>(wire)!;
        if (Text("schema") != "circuitweave.ram-ranked/v1" || Text("status") != "CandidateOnly" ||
            Text("searchStatus") != "Feasible" || Text("reason") != "candidateFound" ||
            Text("requestSha256") != request || Text("snapshotSha256") != snapshot ||
            Text("producerImageSha256") != image || Text("producerSourceSnapshotSha256") != source ||
            Text("executionModel") != "TransactionFsm" || Text("timingUnit") != "enabledEdges" ||
            Text("evidenceScope") != "EnumeratedStructuralCandidates" || Text("partialHwir") is not null ||
            Text("publication") != "NotRun" || Text("verification") != "NotRun" ||
            Text("targetMeasurements") != "NotRun" || Text("policy") != "NotEstablished" ||
            !root.GetProperty("invocation").TryGetGuid(out var invocation) || invocation == Guid.Empty ||
            Text("rtlSha256") is not { } rtl || !Digest(rtl))
            throw new InvalidDataException("Expected a complete ranked candidate from this producer and admission.");
        var selected = Read<RamVariantCheckpoint>("selected");
        if (selected is null || selected.Selection != selection || selected.HwirCheckpointSha256 != checkpoint ||
            selected.BirCheckpointSha256 != Text("birCheckpointSha256") || selected.BirSha256 != Text("birSha256") ||
            selected.HwirSha256 != Text("hwirSha256") || selected.RtlSha256 is not null)
            throw new InvalidDataException("Approved physical selection differs from the replay request.");
        var order = Read<ImmutableArray<string>>("priorities");
        var objectives = Read<ImmutableArray<RamStructuralMetric>>("objectives");
        var requested = Read<string[]>("requestedSelections");
        var budget = Read<RamPhysicalBudget?>("operatorBudget");
        int? edges = Read<int?>("maximumEnabledEdges"), ii = Read<int?>("maximumInitiationInterval");
        if (requested is null || requested.Length is < 4 or > 259 ||
            !requested.Take(3).SequenceEqual(["dedicated", "add,mul", "mul3"]) ||
            requested.Distinct(StringComparer.Ordinal).Count() != requested.Length ||
            !requested.Contains(selection) || objectives.IsDefault || !objectives.SequenceEqual(RamStructuralComparison.Objectives) ||
            root.GetProperty("structuralRows").GetArrayLength() > requested.Length ||
            root.GetProperty("rejected").GetArrayLength() > requested.Length)
            throw new InvalidDataException("Invalid bounded ranking scope.");
        if (edges is <= 0 || ii is <= 0 || budget is { Add: < 0 } or { Mul: < 0 } ||
            requested.Any(name => name is not { Length: > 0 and <= 128 }))
            throw new InvalidDataException("Invalid ranked constraints.");
        var intent = RamArchitectureIntent.Parse(requested[3..], budget);
        if (!requested.Skip(3).SequenceEqual(intent.ChannelPairs.Select(pair => pair.Selection())
                .Concat(intent.Policies.Select(policy => policy.Selection()))))
            throw new InvalidDataException("Ranked policies differ from the canonical search order.");
        var rows = Read<ImmutableArray<RamStructuralRow>>("structuralRows");
        RamStructuralComparison.ValidateRankedSelection(rows, order, Read<RamStructuralPareto>("pareto"), selected);
        var inventory = rows.Select(r => r.Selection).Concat(root.GetProperty("rejected").EnumerateArray()
            .Select(r => r.GetProperty("selection").GetString())).ToArray();
        if (inventory.Length != requested.Length || !inventory.ToHashSet(StringComparer.Ordinal).SetEquals(requested) ||
            rows.Any(r => r.Timing.MaximumEnabledEdges > edges || r.DeclaredInitiationIntervalCeilingEnabledEdges > ii ||
                r.PhysicalOperators is null || budget is not null && !budget.Allows(r.PhysicalOperators)))
            throw new InvalidDataException("Ranked inventory differs from policy or budget.");
        _token.ThrowIfCancellationRequested();
        var approvedRow = root.GetProperty("structuralRows").EnumerateArray()
            .Single(row => row.GetProperty("selection").GetString() == selection).Clone();
        return new(pin, invocation, selected, rtl, order, objectives, new(requested, budget, edges, ii), approvedRow);
    }
}
