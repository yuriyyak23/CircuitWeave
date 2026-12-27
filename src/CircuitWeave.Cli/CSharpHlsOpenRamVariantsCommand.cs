using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using CircuitWeave.Orchestration;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Publishing;
using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.Cli;

internal static class CSharpHlsOpenRamVariantsCommand
{
    internal static int RunMulti(string[] args)
    {
        if (args.Length < 6 || (args.Length - 2) % 4 != 0 || (args.Length - 2) / 4 > 32)
        {
            Console.Error.WriteLine("Usage: csharp-hls inventory-ram-generations-multi --manifest <path> --manifest-sha256 <sha256> [repeated up to 32 times]");
            return 2;
        }
        using var cancellation = new CancellationTokenSource();
        void Cancel(object? sender, ConsoleCancelEventArgs e) { e.Cancel = true; cancellation.Cancel(); }
        Console.CancelKeyPress += Cancel;
        try
        {
            CancellationToken token = cancellation.Token;
            string? workspace = null;
            var paths = new HashSet<string>(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            var references = new HashSet<string>(StringComparer.Ordinal);
            var manifests = new List<object>();
            for (int i = 2; i < args.Length; i += 4)
            {
                token.ThrowIfCancellationRequested();
                if (args[i] != "--manifest" || args[i + 2] != "--manifest-sha256" || !Digest(args[i + 3]))
                    throw new InvalidDataException("Invalid manifest argument.");
                string path = Path.GetFullPath(args[i + 1]);
                string directory = Path.GetDirectoryName(path)!;
                workspace ??= directory;
                if (!(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal).Equals(workspace, directory) || !paths.Add(path))
                    throw new InvalidDataException("Manifests must be distinct and share one workspace.");
                using JsonDocument document = Parse(ReadPinned(path, args[i + 3], 8 * 1024 * 1024, token));
                Validate(workspace, document.RootElement, false, token);
                references.Add($"ram-set-{document.RootElement.GetProperty("invocation").GetGuid():N}");
                manifests.Add(new { path, sha256 = args[i + 3] });
            }
            for (string? ancestor = workspace; ancestor is not null; ancestor = Path.GetDirectoryName(ancestor))
                Require((File.GetAttributes(ancestor) & FileAttributes.ReparsePoint) == 0);
            var entries = new List<(string Name, string Kind)>();
            foreach (string entry in Directory.EnumerateFileSystemEntries(workspace!, "ram-set-*"))
            {
                token.ThrowIfCancellationRequested();
                if (entries.Count == 4096) throw new InvalidDataException("RAM generation inventory exceeds its limit.");
                FileAttributes attributes = File.GetAttributes(entry);
                string kind = (attributes & FileAttributes.ReparsePoint) != 0 ? "ReparsePoint" :
                    (attributes & FileAttributes.Directory) != 0 ? "Directory" : "File";
                entries.Add((Path.GetFileName(entry), kind));
            }
            string output = JsonSerializer.Serialize(new
            {
                schema = "circuitweave.ram-generation-multi-inventory/v1", snapshotConsistency = "NonAtomic",
                coverage = "SuppliedManifestsOnly", manifests,
                entries = entries.OrderBy(item => item.Name, StringComparer.Ordinal)
                    .Select(item => new { name = item.Name, kind = item.Kind,
                        status = item.Kind == "Directory" && references.Contains(item.Name) ? "ReferencedByPinnedManifest" : "Unknown" }).ToArray()
            });
            token.ThrowIfCancellationRequested();
            for (string? ancestor = workspace; ancestor is not null; ancestor = Path.GetDirectoryName(ancestor))
                Require((File.GetAttributes(ancestor) & FileAttributes.ReparsePoint) == 0);
            Console.WriteLine(output);
            return 0;
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { return 130; }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or JsonException or
            OverflowException or ArgumentException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", message = error.Message }));
            return 1;
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }

    internal static int Run(string[] args, bool compare = false, bool inventory = false)
    {
        if (args is not [_, _, "--manifest", var path, "--manifest-sha256", var pin, .. var tail] ||
            !Digest(pin) || tail is not ([] or ["--archive-origin", _]))
        {
            Console.Error.WriteLine($"Usage: csharp-hls {(inventory ? "inventory-ram-generations" : compare ? "compare-ram-variants" : "open-ram-variants")} --manifest <path> --manifest-sha256 <sha256> [--archive-origin <original-absolute-directory>]");
            return 2;
        }

        using var cancellation = new CancellationTokenSource();
        void Cancel(object? sender, ConsoleCancelEventArgs args)
        {
            args.Cancel = true;
            cancellation.Cancel();
        }

        Console.CancelKeyPress += Cancel;
        CancellationToken token = cancellation.Token;
        try
        {
            path = Path.GetFullPath(path);
            string workspace = Path.GetDirectoryName(path)!;
            byte[] manifest = ReadPinned(path, pin, 8 * 1024 * 1024, token);
            using JsonDocument document = Parse(manifest);
            JsonElement set = document.RootElement;
            string? archiveOrigin = null;
            if (tail is [_, var origin])
            {
                Require(Path.IsPathFullyQualified(origin));
                archiveOrigin = Path.TrimEndingDirectorySeparator(Path.GetFullPath(origin));
            }
            (string? request, string? snapshot, string? bir, string? checkpoint, List<ComparisonRow>? comparisons) =
                Validate(workspace, set, compare, token, archiveOrigin);
            token.ThrowIfCancellationRequested();
            if (inventory)
            {
                for (string? ancestor = workspace; ancestor is not null; ancestor = Path.GetDirectoryName(ancestor))
                    Require((File.GetAttributes(ancestor) & FileAttributes.ReparsePoint) == 0);
                string referenced = $"ram-set-{set.GetProperty("invocation").GetGuid():N}";
                var entries = new List<(string Name, string Kind)>();
                foreach (string entry in Directory.EnumerateFileSystemEntries(workspace, "ram-set-*"))
                {
                    token.ThrowIfCancellationRequested();
                    if (entries.Count == 4096)
                        throw new InvalidDataException("RAM generation inventory exceeds its limit.");
                    string name = Path.GetFileName(entry);
                    FileAttributes attributes = File.GetAttributes(entry);
                    string kind = (attributes & FileAttributes.ReparsePoint) != 0 ? "ReparsePoint" :
                        (attributes & FileAttributes.Directory) != 0 ? "Directory" : "File";
                    entries.Add((name, kind));
                }
                string output = JsonSerializer.Serialize(new
                {
                    schema = "circuitweave.ram-generation-inventory/v1",
                    manifest = path, manifestSha256 = pin, snapshotConsistency = "NonAtomic",
                    entries = entries.OrderBy(item => item.Name, StringComparer.Ordinal)
                        .Select(item => new { name = item.Name, kind = item.Kind,
                            status = item.Name == referenced && item.Kind == "Directory" ? "ReferencedByPinnedManifest" : "Unknown" }).ToArray()
                });
                token.ThrowIfCancellationRequested();
                for (string? ancestor = workspace; ancestor is not null; ancestor = Path.GetDirectoryName(ancestor))
                    Require((File.GetAttributes(ancestor) & FileAttributes.ReparsePoint) == 0);
                Console.WriteLine(output);
                return 0;
            }
            if (compare)
            {
                string report = JsonSerializer.Serialize(new
                {
                    schema = "circuitweave.ram-variant-comparison/v1", status = "Compared",
                    manifest = path, manifestSha256 = pin, requestSha256 = request, snapshotSha256 = snapshot,
                    birSha256 = bir, birCheckpointSha256 = checkpoint,
                    variants = comparisons.Select(row => row.Report).ToArray(),
                    pareto = RamStructuralComparison.Pareto(comparisons.Select(row => row.Structural), token)
                }, Wire);
                token.ThrowIfCancellationRequested();
                Console.WriteLine(report);
                return 0;
            }
            string opened = JsonSerializer.Serialize(new
            {
                status = "Opened", manifest = path, manifestSha256 = pin, publication = set
            });
            token.ThrowIfCancellationRequested();
            Console.WriteLine(opened);
            return 0;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return 130;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException or JsonException or
            OverflowException or ArgumentException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { status = "Refused", message = error.Message }));
            return 1;
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }

    internal const string CurrentSchema = "circuitweave.ram-variant-set/v5";

    internal static void ValidatePending(string path, byte[] manifest, CancellationToken token)
    {
        Require(manifest.Length <= 8 * 1024 * 1024);
        using JsonDocument document = Parse(manifest);
        Require(Text(document.RootElement, "schema") == CurrentSchema);
        Validate(Path.GetDirectoryName(path)!, document.RootElement, true, token);
    }

    private static (string Request, string Snapshot, string Bir, string Checkpoint, List<ComparisonRow> Rows)
        Validate(string workspace, JsonElement set, bool compare, CancellationToken token, string? archiveOrigin = null)
    {
        bool current = Text(set, "schema") == CurrentSchema;
        Require(archiveOrigin is null || current);
        bool explicitList = Text(set, "schema") == "circuitweave.ram-variant-set/v4";
        bool singleCapacity = Text(set, "schema") == "circuitweave.ram-variant-set/v3";
        bool fixedCapacity = Text(set, "schema") == "circuitweave.ram-variant-set/v2";
        Require((current || explicitList || singleCapacity || fixedCapacity || Text(set, "schema") == "circuitweave.ram-variant-set/v1") &&
            Text(set, "publication") == "Committed" && Text(set, "status") == "CandidateOnly");
        string request = Pin(set, "requestSha256"), snapshot = Pin(set, "snapshotSha256");
        Guid invocation = set.GetProperty("invocation").GetGuid();
        if (current) Require(invocation != Guid.Empty);
        string generationName = $"ram-set-{invocation:N}";
        string generation = Path.Combine(workspace, generationName);
        string recordedGeneration = Path.Combine(archiveOrigin ?? workspace, generationName);
        JsonElement variants = set.GetProperty("variants");
        JsonElement publications = set.GetProperty("publications");
        RamCapacitySearch? search = current && set.GetProperty("capacitySearch") is { ValueKind: not JsonValueKind.Null } range
            ? Read<RamCapacitySearch>(range) : null;
        if (current || explicitList)
            Require(set.GetProperty("capacities").GetArrayLength() <= RamCapacitySearch.MaximumPairs);
        string[] capacities = current || explicitList
            ? set.GetProperty("capacities").EnumerateArray().Select(item => item.GetString()
                ?? throw new InvalidDataException("Missing RAM variant capacity.")).ToArray()
            : [singleCapacity ? Text(set, "capacity") : HardwareCompiler.DefaultRamVariantCapacity];
        Require(capacities.Length <= RamCapacitySearch.MaximumPairs);
        if (search is not null)
        {
            Require(search.Matches(capacities));
            if (search.Policies().Except(capacities, StringComparer.Ordinal).Any())
                Require(set.TryGetProperty("infeasible", out _));
        }
        if (current) Require(Text(set, "verification") == "NotRun");
        if (current && set.TryGetProperty("infeasible", out JsonElement refusals))
        {
            Require(refusals.GetArrayLength() <= RamCapacitySearch.MaximumPairs);
            RamInfeasibleSelection[] rejected = Read<RamInfeasibleSelection[]>(refusals);
            Require(rejected.All(r => r is { Required: null, Available: null, IsLowerBound: false } && !string.IsNullOrWhiteSpace(r.Reason)) &&
                rejected.Select(r => r.Selection).SequenceEqual(
                    search?.Policies().Except(capacities, StringComparer.Ordinal) ?? []));
        }
        string[] selections = current || explicitList || singleCapacity || fixedCapacity
            ? HardwareCompiler.RamVariantSelections(capacities, allowEmpty: search is not null).ToArray()
            : ["dedicated", "add,mul", "mul3"];
        HashSet<string> stagePins = new HashSet<string>(StringComparer.Ordinal);
        Require(selections.Length > 0 && variants.GetArrayLength() == selections.Length &&
            publications.GetArrayLength() == selections.Length);
        string bir = Pin(variants[0], "birSha256"), checkpoint = Pin(variants[0], "birCheckpointSha256");
        JsonElement? commonLoop = null;
        List<ComparisonRow> comparisons = new List<ComparisonRow>(selections.Length);
        for (int i = 0; i < selections.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            string selection = selections[i];
            JsonElement variant = variants[i];
            JsonElement publication = publications[i];
            Require(Text(variant, "selection") == selection && Pin(variant, "birSha256") == bir &&
                Pin(variant, "birCheckpointSha256") == checkpoint);
            string hwir = Pin(variant, "hwirSha256"), rtl = Pin(variant, "rtlSha256");
            string architecture = Pin(variant, "architectureCheckpointSha256"), physical = Pin(variant, "hwirCheckpointSha256");
            Require(stagePins.Add(architecture) && stagePins.Add(physical) &&
                architecture != checkpoint && physical != checkpoint);
            string variantDirectory = selection.Replace(',', '-');
            string folder = Path.Combine(generation, variantDirectory);
            string childPath = Path.Combine(folder, "studio.project.json");
            // The original root validates the recorded path. All reads use the local archive.
            Require(Text(publication, "publication") ==
                Path.Combine(recordedGeneration, variantDirectory, "studio.project.json"));
            if (current)
                Require(Text(publication, "schema") == CSharpHlsCompilationResult.SchemaV1 &&
                    Text(publication, "status") == "CandidateOnly" && Text(publication, "publicationStatus") == "CandidateOnly" &&
                    Text(publication, "verification") == "NotRun" && Text(publication, "policy") == "NotEstablished" &&
                    publication.GetProperty("independentlyVerified").ValueKind == JsonValueKind.False);
            Bind(publication, request, snapshot, hwir, rtl, checkRtl: false);
            foreach (string key in new[] { "companionSha256", "producerImageSha256", "producerSourceSnapshotSha256" })
                Require(Pin(publication, key) == Pin(set, key));
            byte[] childBytes = ReadPinned(childPath, Pin(publication, "manifestSha256"), 8 * 1024 * 1024, token);
            if (current)
                StudioSnapshotPublisher.VerifySnapshotIntegrityAsync(folder, childBytes, token).GetAwaiter().GetResult();
            using JsonDocument child = Parse(childBytes);
            Dictionary<string, JsonElement> inventory = Inventory(child.RootElement);
            Dictionary<string, JsonElement> reported = Inventory(publication);
            Require(inventory.Count == reported.Count);
            string prefix = "snapshots/" + Pin(publication, "studioSnapshot") + "/";
            if (current)
            {
                HashSet<string> paths = new(StringComparer.OrdinalIgnoreCase) { prefix + "studio.project.json" };
                long totalBytes = 0;
                foreach (JsonElement row in inventory.Values)
                {
                    token.ThrowIfCancellationRequested();
                    long length = Length(row);
                    // Current sets use StudioSnapshotPublisher's artifact and payload limits.
                    Require(length is > 0 and <= 32L * 1024 * 1024 &&
                        (totalBytes += length) <= 128L * 1024 * 1024 && paths.Add(Text(row, "relativePath")));
                }
            }
            Dictionary<string, byte[]> evidence = new Dictionary<string, byte[]>(StringComparer.Ordinal);
            foreach ((string? id, JsonElement row) in inventory)
            {
                Require(reported.TryGetValue(id, out JsonElement reference) &&
                    Text(row, "relativePath") == Text(reference, "relativePath") &&
                    Pin(row, "sha256") == Pin(reference, "sha256") && Length(row) == Length(reference));
                if (current)
                    Require(MatchesArtifactKind(id, row, reference));
                byte[] verified = VerifyArtifact(row);
                if (id is "ram-architecture-lineage" or "ram-allocation" or "ram-loop-bound" or
                    "transition-provenance" or "transition-design") evidence.Add(id, verified);
            }
            Require(Pin(inventory["transition-design"], "sha256") == hwir &&
                Pin(inventory["transition-rtl"], "sha256") == rtl);
            using JsonDocument lineage = Artifact("ram-architecture-lineage");
            using JsonDocument allocation = Artifact("ram-allocation");
            using JsonDocument loop = Artifact("ram-loop-bound");
            using JsonDocument provenance = Artifact("transition-provenance");
            JsonElement l = lineage.RootElement;
            JsonElement a = allocation.RootElement;
            JsonElement witness = loop.RootElement;
            string? opcode = selection == "dedicated" ? null : selection;
            JsonElement logicalLoop = witness.GetProperty("certificate").GetProperty("loop");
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
                    evidence["transition-design"], request, snapshot, bir, hwir, rtl, token));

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
                byte[] bytes = ReadSetBytes(Path.Combine(folder, relative), 64 * 1024 * 1024, token,
                    Pin(row, "sha256"), current ? length : null);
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
        JsonElement certificate, byte[] hwirBytes, string request, string snapshot, string bir, string hwir,
        string rtl, CancellationToken token)
    {
        RamAllocationPlan plan = Read<RamAllocationPlan>(allocation.GetProperty("allocation"));
        RamArchitectureMetrics metrics = Read<RamArchitectureMetrics>(variant.GetProperty("metrics"));
        RamControlBinding binding = Read<RamControlBinding>(certificate);
        RamStructuralRow measured = RamStructuralComparison.Open(selection, hwirBytes, request, snapshot, bir, hwir, rtl,
            plan, binding, token);
        Require(metrics == Read<RamArchitectureMetrics>(allocation.GetProperty("metrics")) &&
            metrics == measured.Metrics);
        TransactionFsmTiming transaction = measured.Timing;
        ImmutableArray<RamUnitReservation> reservations = measured.UnitReservations;
        if (allocation.TryGetProperty("unitReservations", out JsonElement publishedReservations))
            Require(JsonElement.DeepEquals(publishedReservations, JsonSerializer.SerializeToElement(reservations, Wire)));
        if (allocation.TryGetProperty("channelPools", out JsonElement pools))
            Require(JsonElement.DeepEquals(pools, JsonSerializer.SerializeToElement(plan.ChannelPools(), Wire)));
        int logicalBound = variant.GetProperty("logicalMaximumEnabledEdges").GetInt32();
        int physicalBound = variant.GetProperty("physicalMaximumEnabledEdges").GetInt32();
        Require(binding.Loop.MaximumEnabledEdges == logicalBound && transaction.MaximumEnabledEdges == physicalBound);

        if (allocation.TryGetProperty("executionMap", out JsonElement map))
        {
            RamExecutionMapV1 expected = new RamExecutionMapV1("circuitweave.ram-execution-map/v1",
                RamExecutionState.Describe(plan), physicalBound, transaction.ClockPort, transaction.EnablePort, true);
            Require(Text(certificate, "clock") == expected.Clock && Text(certificate, "enable") == expected.Enable &&
                JsonElement.DeepEquals(map, JsonSerializer.SerializeToElement(expected, Wire)));
        }
        if (allocation.TryGetProperty("multiCycleUnits", out JsonElement multi))
            Require(JsonElement.DeepEquals(multi, JsonSerializer.SerializeToElement(RamMultiCycleUnitV1.FromPlan(plan), Wire)));

        return new(measured, new
        {
            selection, architectureCheckpointSha256 = Pin(variant, "architectureCheckpointSha256"),
            hwirCheckpointSha256 = Pin(variant, "hwirCheckpointSha256"),
            hwirSha256 = hwir, rtlSha256 = Pin(variant, "rtlSha256"), metrics,
            measured.HwirNodes, measured.Muxes, measured.PhysicalPhases, measured.PhysicalOperators,
            transactionTiming = new
            {
                model = "VariableEnabledEdges",
                structuralMinimumEnabledEdges = transaction.MinimumEnabledEdges,
                maximumEnabledEdges = physicalBound,
                logicalMaximumEnabledEdges = logicalBound,
                measured.DeclaredInitiationIntervalCeilingEnabledEdges
            },
            measured.ChannelPools,
            unitReservations = reservations,
            sharedFunctionalUnits = plan.Units.Select(u => new
            {
                u.Id, opcode = u.Opcode ?? plan.Opcode, u.Width, u.Signed,
                timing = u.Timing
            }).ToArray()
        });
    }

