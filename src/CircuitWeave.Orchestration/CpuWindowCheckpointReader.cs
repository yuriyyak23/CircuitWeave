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
            string? processSymbol = null;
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
                    if (hasFetchOnlyFrame)
                    {
                        string symbol = ReadProcessSymbol(retained.CanonicalBir);
                        processSymbol ??= symbol;
                        Require(processSymbol == symbol, $"STA ProcessOp symbol differs at {i}.");
                    }
                    Require(retained.EffectMap is { Length: > 0 } && frame.EffectMapSha256 == Sha(retained.EffectMap),
                        $"Effect map pin differs at {i}.");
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

    // The pinned memory-boundary v1 header carries the ProcessOp identity.
    // Decoding and checking the full typed body remains the frontend replay's job.
    private static string ReadProcessSymbol(byte[] bytes)
    {
        using var document = JsonDocument.Parse(bytes.AsMemory(),
            new JsonDocumentOptions { MaxDepth = 48, AllowDuplicateProperties = false });
        var root = document.RootElement;
        Require(root.ValueKind == JsonValueKind.Object &&
            root.TryGetProperty("schemaVersion", out var version) && version.ValueKind == JsonValueKind.Number &&
            version.TryGetInt32(out int schema) && schema == 1, "Unsupported retained STA BIR header.");
        string? symbol = root.TryGetProperty("exactSymbol", out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() : null;
        Require(IsMethodId(symbol), "Missing exact ProcessOp symbol in retained STA BIR.");
        return symbol!;
    }

    private static bool IsMethodId(string? symbol) =>
        symbol is { Length: > 2 } && symbol.StartsWith("M:", StringComparison.Ordinal) &&
        !symbol.Any(c => char.IsWhiteSpace(c) || char.IsControl(c));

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
