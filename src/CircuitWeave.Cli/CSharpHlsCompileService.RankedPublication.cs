using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Orchestration;

namespace CircuitWeave.Cli;

public sealed partial class CSharpHlsCompileService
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
        RankedConstraints Constraints, JsonElement ApprovedRow, JsonElement Banks, JsonElement Loop);

    private async Task<RankedApproval> ReadRankedApprovalAsync(Dictionary<string, string> options,
        string request, string snapshot, string image, string source, string checkpoint, string selection)
    {
        byte[] bytes = await ReadRequestAsync(options["--ranked-report"], _token,
            RamArchitectureIntent.MaximumReportBytes).ConfigureAwait(false);
        string pin = Sha(bytes);
        if (pin != options["--ranked-report-sha256"].ToLowerInvariant())
            throw new InvalidDataException("Ranked stdout differs from the independent host pin.");
        using JsonDocument document = JsonDocument.Parse(bytes, new JsonDocumentOptions
            { AllowDuplicateProperties = false, MaxDepth = 32 });
        JsonElement root = document.RootElement;
        if (root.ValueKind != JsonValueKind.Object) throw new InvalidDataException("Expected a ranked report object.");
        // Match the closed v1 object admitted by StudioRankedRamReader.
        const string fields = "schema status searchStatus reason requestSha256 snapshotSha256 " +
            "producerImageSha256 producerSourceSnapshotSha256 birCheckpointSha256 priorities objectives maximumEnabledEdges " +
            "maximumInitiationInterval operatorBudget executionModel timingUnit birSha256 banks loop requestedSelections " +
            "structuralRows rejected pareto selected invocation diagnostics stages hwirSha256 rtlSha256 partialHwir " +
            "evidenceScope verification targetMeasurements publication policy";
        if (!fields.Split(' ').ToHashSet(StringComparer.Ordinal).SetEquals(root.EnumerateObject().Select(p => p.Name)))
            throw new InvalidDataException("Ranked report fields differ from the v1 publication contract.");
        string? Text(string name) => root.GetProperty(name).GetString();
        JsonSerializerOptions wire = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true,
            RespectNullableAnnotations = true, MaxDepth = 32,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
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
            !root.GetProperty("invocation").TryGetGuid(out Guid invocation) || invocation == Guid.Empty ||
            Text("rtlSha256") is not { } rtl || !Digest(rtl))
            throw new InvalidDataException("Expected a complete ranked candidate from this producer and admission.");
        JsonElement stageRows = root.GetProperty("stages");
        CompilationStage[] expectedStages = Enum.GetValues<CompilationStage>();
        if (stageRows.ValueKind != JsonValueKind.Array || stageRows.GetArrayLength() != expectedStages.Length)
            throw new InvalidDataException("Invalid ranked stage inventory.");
        ImmutableArray<CompilationStageRecord> stageResults = Read<ImmutableArray<CompilationStageRecord>>("stages");
        if (stageResults.IsDefault ||
            stageResults.Any(stage => stage is null) ||
            !stageResults.Select(stage => stage.Stage).SequenceEqual(expectedStages) ||
            !stageResults.Any(stage => stage.Stage == CompilationStage.SourceAdmission && stage.Status == CompilationStageStatus.Completed) ||
            !stageResults.Any(stage => stage.Stage == CompilationStage.HardwareIrValidation && stage.Status == CompilationStageStatus.Completed) ||
            !stageResults.Any(stage => stage.Stage == CompilationStage.RtlEmission && stage.Status == CompilationStageStatus.Completed) ||
            stageResults.Any(stage => !Enum.IsDefined(stage.Stage) || !Enum.IsDefined(stage.Status) ||
                stage.Status == CompilationStageStatus.Refused ||
                stage.Stage is CompilationStage.IndependentVerification or CompilationStage.EvidencePromotion &&
                stage.Status != CompilationStageStatus.NotRun))
            throw new InvalidDataException("Ranked stage results do not describe an unverified RTL candidate.");
        RamVariantCheckpoint? selected = Read<RamVariantCheckpoint>("selected");
        if (selected is null || selected.Selection != selection || selected.HwirCheckpointSha256 != checkpoint ||
            selected.BirCheckpointSha256 != Text("birCheckpointSha256") || selected.BirSha256 != Text("birSha256") ||
            selected.HwirSha256 != Text("hwirSha256") || selected.RtlSha256 is not null)
            throw new InvalidDataException("Approved physical selection differs from the replay request.");
        ImmutableArray<string> order = Read<ImmutableArray<string>>("priorities");
        ImmutableArray<RamStructuralMetric> objectives = Read<ImmutableArray<RamStructuralMetric>>("objectives");
        string[]? requested = Read<string[]>("requestedSelections");
        RamPhysicalBudget? budget = Read<RamPhysicalBudget?>("operatorBudget");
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
        RamArchitectureIntent intent = RamArchitectureIntent.Parse(requested[3..], budget);
        if (!requested.Skip(3).SequenceEqual(intent.ChannelPairs.Select(pair => pair.Selection())
                .Concat(intent.Policies.Select(policy => policy.Selection()))))
            throw new InvalidDataException("Ranked policies differ from the canonical search order.");
        ImmutableArray<RamStructuralRow> rows = Read<ImmutableArray<RamStructuralRow>>("structuralRows");
        RamStructuralComparison.ValidateRankedSelection(rows, order, Read<RamStructuralPareto>("pareto"), selected, _token);
        JsonElement[] rejected = root.GetProperty("rejected").EnumerateArray().ToArray();
        HashSet<string> rejectionFields = new HashSet<string>(StringComparer.Ordinal)
            { "selection", "reason", "reasonCode", "required", "available", "isLowerBound" };
        foreach (JsonElement rejection in rejected)
        {
            _token.ThrowIfCancellationRequested();
            if (rejection.ValueKind != JsonValueKind.Object ||
                !rejectionFields.SetEquals(rejection.EnumerateObject().Select(p => p.Name)) ||
                string.IsNullOrWhiteSpace(rejection.GetProperty("reason").GetString()) ||
                rejection.GetProperty("isLowerBound").ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                throw new InvalidDataException("Invalid ranked rejection contract.");
            RamPhysicalBudget? required = rejection.GetProperty("required").Deserialize<RamPhysicalBudget?>(wire);
            RamPhysicalBudget? available = rejection.GetProperty("available").Deserialize<RamPhysicalBudget?>(wire);
            bool lower = rejection.GetProperty("isLowerBound").GetBoolean();
            string? reason = rejection.GetProperty("reasonCode").GetString();
            bool valid = reason switch
            {
                "plannedMinimumExceeded" or "hwirBudgetExceeded" =>
                    lower == (reason == "plannedMinimumExceeded") && budget is not null && available == budget &&
                    required is { Add: >= 0, Mul: >= 0 } && !budget.Allows(required),
                "declaredTimingExceeded" => (edges.HasValue || ii.HasValue) &&
                    !lower && required is null && available is null,
                "channelUnavailable" or "atomicWriteLanesExceeded" or "searchExhausted" =>
                    !lower && required is null && available is null,
                _ => false
            };
            if (!valid) throw new InvalidDataException("Ranked rejection differs from the declared constraints.");
        }
        // Match RankValidated: each outcome stream preserves the requested order.
        Dictionary<string, int> pending = requested.Select((name, index) => (name, index))
            .ToDictionary(item => item.name, item => item.index, StringComparer.Ordinal);
        void CheckOrder(IEnumerable<string?> selections)
        {
            int previous = -1;
            foreach (string? name in selections)
            {
                _token.ThrowIfCancellationRequested();
                if (name is null || !pending.Remove(name, out int index) || index <= previous)
                    throw new InvalidDataException("Ranked outcomes differ from the requested selection order.");
                previous = index;
            }
        }
        CheckOrder(rows.Select(r => r.Selection));
        CheckOrder(rejected.Select(r => r.GetProperty("selection").GetString()));
        if (pending.Count != 0 ||
            rows.Any(r => r.Timing.MaximumEnabledEdges > edges || r.DeclaredInitiationIntervalCeilingEnabledEdges > ii ||
                r.PhysicalOperators is null || budget is not null && !budget.Allows(r.PhysicalOperators)))
            throw new InvalidDataException("Ranked inventory differs from policy or budget.");
        _token.ThrowIfCancellationRequested();
        JsonElement approvedRow = root.GetProperty("structuralRows").EnumerateArray()
            .Single(row => row.GetProperty("selection").GetString() == selection).Clone();
        return new(pin, invocation, selected, rtl, order, objectives, new(requested, budget, edges, ii), approvedRow,
            root.GetProperty("banks").Clone(), root.GetProperty("loop").Clone());
    }
}