    private sealed record ComparisonRow(RamStructuralRow Structural, object Report);

    private static void Bind(JsonElement row, string request, string snapshot, string hwir, string rtl, bool checkRtl = true) =>
        Require(Pin(row, "requestSha256") == request && Pin(row, "snapshotSha256") == snapshot &&
            Pin(row, "hwirSha256") == hwir && (!checkRtl || Pin(row, "rtlSha256") == rtl));

    private static Dictionary<string, JsonElement> Inventory(JsonElement value) =>
        value.GetProperty("artifacts").EnumerateArray().ToDictionary(a => Text(a, "id"), StringComparer.Ordinal);

    private static bool MatchesArtifactKind(string id, JsonElement manifestEntry, JsonElement reportedEntry)
    {
        string reportedKind = Text(reportedEntry, "kind");
        if (!Enum.TryParse(reportedKind, out StudioArtifactKind kind) || !Enum.IsDefined(kind) ||
            reportedKind != kind.ToString() ||
            Text(manifestEntry, "kind") != JsonNamingPolicy.CamelCase.ConvertName(reportedKind))
            return false;

        return id switch
        {
            "transition-design" => kind == StudioArtifactKind.HardwareIr,
            "transition-rtl" => kind == StudioArtifactKind.SystemVerilog,
            "ram-architecture-lineage" or "ram-allocation" or "ram-loop-bound" or "transition-provenance" =>
                kind == StudioArtifactKind.CandidateRunProvenance,
            _ => true
        };
    }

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

