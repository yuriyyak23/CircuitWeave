using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;
using CircuitWeave.Verification;

namespace CircuitWeave.Verification.IndependentLadder;

/// <summary>Replays the pinned normal STA instruction against a bounded clocked HWIR graph.</summary>
public static class ClockedStaReplay
{
    private const string TickSourceSha256 = "0b06884749885d6f51b7b16bc139e826696e5f9fae07f45c8a6f1e11ffe6e960";
    private const string TickDocumentationId = "M:emu8080.Core.ClockedCpuExecute.Tick(emu8080.Core.ClockedCpuState@,System.Boolean,System.Boolean,System.Byte,System.Boolean,System.Byte,System.Boolean,System.UInt16,System.Boolean,System.Byte,System.Boolean,System.Byte)";
    private static readonly string ExpectedTickIdentity = Convert.ToHexStringLower(
        SHA256.HashData(Encoding.UTF8.GetBytes(TickSourceSha256 + "\n" + TickDocumentationId)));

    private static readonly string[] StateFields =
    [
        "InstructionScratch", "Registers", "ProgramCounter", "StackPointer", "Opcode",
        "PendingBusRegister", "BusWriteData", "BusAddress", "ReadPending", "OpcodeValid",
        "DiscardRead", "Halted", "InstructionActive", "BusRequestValid", "BusWrite",
        "InterruptState"
    ];

    /// <summary>Observe one complete, normal STA transaction with pre-edge bus handshakes.</summary>
    public static ClockedStaReplayResult Observe(ClockedStateEvaluator evaluator,
        ClockedStaReplayInputs inputs, PinnedStaOracleResult expected,
        ReadOnlyMemory<byte> initialImage, CancellationToken token = default)
    {
        byte[] image = Prepare(evaluator, inputs, expected, initialImage, token);
        string imageSha = Convert.ToHexStringLower(SHA256.HashData(image));
        RequireSemVector(expected, imageSha);
        return ReplayEdges(evaluator, inputs, expected, image, imageSha, null, token);
    }

    /// <summary>Continue from an explicitly supplied retired state on the same attempt.</summary>
    internal static ClockedStaReplayResult Continue(ClockedStateEvaluator evaluator,
        ClockedStaReplayInputs inputs, PinnedStaOracleResult expected, ReadOnlyMemory<byte> initialImage,
        ImmutableDictionary<string, ulong> retiredState, CancellationToken token = default)
    {
        byte[] image = Prepare(evaluator, inputs, expected, initialImage, token);
        string imageSha = Convert.ToHexStringLower(SHA256.HashData(image));
        RequireContinuationExpectation(expected, image, imageSha);
        ValidateRetiredState(evaluator, inputs, expected, retiredState);
        return ReplayEdges(evaluator, inputs, expected, image, imageSha, retiredState, token);
    }

    private static byte[] Prepare(ClockedStateEvaluator evaluator, ClockedStaReplayInputs inputs,
        PinnedStaOracleResult expected, ReadOnlyMemory<byte> initialImage, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(expected);
        return Prepare(evaluator, inputs, expected.AttemptId, initialImage, token);
    }

    private static byte[] Prepare(ClockedStateEvaluator evaluator, ClockedStaReplayInputs inputs,
        Guid attemptId, ReadOnlyMemory<byte> initialImage, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(evaluator);
        if (inputs is null || inputs.AttemptId == Guid.Empty ||
            inputs.AttemptId != attemptId || !ValidDigest(inputs.HwirSha256) ||
            !string.Equals(inputs.HwirSha256, evaluator.HwirSha256, StringComparison.Ordinal) ||
            !string.Equals(inputs.TickSourceSha256, TickSourceSha256, StringComparison.Ordinal) ||
            !string.Equals(evaluator.Origin.IdentityDigest, ExpectedTickIdentity, StringComparison.Ordinal) ||
            evaluator.Origin.Role != HwSourceRole.Primary ||
            !string.Equals(evaluator.Origin.Path.Replace('\\', '/'), "ClockedCpuExecute.cs", StringComparison.Ordinal) ||
            !string.Equals(evaluator.Origin.Type, "emu8080.Core.ClockedCpuExecute", StringComparison.Ordinal) ||
            !string.Equals(evaluator.Origin.Member, "Tick", StringComparison.Ordinal))
            Refuse("HWV1022", "STA attempt, HWIR pin, or exact Tick source identity is not bound.");
        if (initialImage.Length != 65_536)
            Refuse("HWV1022", "STA initial image must contain exactly 65536 bytes.");
        if (inputs.FetchReady.IsDefault || inputs.MemoryReady.IsDefault ||
            inputs.FetchReady.Length is < 1 or > 256 || inputs.MemoryReady.Length != inputs.FetchReady.Length)
            Refuse("HWV1022", "Fetch and memory readiness vectors must have equal lengths from 1 through 256.");

        token.ThrowIfCancellationRequested();
        byte[] image = initialImage.ToArray();
        ValidateInterface(evaluator);
        return image;
    }

