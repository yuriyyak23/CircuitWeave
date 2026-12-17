using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

internal static class CSharpHlsOpenRamVariantsCommand
{
    internal static int Run(string[] args, bool compare = false)
    {
        if (args is not [_, _, "--manifest", var path, "--manifest-sha256", var pin] || !Digest(pin))
        {
            Console.Error.WriteLine($"Usage: csharp-hls {(compare ? "compare" : "open")}-ram-variants --manifest <path> --manifest-sha256 <sha256>");
            return 2;
        }

        try
        {
            path = Path.GetFullPath(path);
            string workspace = Path.GetDirectoryName(path)!;
            byte[] manifest = ReadPinned(path, pin, 8 * 1024 * 1024);
            using var document = Parse(manifest);
            var set = document.RootElement;
            var (request, snapshot, bir, checkpoint, comparisons) = Validate(workspace, set, compare, default);
            if (compare)
            {
                Console.WriteLine(JsonSerializer.Serialize(new
                {
                    schema = "circuitweave.ram-variant-comparison/v1", status = "Compared",
                    manifest = path, manifestSha256 = pin, requestSha256 = request, snapshotSha256 = snapshot,
                    birSha256 = bir, birCheckpointSha256 = checkpoint,
                    variants = comparisons.Select(row => row.Report).ToArray(),
                    pareto = Pareto(comparisons)
                }, Wire));
                return 0;
            }
            Console.WriteLine(JsonSerializer.Serialize(new
            {
                status = "Opened", manifest = path, manifestSha256 = pin, publication = set
            }));
            return 0;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or JsonException or
            OverflowException or ArgumentException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", message = error.Message }));
            return 1;
        }
    }

    internal const string CurrentSchema = "circuitweave.ram-variant-set/v5";

    internal static void ValidatePending(string path, byte[] manifest, CancellationToken token)
    {
        Require(manifest.Length <= 8 * 1024 * 1024);
        using var document = Parse(manifest);
        Require(Text(document.RootElement, "schema") == CurrentSchema);
        Validate(Path.GetDirectoryName(path)!, document.RootElement, true, token);
    }

