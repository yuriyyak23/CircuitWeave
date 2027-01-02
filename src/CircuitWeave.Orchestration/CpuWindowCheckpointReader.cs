using System.Collections.Immutable;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.HWIR;
using CircuitWeave.Verification;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Orchestration;

internal static class CpuWindowCheckpointReader
{
    internal static (CpuWindowCheckpoint Checkpoint, ImmutableArray<CpuWindowFrame> Observations,
        ImmutableArray<CpuWindowFrame> SharedObservations) Replay(CpuWindowCheckpoint checkpoint,
        CpuWindowCheckpointPins expected, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        try
        {
            Require(checkpoint is not null && expected is not null && checkpoint.Pins == expected &&
                expected.AttemptId != Guid.Empty && expected.Dedicated is not null && expected.Shared is not null &&
                expected.Dedicated.Invocation != Guid.Empty && expected.Shared.Invocation != Guid.Empty &&
                expected.Dedicated.Invocation != expected.Shared.Invocation &&
                Digest(expected.RequestSha256) && Digest(expected.SnapshotSha256) &&
                Digest(expected.BindingSha256) && Digest(expected.ExpectationSha256) &&
                Digest(expected.InitialImageSha256) && Digest(expected.Dedicated.HwirSha256) &&
                Digest(expected.Dedicated.RtlSha256) && Digest(expected.Shared.HwirSha256) &&
                Digest(expected.Shared.RtlSha256), "Independent checkpoint pins differ.");
            Require(checkpoint.InitialImage is { Length: 65536 } &&
                checkpoint.StepSource is { Length: > 0 and <= 16777216 } &&
                !checkpoint.Frames.IsDefault && checkpoint.Frames.Length is >= 2 and <= 64,
                "Invalid image, source or frame count.");

            static byte[] FreezeBytes(byte[]? bytes, int limit)
            {
                Require(bytes is { Length: > 0 } && bytes.Length <= limit, "Invalid retained artifact length.");
                return bytes!.ToArray();
            }

            var image = checkpoint.InitialImage.ToArray();
            var source = checkpoint.StepSource.ToArray();
            string sourceSha = Sha(source);
            Require(Sha(image) == expected.InitialImageSha256, "Initial image pin differs.");
            var frames = checkpoint.Frames.Select(frame =>
            {
                token.ThrowIfCancellationRequested();
                Require(frame is not null, "Missing retained frame.");
                return new CpuWindowRetainedFrame(FreezeBytes(frame.CanonicalBir, 16777216),
                    frame.EffectMap is null ? null : FreezeBytes(frame.EffectMap, 65536));
            }).ToImmutableArray();

            CpuWindowRetainedVariant FreezeVariant(CpuWindowRetainedVariant? variant, CpuWindowVariantPins pins)
            {
                Require(variant?.Plan is not null, "Missing retained variant.");
                var hwir = FreezeBytes(variant!.Hwir, 8388608);
                var rtl = FreezeBytes(variant.Rtl, 8388608);
                Require(Sha(hwir) == pins.HwirSha256 && Sha(rtl) == pins.RtlSha256, "Hardware artifact pin differs.");
                var plan = variant.Plan;
                Require(plan.AttemptId == expected.AttemptId && plan.BindingSha256 == expected.BindingSha256 &&
                    !plan.Frames.IsDefault && plan.Frames.Length == frames.Length &&
                    CpuWindowPlan.ExpectationDigest(plan.AttemptId, plan.Frames) == expected.ExpectationSha256,
                    "Variant attempt, binding or expectation differs.");
                return variant with { Hwir = hwir, Rtl = rtl };
            }

            var dedicated = FreezeVariant(checkpoint.Dedicated, expected.Dedicated);
            var shared = FreezeVariant(checkpoint.Shared, expected.Shared);
            RequireSharedCalendar(dedicated.Plan.ReserveSingleAdder(token), shared.Plan, token);

            var a = ClockedStateEvaluator.Open(dedicated.Hwir, expected.Dedicated.HwirSha256, token);
            var b = ClockedStateEvaluator.Open(shared.Hwir, expected.Shared.HwirSha256, token);
            Require(a.SemanticId == dedicated.Plan.SemanticId && b.SemanticId == shared.Plan.SemanticId,
                "HWIR semantic identity differs from its plan.");

            static HwValidatedDesign ValidateDesign(byte[] bytes, CancellationToken ct)
            {
                var design = new CanonicalHwirSerializer().Deserialize(bytes);
                var validation = new FailClosedHardwareIrValidator().Validate(design, ct);
                Require(validation.Accepted && validation.Validated is not null, "Strict HWIR validation refused.");
                return validation.Validated!;
            }
            var entry = dedicated.Plan.Schedules[0]!;
            int Slot(string id) => entry.Certificate.Assignments.Single(row => row.OperationId == id).StartCycle;
            var delayedAddressIssue = entry.Problem.Operations.Single(op => op.Id == "sta.form-address").ResultLatencyCycles == 2
                ? (int?)Slot("sta.form-address") : null;
            CpuWindowTopology.RequireDistinct(ValidateDesign(dedicated.Hwir, token), ValidateDesign(shared.Hwir, token),
                token, dedicated.Plan.OperandAddress is not null, delayedAddressIssue,
                dedicated.Plan.OperandAddress?.ResultLatencyCycles == 2 ? (Slot("sta.read-low") - 2, Slot("sta.read-high") - 2) : null,
                dedicated.Plan.UsesEarlyOperandAddress(), entry.IsNextPcOverlapped(),
                dedicated.Plan.CmaComplement is { } complement
                    ? CpuWindowSchedule.CmaRetirementCycle(entry, complement) : null);

            byte[] memory = image.ToArray();
            string? stepSymbol = entry.Problem.BirIntent?.ExactSymbol;
            bool hasFetchOnlyFrame = dedicated.Plan.Frames.Any(frame => frame.Write is null && !frame.IsCma());
            bool hasCmaFrame = dedicated.Plan.Frames.Any(frame => frame.IsCma());
            string? processSymbol = null;
            string? sourceRegion = null;
            FetchOrigin? fetchOrigin = null;
            byte[]? firstFetchBir = null;
            var oracle = ImmutableArray.CreateBuilder<CpuWindowFrame>(frames.Length);
            for (int i = 0; i < frames.Length; i++)
            {
                token.ThrowIfCancellationRequested();
                var frame = dedicated.Plan.Frames[i];
                var retained = frames[i];
                string birSha = Sha(retained.CanonicalBir);
                string initialSha = Sha(memory);
                Require(frame.SourceSha256 == sourceSha && frame.CanonicalBirSha256 == birSha &&
                    frame.InitialImageSha256 == initialSha, $"Source, BIR or image pin differs at {i}.");
                if (i > 0)
                {
                    var previous = oracle[i - 1];
                    Require(frame.ProgramCounter == previous.NextPc &&
                        frame.Accumulator == (previous.NextAccumulator ?? previous.Accumulator),
                        $"Architectural state differs at {i}.");
                }
                if (frame.Write is not null)
                {
                    Require(dedicated.Plan.Schedules[i]?.Problem.BirIntent?.ExactSymbol == stepSymbol &&
                        !string.IsNullOrWhiteSpace(stepSymbol), $"STA Step symbol differs at {i}.");
                    if (hasFetchOnlyFrame || hasCmaFrame)
                    {
                        var (symbol, origin) = ReadStaHeader(retained.CanonicalBir, hasCmaFrame);
                        processSymbol ??= symbol;
                        fetchOrigin ??= origin;
                        Require(processSymbol == symbol && fetchOrigin == origin,
                            $"STA ProcessOp symbol or fetch origin differs at {i}.");
                    }
                    Require(retained.EffectMap is { Length: > 0 } && frame.EffectMapSha256 == Sha(retained.EffectMap),
                        $"Effect map pin differs at {i}.");
                    if (hasCmaFrame)
                    {
                        string region = ReadStaSourceRegion(retained.EffectMap!);
                        sourceRegion ??= region;
                        Require(sourceRegion == region, $"STA source memory region differs at {i}.");
                    }
                    var result = PinnedStaOracle.Evaluate(expected.AttemptId, retained.CanonicalBir, birSha,
                        memory, initialSha, frame.ProgramCounter, frame.Accumulator,
                        source, sourceSha, retained.EffectMap!, frame.EffectMapSha256!, token);
                    if (i == 0) ClockedStaReplay.RequireSemVector(result, initialSha);
                    oracle.Add(new CpuWindowFrame(expected.AttemptId, i, result.ProgramCounter, result.Accumulator,
                        initialSha, result.ResultImageSha256, result.NextPc, result.Cycles, result.Reads,
                        result.Write, sourceSha, birSha, frame.EffectMapSha256));
                    memory[result.Write.Address] = result.Write.Value;
                }
                else if (memory[frame.ProgramCounter] == 0x2F)
                {
                    Require(i > 0 && dedicated.Plan.CmaComplement is not null && frame.IsCma() &&
                        retained.EffectMap is null && frame.EffectMapSha256 is null, $"Invalid CMA at {i}.");
                    Require(sourceRegion is not null && fetchOrigin is not null,
                        "Missing STA source memory region or fetch origin for CMA.");
                    RequireCmaMemoryBir(retained.CanonicalBir, stepSymbol!, sourceRegion!, fetchOrigin!, memory, token);
                    // Architectural replay is independent of the typed BIR replay at the CLI boundary.
                    oracle.Add(new CpuWindowFrame(expected.AttemptId, i, frame.ProgramCounter, frame.Accumulator,
                        initialSha, initialSha, unchecked((ushort)(frame.ProgramCounter + 1)), 4,
                        [new StaOracleRead(frame.ProgramCounter, 0x2F)], null, sourceSha, birSha, null)
                    { NextAccumulator = unchecked((byte)~frame.Accumulator) });
                }
                else
                {
                    Require(i > 0 && retained.EffectMap is null && frame.EffectMapSha256 is null &&
                        memory[frame.ProgramCounter] == 0, $"Invalid NOP at {i}.");
                    Require(processSymbol is not null, "Missing ProcessOp identity from a preceding STA frame.");
                    RequireFetchBir(retained.CanonicalBir, sourceSha, stepSymbol!, processSymbol);
                    firstFetchBir ??= retained.CanonicalBir;
                    Require(firstFetchBir.AsSpan().SequenceEqual(retained.CanonicalBir),
                        $"Fetch-only BIR identity differs across NOP frames at {i}.");
                    oracle.Add(new CpuWindowFrame(expected.AttemptId, i, frame.ProgramCounter, frame.Accumulator,
                        initialSha, initialSha, unchecked((ushort)(frame.ProgramCounter + 1)), 4,
                        ImmutableArray.Create(new StaOracleRead(frame.ProgramCounter, 0)), null, sourceSha, birSha, null));
                }
            }

            var independent = oracle.MoveToImmutable();
            string digest = CpuWindowPlan.ExpectationDigest(expected.AttemptId, independent);
            Require(digest == expected.ExpectationSha256 &&
                CpuWindowPlan.ExpectationDigest(expected.AttemptId, dedicated.Plan.Frames) == digest &&
                CpuWindowPlan.ExpectationDigest(expected.AttemptId, shared.Plan.Frames) == digest,
                "Retained expectation differs from independent architectural replay.");
            var observedA = CpuWindowBusReplay.Observe(a, dedicated.Plan, image, token);
            var observedB = CpuWindowBusReplay.Observe(b, shared.Plan, image, token);
            Require(CpuWindowPlan.ExpectationDigest(expected.AttemptId, observedA) == digest &&
                CpuWindowPlan.ExpectationDigest(expected.AttemptId, observedB) == digest,
                "Observed bus trace differs from independent architectural replay.");
            token.ThrowIfCancellationRequested();
            return (checkpoint with { InitialImage = image, StepSource = source, Frames = frames,
                Dedicated = dedicated, Shared = shared }, observedA, observedB);
        }
        catch (OperationCanceledException) { throw; }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is VerificationRefusal or ArgumentException or FormatException or JsonException or
            InvalidOperationException or OverflowException or KeyNotFoundException)
        {
            throw new InvalidDataException("CPU window checkpoint replay refused.", ex);
        }
    }

    private static void RequireSharedCalendar(CpuWindowPlan rebuilt, CpuWindowPlan retained, CancellationToken token)
    {
        Require(rebuilt.SemanticId == retained.SemanticId &&
            rebuilt.OperandAddress == retained.OperandAddress && rebuilt.CmaComplement == retained.CmaComplement &&
            rebuilt.Schedules.Length == retained.Schedules.Length,
            "Shared plan differs from the independently reconstructed reservation.");
        for (int i = 0; i < rebuilt.Schedules.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var expected = rebuilt.Schedules[i];
            var actual = retained.Schedules[i];
            if (expected is null && actual is null) continue;
            Require(expected is not null && actual is not null &&
                expected.RetirementCycle == actual.RetirementCycle &&
                expected.Problem.ComputeDigest(token) == actual.Problem.ComputeDigest(token) &&
                expected.Certificate.BirIntentDigest == actual.Certificate.BirIntentDigest &&
                expected.Certificate.Assignments.SequenceEqual(actual.Certificate.Assignments) &&
                expected.Calendar.SequenceEqual(actual.Calendar),
                $"Shared frame {i} calendar differs from the independently reconstructed reservation.");
        }
    }

    private static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static bool Digest(string? value) => value is { Length: 64 } && value.All(char.IsAsciiHexDigitLower);

    private sealed record FetchOrigin(string Path, int Start, int Length, string SourceSha256);

    // Both supported STA boundaries carry the ProcessOp identity. Mixed CMA
    // windows also need the opcode-fetch origin written by the v3 producer.
    private static (string Symbol, FetchOrigin? Origin) ReadStaHeader(byte[] bytes, bool requireFetchOrigin)
    {
        using var document = JsonDocument.Parse(bytes.AsMemory(),
            new JsonDocumentOptions { MaxDepth = 48, AllowDuplicateProperties = false });
        var root = document.RootElement;
        Require(root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("schemaVersion", out var version) && version.ValueKind == JsonValueKind.Number &&
            version.TryGetInt32(out int schema) && (requireFetchOrigin ? schema == 3 : schema is 1 or 3),
            "Unsupported retained STA BIR header.");
        string? symbol = root.TryGetProperty("exactSymbol", out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
        Require(IsMethodId(symbol), "Missing exact ProcessOp symbol in retained STA BIR.");
        if (!requireFetchOrigin) return (symbol!, null);
        var operations = root.GetProperty("memoryOperations");
        Require(operations.GetArrayLength() > 0, "Missing retained STA opcode fetch.");
        var fetch = operations[0];
        Require(fetch.GetProperty("kind").GetString() == "read" && fetch.GetProperty("order").GetInt32() == 1 &&
            fetch.GetProperty("resultValueId").GetString() == "step.opcode", "Invalid retained STA opcode fetch.");
        return (symbol!, ReadFetchOrigin(fetch));
    }

    private static FetchOrigin ReadFetchOrigin(JsonElement fetch)
    {
        var origin = fetch.GetProperty("origin");
        string? path = origin.GetProperty("path").GetString();
        int start = origin.GetProperty("start").GetInt32();
        int length = origin.GetProperty("length").GetInt32();
        string? sha = origin.GetProperty("sourceSha256").GetString();
        Require(!string.IsNullOrWhiteSpace(path) && start >= 0 && length > 0 && Digest(sha),
            "Invalid retained opcode fetch origin.");
        return new(path!, start, length, sha!);
    }

    private static bool IsMethodId(string? symbol) =>
        symbol is { Length: > 2 } && symbol.StartsWith("M:", StringComparison.Ordinal) &&
        !symbol.Any(c => char.IsWhiteSpace(c) || char.IsControl(c));

    private static string ReadStaSourceRegion(byte[] effectMap)
    {
        using var document = JsonDocument.Parse(effectMap,
            new JsonDocumentOptions { MaxDepth = 8, AllowDuplicateProperties = false });
        string? region = document.RootElement.GetProperty("sourceRegionId").GetString();
        int separator = region?.LastIndexOf('@') ?? -1;
        Require(separator > 2 && region!.StartsWith("F:", StringComparison.Ordinal) &&
            Digest(region[(separator + 1)..]), "Invalid STA source memory region.");
        return region!;
    }

    // Store can independently check the source-bound header and unchanged
    // memory version without depending on the Roslyn typed BIR decoder.
    private static void RequireCmaMemoryBir(byte[] bytes, string stepSymbol, string sourceRegion,
        FetchOrigin fetchOrigin, byte[] image, CancellationToken token)
    {
        using var document = JsonDocument.Parse(bytes.AsMemory(),
            new JsonDocumentOptions { MaxDepth = 48, AllowDuplicateProperties = false });
        var root = document.RootElement;
        Require(root.ValueKind == JsonValueKind.Object && root.GetProperty("schemaVersion").GetInt32() == 3 &&
            IsMethodId(stepSymbol) && root.GetProperty("exactSymbol").GetString() == stepSymbol &&
            Digest(root.GetProperty("semanticTextSha256").GetString()), "Invalid CMA BIR header.");

        var targets = root.GetProperty("memoryTargets");
        Require(targets.GetArrayLength() == 1, "CMA requires one memory target.");
        var memory = targets[0];
        string? backing = memory.GetProperty("backingRegionId").GetString();
        int fieldSeparator = backing?.IndexOf('/') ?? -1;
        const string parameterPrefix = "parameter:0:";
        Require(fieldSeparator > parameterPrefix.Length && backing!.StartsWith(parameterPrefix, StringComparison.Ordinal) &&
            backing.AsSpan(fieldSeparator + 1).SequenceEqual(sourceRegion.AsSpan(0, sourceRegion.LastIndexOf('@'))),
            "CMA backing field differs from the STA source memory region.");
        Require(memory.GetProperty("id").GetString() == "memory" &&
            memory.GetProperty("elementCount").GetInt32() == image.Length &&
            memory.GetProperty("elementOffset").GetInt32() == 0 &&
            memory.GetProperty("currentVersion").GetInt32() == 0,
            "CMA retained memory target differs.");
        var elements = memory.GetProperty("initialElements");
        Require(elements.GetArrayLength() == image.Length, "CMA retained memory length differs.");
        int index = 0;
        foreach (var element in elements.EnumerateArray())
        {
            if ((index & 511) == 0) token.ThrowIfCancellationRequested();
            Require(element.GetString() == image[index].ToString("x16", System.Globalization.CultureInfo.InvariantCulture),
                $"CMA retained image differs at byte {index}.");
            index++;
        }

        var operations = root.GetProperty("memoryOperations");
        Require(operations.GetArrayLength() == 1, "CMA requires a single memory read.");
        var read = operations[0];
        Require(read.GetProperty("kind").GetString() == "read" &&
            read.GetProperty("order").GetInt32() == 1 &&
            read.GetProperty("blockId").GetString() == "entry" && read.GetProperty("targetId").GetString() == "memory" &&
            read.GetProperty("indexValueId").GetString() == "pc" && read.GetProperty("inputVersion").GetInt32() == 0 &&
            read.GetProperty("resultValueId").GetString() == "opcode" &&
            read.GetProperty("outputVersion").ValueKind == JsonValueKind.Null &&
            read.GetProperty("valueId").ValueKind == JsonValueKind.Null &&
            read.GetProperty("guardValueId").ValueKind == JsonValueKind.Null &&
            read.GetProperty("holdValueId").ValueKind == JsonValueKind.Null,
            "CMA retained fetch or memory effect differs.");
        Require(ReadFetchOrigin(read) == fetchOrigin, "CMA opcode fetch origin differs from retained STA.");
        Require(root.GetProperty("memoryPhis").GetArrayLength() == 0, "CMA memory cannot merge versions.");
        var identities = root.GetProperty("memoryVersionIdentities");
        Require(identities.GetArrayLength() == 1 &&
            identities[0].GetProperty("targetId").GetString() == "memory" &&
            identities[0].GetProperty("version").GetInt32() == 0 &&
            identities[0].GetProperty("sourceVersionId").GetString() == "mem_v0",
            "CMA retained memory identity differs.");
        var versions = root.GetProperty("memoryBlockVersions");
        Require(versions.GetArrayLength() == 1 && versions[0].GetProperty("blockId").GetString() == "entry" &&
            versions[0].GetProperty("targetId").GetString() == "memory" &&
            versions[0].GetProperty("entryVersion").GetInt32() == 0 &&
            versions[0].GetProperty("exitVersion").GetInt32() == 0, "CMA retained memory version changed.");
        RequireCmaStateCommits(root);
    }

    // The architectural oracle requires exactly two writes in this order.
    // Check their retained storage and selector identities before bus replay.
    private static void RequireCmaStateCommits(JsonElement root)
    {
        const string pc = "cpu.Registers.ProgramCounter";
        const string accumulator = "cpu.Registers.A";
        static bool Scalar(JsonElement type, string clrType, int width) =>
            type.GetProperty("clrType").GetString() == clrType &&
            type.GetProperty("width").GetInt32() == width &&
            !type.GetProperty("isSigned").GetBoolean() && !type.GetProperty("isBoolean").GetBoolean();
        static bool Target(JsonElement target, string id, string clrType, int width) =>
            target.GetProperty("id").GetString() == id && target.GetProperty("currentVersion").GetInt32() == 0 &&
            !target.TryGetProperty("initialBits", out _) && Scalar(target.GetProperty("type"), clrType, width);
        static bool Selector(JsonElement selector, int ordinal, string value, int? order) =>
            selector.GetProperty("resultOrdinal").GetInt32() == ordinal &&
            selector.GetProperty("blockId").GetString() == "entry" &&
            selector.GetProperty("value").GetString() == value &&
            (order is null ? selector.GetProperty("effectOrder").ValueKind == JsonValueKind.Null :
                selector.GetProperty("effectOrder").GetInt32() == order.Value);

        static bool Commit(JsonElement commit, string id, string clrType, int width,
            string input, int readOrder, int ordinal, string output, int writeOrder)
        {
            var reads = commit.GetProperty("reads");
            var write = commit.GetProperty("write");
            var incoming = write.GetProperty("incoming");
            return Target(commit.GetProperty("target"), id, clrType, width) &&
                reads.GetArrayLength() == 1 && reads[0].GetProperty("state").GetString() == id &&
                reads[0].GetProperty("version").GetInt32() == 0 &&
                reads[0].GetProperty("value").GetString() == input &&
                reads[0].GetProperty("effectOrder").GetInt32() == readOrder &&
                Scalar(reads[0].GetProperty("type"), clrType, width) &&
                write.GetProperty("state").GetString() == id && write.GetProperty("version").GetInt32() == 1 &&
                Scalar(write.GetProperty("type"), clrType, width) &&
                incoming.GetArrayLength() == 1 && Selector(incoming[0], ordinal, output, writeOrder);
        }

        var targets = root.GetProperty("stateTargets");
        var commits = root.GetProperty("stateCommits");
        var selectors = root.GetProperty("selectors");
        Require(targets.GetArrayLength() == 2 && Target(targets[0], pc, "ushort", 16) &&
            Target(targets[1], accumulator, "byte", 8) &&
            commits.GetArrayLength() == 2 &&
            Commit(commits[0], accumulator, "byte", 8, "a", 2, 2, "a.next", 7) &&
            Commit(commits[1], pc, "ushort", 16, "pc", 0, 1, "pc.next", 8) &&
            selectors.GetArrayLength() == 4 &&
            Selector(selectors[0], 0, "cycles", null) && Selector(selectors[1], 1, "pc.next", 8) &&
            Selector(selectors[2], 2, "a.next", 7) && Selector(selectors[3], 3, "opcode", null),
            "CMA retained state commits or result selectors differ.");
    }

    private static void RequireFetchBir(byte[] bytes, string sourceSha, string stepSymbol, string processSymbol)
    {
        string text = Encoding.UTF8.GetString(bytes);
        string[] lines = text.Split('\n');
        Require(Encoding.UTF8.GetBytes(text).AsSpan().SequenceEqual(bytes) && lines.Length == 11 &&
            lines[0] == "circuitweave.fetch-only-bir/v1" && lines[1] == "opcode=0" &&
            lines[2] == "fetch=1" && lines[3] == "write=0" && lines[4] == "pc_delta=1" &&
            lines[5] == "cycles=4" && IsMethodId(stepSymbol) && lines[6] == "step=" + stepSymbol &&
            lines[7] == "process=" + processSymbol &&
            lines[8].StartsWith("nop=", StringComparison.Ordinal) && IsMethodId(lines[8][4..]) &&
            lines[9] == "source=" + sourceSha && lines[10] == "" && !text.Contains('\r'),
            "Fetch-only BIR is noncanonical or has a different source.");
    }

    private static void Require([DoesNotReturnIf(false)] bool condition, string reason)
    {
        if (!condition) throw new InvalidDataException("CPU window checkpoint replay: " + reason);
    }
}