    internal static byte[] ReadPinned(string path, string pin, int maximum, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(pin);
        return ReadSetBytes(path, maximum, token, pin);
    }

    // Sample the length once. Growth between a bounds check and allocation
    // must not bypass the per-file limit, including on a shared Linux volume.
    internal static byte[] ReadSetBytes(string path, int maximum, CancellationToken token,
        string? expectedPin = null, long? expectedLength = null)
    {
        token.ThrowIfCancellationRequested();
        for (string? entry = path; entry is not null; entry = Path.GetDirectoryName(entry))
            Require((File.GetAttributes(entry) & FileAttributes.ReparsePoint) == 0);
        using FileStream stream = File.OpenRead(path);
        long length = stream.Length;
        Require(length > 0 && length <= maximum && (expectedLength is null || length == expectedLength));
        byte[] bytes = new byte[(int)length];
        using var hash = expectedPin is null ? null : IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        for (int offset = 0; offset < bytes.Length;)
        {
            token.ThrowIfCancellationRequested();
            int count = Math.Min(128 * 1024, bytes.Length - offset);
            stream.ReadExactly(bytes, offset, count);
            hash?.AppendData(bytes, offset, count);
            offset += count;
        }
        token.ThrowIfCancellationRequested();
        Require(stream.ReadByte() == -1 && stream.Length == length);
        if (hash is not null) Require(Convert.ToHexStringLower(hash.GetHashAndReset()) == expectedPin);
        token.ThrowIfCancellationRequested();
        return bytes;
    }

    private static void Require(bool condition)
    {
        if (!condition) throw new InvalidDataException("RAM variant set or lineage does not match its pins.");
    }
}