    private static (string Request, string Snapshot, string Bir, string Checkpoint, List<ComparisonRow> Rows)
        Validate(string workspace, JsonElement set, bool compare, CancellationToken token)
    {
        bool current = Text(set, "schema") == CurrentSchema;
        bool explicitList = Text(set, "schema") == "circuitweave.ram-variant-set/v4";
        bool singleCapacity = Text(set, "schema") == "circuitweave.ram-variant-set/v3";
        bool fixedCapacity = Text(set, "schema") == "circuitweave.ram-variant-set/v2";
        Require((current || explicitList || singleCapacity || fixedCapacity || Text(set, "schema") == "circuitweave.ram-variant-set/v1") &&
            Text(set, "publication") == "Committed" && Text(set, "status") == "CandidateOnly");
        string request = Pin(set, "requestSha256"), snapshot = Pin(set, "snapshotSha256");
        string generation = Path.Combine(workspace, $"ram-set-{set.GetProperty("invocation").GetGuid():N}");
        var variants = set.GetProperty("variants").EnumerateArray().ToArray();
        var publications = set.GetProperty("publications").EnumerateArray().ToArray();
        RamCapacitySearch? search = current && set.GetProperty("capacitySearch") is { ValueKind: not JsonValueKind.Null } range
            ? Read<RamCapacitySearch>(range) : null;
        string[] capacities = current || explicitList
            ? set.GetProperty("capacities").EnumerateArray().Select(item => item.GetString()
                ?? throw new InvalidDataException("Missing RAM variant capacity.")).ToArray()
            : [singleCapacity ? Text(set, "capacity") : HardwareCompiler.DefaultRamVariantCapacity];
        if (search is not null) Require(search.Matches(capacities));
        if (current && set.TryGetProperty("infeasible", out var refusals))
        {
            var rejected = Read<RamInfeasibleSelection[]>(refusals);
            Require(rejected.All(r => r is { Required: null } && !string.IsNullOrWhiteSpace(r.Reason)) &&
                rejected.Select(r => r.Selection).SequenceEqual(
                    search?.Policies().Except(capacities, StringComparer.Ordinal) ?? []));
        }
        string[] selections = current || explicitList || singleCapacity || fixedCapacity
            ? HardwareCompiler.RamVariantSelections(capacities, allowEmpty: search is not null).ToArray()
            : ["dedicated", "add,mul", "mul3"];
        var stagePins = new HashSet<string>(StringComparer.Ordinal);
        Require(variants.Length == selections.Length && publications.Length == selections.Length);
        string bir = Pin(variants[0], "birSha256"), checkpoint = Pin(variants[0], "birCheckpointSha256");
        JsonElement? commonLoop = null;
        var comparisons = new List<ComparisonRow>(selections.Length);
        for (int i = 0; i < selections.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            string selection = selections[i];
            var variant = variants[i];
            var publication = publications[i];
            Require(Text(variant, "selection") == selection && Pin(variant, "birSha256") == bir &&
                Pin(variant, "birCheckpointSha256") == checkpoint);
            string hwir = Pin(variant, "hwirSha256"), rtl = Pin(variant, "rtlSha256");
            string architecture = Pin(variant, "architectureCheckpointSha256"), physical = Pin(variant, "hwirCheckpointSha256");
            Require(stagePins.Add(architecture) && stagePins.Add(physical) &&
                architecture != checkpoint && physical != checkpoint);
            string folder = Path.Combine(generation, selection.Replace(',', '-'));
            string childPath = Path.Combine(folder, "studio.project.json");
            Require(Text(publication, "publication") == childPath);
            Bind(publication, request, snapshot, hwir, rtl, checkRtl: false);
            foreach (string key in new[] { "companionSha256", "producerImageSha256", "producerSourceSnapshotSha256" })
                Require(Pin(publication, key) == Pin(set, key));
            using var child = Parse(ReadPinned(childPath, Pin(publication, "manifestSha256"), 8 * 1024 * 1024));
            var inventory = Inventory(child.RootElement);
            var reported = Inventory(publication);
            Require(inventory.Count == reported.Count);
            string prefix = "snapshots/" + Pin(publication, "studioSnapshot") + "/";
            var evidence = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach (var (id, row) in inventory)
            {
                Require(reported.TryGetValue(id, out var reference) &&
                    Text(row, "relativePath") == Text(reference, "relativePath") &&
                    Pin(row, "sha256") == Pin(reference, "sha256") && Length(row) == Length(reference));
                var verified = VerifyArtifact(row);
                if (id is "ram-architecture-lineage" or "ram-allocation" or "ram-loop-bound" or
                    "transition-provenance" or "transition-design") evidence.Add(id, verified);
            }
            Require(Pin(inventory["transition-design"], "sha256") == hwir &&
                Pin(inventory["transition-rtl"], "sha256") == rtl);
            using var lineage = Artifact("ram-architecture-lineage");
            using var allocation = Artifact("ram-allocation");
            using var loop = Artifact("ram-loop-bound");
            using var provenance = Artifact("transition-provenance");
            var l = lineage.RootElement;
            var a = allocation.RootElement;
            var witness = loop.RootElement;
            string? opcode = selection == "dedicated" ? null : selection;
            var logicalLoop = witness.GetProperty("certificate").GetProperty("loop");
            commonLoop ??= logicalLoop.Clone();
            Require(JsonElement.DeepEquals(commonLoop.Value, logicalLoop));
            Bind(provenance.RootElement, request, snapshot, hwir, rtl);
            foreach (string key in new[] { "companionSha256", "producerImageSha256", "producerSourceSnapshotSha256" })
                Require(Pin(provenance.RootElement, key) == Pin(set, key));
            Bind(l, request, snapshot, hwir, rtl);
            Bind(a, request, snapshot, hwir, rtl);
            Bind(witness.GetProperty("certificate"), request, snapshot, hwir, rtl);
            Require(Text(l, "schema") == "circuitweave.ram-architecture-lineage/v1" &&
                Text(a, "schema") == "circuitweave.ram-allocation/v1" &&
                Text(l, "strategy") == (opcode is null ? "DedicatedFsm" : "TemporalSharing") &&
                Pin(l, "ramBirSha256") == bir && l.GetProperty("sharedOpcode").GetString() == opcode &&
                Pin(l, "architectureCheckpointSha256") == architecture && Pin(l, "hwirCheckpointSha256") == physical &&
                Pin(a.GetProperty("allocation"), "birSha256") == bir &&
                a.GetProperty("allocation").GetProperty("opcode").GetString() == opcode &&
                Pin(witness.GetProperty("certificate").GetProperty("loop"), "birSha256") == bir &&
                Pin(provenance.RootElement, "memoryBirCheckpointSha256") == checkpoint &&
                Pin(witness, "architectureLineageSha256") == Pin(inventory["ram-architecture-lineage"], "sha256") &&
                Pin(witness, "allocationSha256") == Pin(inventory["ram-allocation"], "sha256"));

            if (current || explicitList || singleCapacity || fixedCapacity) Require(a.TryGetProperty("channelPools", out _));
            if (current || explicitList || singleCapacity || fixedCapacity || compare)
                comparisons.Add(CompareVariant(selection, variant, a, witness.GetProperty("certificate"),
                    evidence["transition-design"], bir, hwir, opcode));

            JsonDocument Artifact(string id) => Parse(evidence[id]);
            byte[] VerifyArtifact(JsonElement row)
            {
                token.ThrowIfCancellationRequested();
                string relative = Text(row, "relativePath");
                Require(relative.StartsWith(prefix, StringComparison.Ordinal));
                string name = relative[prefix.Length..];
                Require(name.Length > 0 && name is not ("." or "..") &&
                    name.IndexOfAny(['/', '\\', ':']) < 0 && name == Path.GetFileName(name));
                long length = Length(row);
                byte[] bytes = ReadPinned(Path.Combine(folder, relative), Pin(row, "sha256"), 64 * 1024 * 1024);
                Require(bytes.LongLength == length);
                return bytes;
            }
        }
        return (request, snapshot, bir, checkpoint, comparisons);
    }