    /// <summary>Observe one exact 00 NOP from the initial or previous retired state.</summary>
    internal static (ImmutableDictionary<string, ulong> FinalState, ImmutableArray<ClockedStaBusSample> Bus,
        int EnabledEdges) ContinueNop(ClockedStateEvaluator evaluator, ClockedStaReplayInputs inputs,
        CpuWindowFrame expected, ReadOnlyMemory<byte> initialImage,
        ImmutableDictionary<string, ulong>? retiredState, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(expected);
        byte[] image = Prepare(evaluator, inputs, expected.AttemptId, initialImage, token);
        string imageSha = Convert.ToHexStringLower(SHA256.HashData(image));
        if (expected.Ordinal < 0 || !ValidDigest(expected.SourceSha256) || !ValidDigest(expected.CanonicalBirSha256) ||
            (expected.EffectMapSha256 is not null && !ValidDigest(expected.EffectMapSha256)) ||
            !ValidDigest(expected.InitialImageSha256) || imageSha != expected.InitialImageSha256 ||
            !ValidDigest(expected.ResultImageSha256) || expected.ResultImageSha256 != imageSha ||
            expected.Cycles != 4 || expected.NextPc != unchecked((ushort)(expected.ProgramCounter + 1)) ||
            expected.Reads.IsDefault || expected.Reads.Length != 1 ||
            expected.Reads[0] != new StaOracleRead(expected.ProgramCounter, 0) || expected.Write is not null ||
            image[expected.ProgramCounter] != 0 || (byte)(inputs.Registers >> 56) != expected.Accumulator)
            Refuse("HWV1022", "NOP expectation differs from the pinned image or input state.");

        if (retiredState is not null)
            ValidateRetiredState(evaluator, inputs, expected.ProgramCounter, expected.Accumulator, retiredState);
        var state = ImmutableDictionary.CreateBuilder<string, ulong>(StringComparer.Ordinal);
        foreach (string field in StateFields)
            state.Add(Port(field), field switch
            {
                "Registers" => inputs.Registers,
                "ProgramCounter" => expected.ProgramCounter,
                "StackPointer" => inputs.StackPointer,
                _ => 0UL
            });
        var initial = retiredState ?? state.ToImmutable();
        var current = initial;
        var bus = ImmutableArray.CreateBuilder<ClockedStaBusSample>();
        bool fetched = false;
        for (int i = 0; i < inputs.FetchReady.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            bool pending = Bit(current, "ReadPending");
            if (Bit(current, "InstructionActive") || Bit(current, "BusRequestValid") ||
                Bit(current, "DiscardRead") || Bit(current, "Halted") || Get(current, "InterruptState") != 0 ||
                (pending && (fetched || Get(current, "BusAddress") != expected.ProgramCounter)))
                Refuse("HWV1023", "NOP issued an unexpected request or changed its pending fetch.");
            bool handshake = pending && inputs.FetchReady[i];
            if (pending)
                bus.Add(new(i, true, false, false, (ushort)Get(current, "BusAddress"), 0, handshake));
            if (handshake) fetched = true;
            var sampled = MakeInputs(evaluator, inputs.MemoryReady[i], handshake, 0, 0);
            ImmutableDictionary<string, ulong> next;
            try { next = evaluator.Evaluate(current, sampled, enabled: true, reset: false, token); }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or InvalidOperationException)
            { throw new VerificationRefusal("HWV1023", "Clocked HWIR edge evaluation refused: " + e.Message); }
            if (pending && !handshake && (!Bit(next, "ReadPending") || Get(next, "BusAddress") != expected.ProgramCounter))
                Refuse("HWV1023", "NOP fetch was not held across a stall.");
            bool execute = fetched && Bit(current, "OpcodeValid");
            if (execute)
            {
                if (Get(current, "Opcode") != 0 || Get(next, "PendingBusRegister") != 0x44 ||
                    Get(next, "ProgramCounter") != expected.NextPc || Get(next, "Registers") != inputs.Registers ||
                    Get(next, "StackPointer") != inputs.StackPointer ||
                    Get(next, "InstructionScratch") != Get(initial, "InstructionScratch") ||
                    Get(next, "BusWriteData") != Get(initial, "BusWriteData") ||
                    Get(next, "BusWrite") != Get(initial, "BusWrite") ||
                    Get(next, "BusAddress") != expected.ProgramCounter || Bit(next, "ReadPending") ||
                    Bit(next, "OpcodeValid") || Bit(next, "InstructionActive") || Bit(next, "BusRequestValid") ||
                    Bit(next, "DiscardRead") || Bit(next, "Halted") || Get(next, "InterruptState") != 0)
                    Refuse("HWV1023", "NOP retirement differs from its pinned state transition.");
                return (next, bus.ToImmutable(), i + 1);
            }
            current = next;
        }
        throw new VerificationRefusal("HWV1023", "Bounded readiness calendar ended before NOP retirement.");
    }

    private static void RequireContinuationExpectation(PinnedStaOracleResult expected, byte[] image, string imageSha)
    {
        if (!ValidDigest(expected.InitialImageSha256) || imageSha != expected.InitialImageSha256 ||
            !ValidDigest(expected.ResultImageSha256) || !ValidDigest(expected.CanonicalBirSha256) ||
            !ValidDigest(expected.SourceSha256) || !ValidDigest(expected.EffectMapSha256) ||
            expected.Cycles != 13 || expected.NextPc != unchecked((ushort)(expected.ProgramCounter + 3)) ||
            expected.Reads.IsDefault || expected.Reads.Length != 3 || expected.Reads.Any(r => r is null) ||
            expected.Write is null)
            Refuse("HWV1022", "Continuation expectation or artifact pins are incomplete.");
        ushort low = unchecked((ushort)(expected.ProgramCounter + 1));
        ushort high = unchecked((ushort)(expected.ProgramCounter + 2));
        if (image[expected.ProgramCounter] != 0x32 ||
            expected.Reads[0] != new StaOracleRead(expected.ProgramCounter, 0x32) ||
            expected.Reads[1] != new StaOracleRead(low, image[low]) ||
            expected.Reads[2] != new StaOracleRead(high, image[high]) ||
            expected.Write != new StaOracleWrite((ushort)(image[low] | (image[high] << 8)), expected.Accumulator))
            Refuse("HWV1022", "Continuation reads and write differ from the pinned image and accumulator.");
        byte[] result = (byte[])image.Clone();
        result[expected.Write.Address] = expected.Write.Value;
        if (Convert.ToHexStringLower(SHA256.HashData(result)) != expected.ResultImageSha256)
            Refuse("HWV1022", "Continuation result image differs from the independent expectation.");
    }

    private static void ValidateRetiredState(ClockedStateEvaluator evaluator, ClockedStaReplayInputs inputs,
        PinnedStaOracleResult expected, ImmutableDictionary<string, ulong> state)
        => ValidateRetiredState(evaluator, inputs, expected.ProgramCounter, expected.Accumulator, state);

    private static void ValidateRetiredState(ClockedStateEvaluator evaluator, ClockedStaReplayInputs inputs,
        ushort programCounter, byte accumulator, ImmutableDictionary<string, ulong> state)
    {
        if (state is null || state.Count != evaluator.OutputTypes.Count ||
            evaluator.OutputTypes.Any(p => !state.TryGetValue(p.Key, out ulong value) ||
                (p.Value.Width < 64 && value >= (1UL << p.Value.Width))))
            Refuse("HWV1022", "Continuation requires the complete typed retired state.");
        ulong marker = Get(state, "PendingBusRegister");
        ulong opcode = Get(state, "Opcode");
        bool nop = opcode is 0x00 or 0x08 or 0x10 or 0x18 or 0x20 or 0x28 or 0x30 or 0x38;
        if (!(marker == 0x4d && opcode == 0x32 && Bit(state, "BusWrite") || marker == 0x44 && nop) ||
            Bit(state, "ReadPending") || Bit(state, "BusRequestValid") || Bit(state, "InstructionActive") ||
            Bit(state, "OpcodeValid") || Bit(state, "DiscardRead") || Bit(state, "Halted") ||
            Get(state, "InterruptState") != 0 || Get(state, "ProgramCounter") != programCounter ||
            Get(state, "Registers") != inputs.Registers || (byte)(inputs.Registers >> 56) != accumulator ||
            Get(state, "StackPointer") != inputs.StackPointer)
            Refuse("HWV1022", "Continuation requires a quiescent normal retirement matching the current STA pins.");
    }

    public static void RequireSemVector(PinnedStaOracleResult expected, string imageSha)
    {
        ArgumentNullException.ThrowIfNull(expected);
        // SEM1/SEM2 independently fixes the entire raw images, including all unspecified bytes.
        // Keep this sample-specific entry bounded even when the general oracle admits another STA.
        string? pinnedOutput = (expected.ProgramCounter, imageSha) switch
        {
            (0x0100, "a9c979ded871cddf30d17dc39a0408638b32ca52a0782945d46521f80fc079f3")
                => "abcd26ef4937ec5eb5ae0196ba42412e55e2be844a5c90e91c3b1d4d7ef28636",
            (0xfffe, "9e93c711f9b019741eccdabd29d3d26340fed1c4cb303b62b05a1b5e8c3f63d5")
                => "1c16344acbda0230a3f7eb12e0c8748fa909046ac564cba627ebbb4422369c82",
            (0x0100, "c78c49340143c702e0227ad6955c3a534e2b36e884fdb66e2aaa5eb07f0afc6e")
                => "f33c058552859075e832c3640a9e8be37e10ad9b068829f368ab0b16015a2ad4",
            _ => null
        };
        if (pinnedOutput is null || expected.ResultImageSha256 != pinnedOutput || expected.Accumulator != 0x5a ||
            !ValidDigest(expected.InitialImageSha256) ||
            !string.Equals(imageSha, expected.InitialImageSha256, StringComparison.Ordinal) ||
            expected.Cycles != 13 || expected.NextPc != unchecked((ushort)(expected.ProgramCounter + 3)) ||
            expected.Reads.IsDefault || expected.Reads.Length != 3 || expected.Reads.Any(read => read is null) ||
            expected.Write is null || !ValidDigest(expected.CanonicalBirSha256) ||
            !ValidDigest(expected.SourceSha256) || !ValidDigest(expected.EffectMapSha256))
            Refuse("HWV1022", "Pinned STA expectation is malformed or differs from the initial image.");

    }

    private static ClockedStaReplayResult ReplayEdges(ClockedStateEvaluator evaluator,
        ClockedStaReplayInputs inputs, PinnedStaOracleResult expected, byte[] image, string imageSha,
        ImmutableDictionary<string, ulong>? retiredState, CancellationToken token)
    {
        var state = ImmutableDictionary.CreateBuilder<string, ulong>(StringComparer.Ordinal);
        foreach (string field in StateFields)
        {
            ulong value = field switch
            {
                "Registers" => inputs.Registers,
                "ProgramCounter" => expected.ProgramCounter,
                "StackPointer" => inputs.StackPointer,
                _ => 0UL
            };
            state.Add(Port(field), value);
        }
        var current = retiredState ?? state.ToImmutable();
        byte accumulator = (byte)(inputs.Registers >> 56);
        if (accumulator != expected.Accumulator)
            Refuse("HWV1022", "Explicit packed Registers A byte disagrees with the independent STA expectation.");

        var reads = ImmutableArray.CreateBuilder<StaOracleRead>(3);
        var writes = ImmutableArray.CreateBuilder<StaOracleWrite>(1);
        var bus = ImmutableArray.CreateBuilder<ClockedStaBusSample>();
        bool retired = false;
        int edges = 0;
        ushort fetchAddress = expected.ProgramCounter;
        for (int i = 0; i < inputs.FetchReady.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            bool readPending = Bit(current, "ReadPending");
            bool active = Bit(current, "InstructionActive");
            bool request = Bit(current, "BusRequestValid");
            bool io = (Get(current, "InterruptState") & 0x8000) != 0;
            bool fetchHandshake = readPending && inputs.FetchReady[i];
            bool memoryHandshake = active && request && inputs.MemoryReady[i];
            if (io || request != active || (readPending && request) || Bit(current, "DiscardRead"))
                Refuse("HWV1023", "Invalid request ownership or unsolicited I/O in normal STA.");

            ushort busAddress = (ushort)Get(current, "BusAddress");
            bool busWrite = Bit(current, "BusWrite");
            byte busWriteData = (byte)Get(current, "BusWriteData");
            // Tick retains BusWrite after a retired store. Fetch uses ReadPending and ignores that latch.
            if (readPending && (busAddress != fetchAddress || reads.Count != 0 || (retiredState is null && busWrite)))
                Refuse("HWV1023", "Fetch request address changed while the fetch was pending.");
            if (request && (reads.Count is < 1 or > 3 || writes.Count != 0 ||
                busWrite != (reads.Count == 3) ||
                busAddress != (busWrite ? expected.Write.Address : expected.Reads[reads.Count].Address) ||
                (busWrite && busWriteData != accumulator)))
                Refuse("HWV1023", "Bus request differs from the ordered STA transaction.");
            if (readPending || request)
                bus.Add(new(i, readPending, request, request && busWrite, busAddress,
                    busWrite && request ? busWriteData : image[busAddress], fetchHandshake || memoryHandshake));
            if (memoryHandshake)
            {
                if (busWrite)
                {
                    if (writes.Count != 0 || busAddress != expected.Write.Address || busWriteData != expected.Accumulator)
                        Refuse("HWV1023", "Unexpected or duplicate STA write effect.");
                    image[busAddress] = busWriteData;
                    writes.Add(new StaOracleWrite(busAddress, busWriteData));
                }
                else
                {
                    if (reads.Count >= 3) Refuse("HWV1023", "Unexpected extra memory read effect.");
                    reads.Add(new StaOracleRead(busAddress, image[busAddress]));
                }
            }
            if (fetchHandshake)
            {
                if (reads.Count >= 3) Refuse("HWV1023", "Unexpected extra fetch effect.");
                reads.Add(new StaOracleRead(busAddress, image[busAddress]));
            }

            ImmutableDictionary<string, ulong> sampledInputs = MakeInputs(evaluator, inputs.MemoryReady[i], fetchHandshake,
                fetchHandshake ? image[busAddress] : (byte)0,
                memoryHandshake && !busWrite ? image[busAddress] : (byte)0);
            ImmutableDictionary<string, ulong> next;
            try { next = evaluator.Evaluate(current, sampledInputs, enabled: true, reset: false, token); }
            catch (Exception e) when (e is InvalidDataException or ArgumentException or InvalidOperationException)
            { throw new VerificationRefusal("HWV1023", "Clocked HWIR edge evaluation refused: " + e.Message); }
            edges++;

            if (readPending && !fetchHandshake &&
                (!Bit(next, "ReadPending") || Get(next, "BusAddress") != busAddress))
                Refuse("HWV1023", "Missing or unstable pending fetch.");
            if (active && request && !inputs.MemoryReady[i] &&
                (Get(next, "BusAddress") != Get(current, "BusAddress") || Get(next, "BusWrite") != Get(current, "BusWrite") ||
                 Get(next, "BusWriteData") != Get(current, "BusWriteData") || Get(next, "BusRequestValid") != Get(current, "BusRequestValid")))
                Refuse("HWV1023", "Outstanding memory request was not held stable across a stall.");
            if (memoryHandshake && busWrite && (Get(next, "PendingBusRegister") & 0x40) == 0)
                Refuse("HWV1023", "STA write was accepted without retirement.");
            if ((Get(next, "PendingBusRegister") & 0x40) != 0)
            {
                if (Get(next, "PendingBusRegister") != 0x4d || !memoryHandshake || !busWrite)
                    Refuse("HWV1023", "STA requires its 13 T-state marker on the accepted write edge.");
                current = next;
                retired = true;
                break;
            }
            current = next;
        }
        if (!retired)
            Refuse("HWV1023", "Bounded readiness calendar ended before exactly one STA retirement.");
        if (reads.Count != 3 || writes.Count != 1 || Bit(current, "ReadPending") ||
            Bit(current, "BusRequestValid") || Bit(current, "InstructionActive") ||
            Bit(current, "OpcodeValid") || Bit(current, "DiscardRead") || Bit(current, "Halted") ||
            (Get(current, "InterruptState") & 0xffff) != 0 ||
            (ushort)Get(current, "ProgramCounter") != expected.NextPc ||
            (byte)(Get(current, "Registers") >> 56) != expected.Accumulator ||
            Get(current, "Registers") != inputs.Registers || Get(current, "StackPointer") != inputs.StackPointer)
            Refuse("HWV1023", "STA final state contains an unexpected effect, request, or state change.");

        string resultSha = Convert.ToHexStringLower(SHA256.HashData(image));
        var observed = new PinnedStaObservation(inputs.AttemptId, expected.CanonicalBirSha256,
            imageSha, expected.ProgramCounter, accumulator, reads.ToImmutable(), writes.ToImmutable(),
            (ushort)Get(current, "ProgramCounter"), (int)(Get(current, "PendingBusRegister") & 31), resultSha)
        {
            SourceSha256 = expected.SourceSha256,
            EffectMapSha256 = expected.EffectMapSha256
        };
        PinnedStaObservationComparer.RequireMatch(expected, observed, token);
        return new ClockedStaReplayResult(observed, evaluator.HwirSha256, edges, current, bus.ToImmutable());
    }

    private static void ValidateInterface(ClockedStateEvaluator evaluator)
    {
        if (evaluator.OutputTypes.Count != StateFields.Length || StateFields.Any(x => !evaluator.OutputTypes.ContainsKey(Port(x))))
            Refuse("HWV1024", "Clocked STA graph must expose every exact state field once.");
        var expectedInputs = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["fetch"] = 1, ["interruptRequestValid"] = 1, ["interruptRequestOpcode"] = 8,
            ["readReady"] = 1, ["readData"] = 8, ["loadProgramCounter"] = 1,
            ["programCounterInput"] = 16, ["memoryReady"] = 1, ["memoryReadData"] = 8,
            ["ioReady"] = 1, ["ioReadData"] = 8
        };
        if (evaluator.InputTypes.Count != expectedInputs.Count || expectedInputs.Any(p =>
                !evaluator.InputTypes.TryGetValue(p.Key, out HwBitVectorType? type) ||
                type.Width != p.Value || type.Signedness != HwSignedness.Unsigned || type.FourState))
            Refuse("HWV1024", "Clocked STA graph input interface differs from the exact Tick scalar signature.");
        foreach (string field in StateFields)
        {
            int width = field switch
            {
                "Registers" => 64,
                "InstructionScratch" or "ProgramCounter" or "StackPointer" or "BusAddress" or "InterruptState" => 16,
                "Opcode" or "PendingBusRegister" or "BusWriteData" => 8,
                _ => 1
            };
            HwBitVectorType type = evaluator.OutputTypes[Port(field)];
            if (type.Width != width || type.Signedness != HwSignedness.Unsigned || type.FourState)
                Refuse("HWV1024", "Clocked STA graph state field has an unexpected width or bit semantics.");
        }
    }

    private static ImmutableDictionary<string, ulong> MakeInputs(ClockedStateEvaluator evaluator,
        bool memoryReady,
        bool fetchHandshake, byte fetchData, byte memoryData)
    {
        var b = ImmutableDictionary.CreateBuilder<string, ulong>(StringComparer.Ordinal);
        foreach (string key in evaluator.InputTypes.Keys)
            b.Add(key, key switch
            {
                "fetch" => 1,
                "readReady" => fetchHandshake ? 1UL : 0UL,
                "readData" => fetchData,
                "memoryReady" => memoryReady ? 1UL : 0UL,
                "memoryReadData" => memoryData,
                "ioReady" => 0,
                _ => 0
            });
        return b.ToImmutable();
    }

    private static bool Bit(IReadOnlyDictionary<string, ulong> state, string key) => Get(state, key) != 0;
    private static ulong Get(IReadOnlyDictionary<string, ulong> state, string key) => state[Port(key)];
    private static string Port(string field) => "out_" + field.ToLowerInvariant();
    private static bool ValidDigest(string? value) => value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');
    private static void Refuse(string code, string reason) => throw new VerificationRefusal(code, reason);
}