    private static readonly JsonSerializerOptions Wire = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectRequiredConstructorParameters = true
    };

    private static T Read<T>(JsonElement element) where T : class =>
        element.Deserialize<T>(Wire) ?? throw new InvalidDataException("Incomplete RAM comparison evidence.");

    private static ComparisonRow CompareVariant(string selection, JsonElement variant, JsonElement allocation,
        JsonElement certificate, byte[] hwirBytes, string bir, string hwir, string? opcode)
    {
        var plan = Read<RamAllocationPlan>(allocation.GetProperty("allocation"));
        var metrics = Read<RamArchitectureMetrics>(variant.GetProperty("metrics"));
        var witness = Read<RamLoopBound>(certificate.GetProperty("loop"));
        var codec = new CanonicalHwirSerializer();
        var validation = new FailClosedHardwareIrValidator().Validate(codec.Deserialize(hwirBytes), default);
        if (!validation.Accepted || validation.Validated is not { } design ||
            Convert.ToHexStringLower(SHA256.HashData(hwirBytes)) != hwir || !hwirBytes.AsSpan().SequenceEqual(codec.Serialize(design)) ||
            design.Design.Modules is not [var module] || module.Contract?.Timing is not { } timing ||
            design.TransactionFsm is not { } transaction)
            throw new InvalidDataException("RAM comparison requires canonical validated transaction HWIR.");

        Require(!plan.Banks.IsDefaultOrEmpty && plan.Banks.All(b => b is not null && b.Elements is >= 2 and <= 16));
        Require(metrics == Read<RamArchitectureMetrics>(allocation.GetProperty("metrics")) &&
            metrics == Read<RamArchitectureMetrics>(certificate.GetProperty("architecture")) &&
            metrics.BirSha256 == bir && metrics.HwirSha256 == hwir && metrics.SharedOpcode == opcode &&
            metrics.MatchesDesign(module) && RamArchitectureMetrics.MatchesPlan(module, plan) &&
            !witness.Phases.IsDefault && witness.Phases.SequenceEqual(plan.Phases));
        Require(plan.TryReservations(out var reservations));
        if (allocation.TryGetProperty("unitReservations", out var publishedReservations))
            Require(JsonElement.DeepEquals(publishedReservations, JsonSerializer.SerializeToElement(reservations, Wire)));
        if (allocation.TryGetProperty("channelPools", out var pools))
            Require(JsonElement.DeepEquals(pools, JsonSerializer.SerializeToElement(plan.ChannelPools(), Wire)));
        int logicalBound = variant.GetProperty("logicalMaximumEnabledEdges").GetInt32();
        int physicalBound = variant.GetProperty("physicalMaximumEnabledEdges").GetInt32();
        Require(witness.MaximumEnabledEdges == logicalBound &&
            physicalBound == plan.MaximumEnabledEdges(logicalBound) &&
            transaction.MaximumEnabledEdges == physicalBound &&
            timing.LatencyCycles == physicalBound && timing.InitiationInterval == physicalBound);

        if (allocation.TryGetProperty("executionMap", out var map))
        {
            var expected = new RamExecutionMapV1("circuitweave.ram-execution-map/v1",
                RamExecutionState.Describe(plan), physicalBound, transaction.ClockPort, transaction.EnablePort, true);
            Require(Text(certificate, "clock") == expected.Clock && Text(certificate, "enable") == expected.Enable &&
                JsonElement.DeepEquals(map, JsonSerializer.SerializeToElement(expected, Wire)));
        }
        if (allocation.TryGetProperty("multiCycleUnits", out var multi))
            Require(JsonElement.DeepEquals(multi, JsonSerializer.SerializeToElement(RamMultiCycleUnitV1.FromPlan(plan), Wire)));

        int muxes = module.Nodes.OfType<HwMuxNode>().Count();
        int[] costs = [module.Nodes.Count, metrics.Operations, metrics.Registers, muxes,
            physicalBound, timing.InitiationInterval];
        return new(selection, costs, new
        {
            selection, architectureCheckpointSha256 = Pin(variant, "architectureCheckpointSha256"),
            hwirCheckpointSha256 = Pin(variant, "hwirCheckpointSha256"),
            hwirSha256 = hwir, rtlSha256 = Pin(variant, "rtlSha256"), metrics,
            hwirNodes = module.Nodes.Count,
            muxes,
            physicalPhases = plan.PhysicalPhaseCount(),
            physicalOperators = RamPhysicalBudget.Count(module),
            transactionTiming = new
            {
                model = "VariableEnabledEdges",
                structuralMinimumEnabledEdges = transaction.MinimumEnabledEdges,
                maximumEnabledEdges = physicalBound,
                logicalMaximumEnabledEdges = logicalBound,
                declaredInitiationIntervalCeilingEnabledEdges = timing.InitiationInterval
            },
            channelPools = plan.ChannelPools(),
            unitReservations = reservations,
            sharedFunctionalUnits = plan.Units.Select(u => new
            {
                u.Id, opcode = u.Opcode ?? plan.Opcode, u.Width, u.Signed,
                timing = u.Timing
            }).ToArray()
        });
    }

    private sealed record ComparisonRow(string Selection, int[] Costs, object Report);

    private static object Pareto(IReadOnlyList<ComparisonRow> rows) => new
    {
        objectives = new[] { "hwirNodes", "operations", "registers", "muxes",
            "maximumEnabledEdges", "declaredInitiationIntervalCeilingEnabledEdges" },
        direction = "Minimize",
        selections = rows.Where(row => !rows.Any(other => Dominates(other, row)))
            .Select(row => row.Selection).ToArray()
    };

    private static bool Dominates(ComparisonRow candidate, ComparisonRow other)
    {
        bool strictlyBetter = false;
        for (int i = 0; i < candidate.Costs.Length; i++)
        {
            if (candidate.Costs[i] > other.Costs[i]) return false;
            strictlyBetter |= candidate.Costs[i] < other.Costs[i];
        }
        return strictlyBetter;
    }

    private static void Bind(JsonElement row, string request, string snapshot, string hwir, string rtl, bool checkRtl = true) =>
        Require(Pin(row, "requestSha256") == request && Pin(row, "snapshotSha256") == snapshot &&
            Pin(row, "hwirSha256") == hwir && (!checkRtl || Pin(row, "rtlSha256") == rtl));

    private static Dictionary<string, JsonElement> Inventory(JsonElement value) =>
        value.GetProperty("artifacts").EnumerateArray().ToDictionary(a => Text(a, "id"), StringComparer.Ordinal);

    private static long Length(JsonElement row) => row.GetProperty("byteLength").GetInt64();
    private static string Text(JsonElement row, string key) => row.GetProperty(key).GetString()
        ?? throw new InvalidDataException("Missing RAM publication field: " + key);
    private static bool Digest(string value) => value.Length == 64 && value.All(char.IsAsciiHexDigitLower);
    private static string Pin(JsonElement row, string key)
    {
        string value = Text(row, key);
        Require(Digest(value));
        return value;
    }

    private static JsonDocument Parse(byte[] bytes) =>
        JsonDocument.Parse(bytes, new JsonDocumentOptions { AllowDuplicateProperties = false, MaxDepth = 64 });

    private static byte[] ReadPinned(string path, string pin, int maximum)
    {
        for (string? entry = path; entry is not null; entry = Path.GetDirectoryName(entry))
            Require((File.GetAttributes(entry) & FileAttributes.ReparsePoint) == 0);
        using var stream = File.OpenRead(path);
        Require(stream.Length > 0 && stream.Length <= maximum);
        byte[] bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        Require(stream.ReadByte() == -1 && Convert.ToHexStringLower(SHA256.HashData(bytes)) == pin);
        return bytes;
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidDataException("RAM variant set or lineage does not match its pins.");
    }
}
