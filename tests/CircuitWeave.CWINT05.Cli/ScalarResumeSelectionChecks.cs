using System.Security.Cryptography;
using System.Text.Json.Nodes;
using System.Reflection;
using CircuitWeave.Cli;
using CircuitWeave.Orchestration;

internal static class ScalarResumeSelectionChecks
{
    public static void Run()
    {
        // The codec is available in the pinned BridgeProjectPinV1 build only.
        Type type = typeof(CSharpHlsProjectCaptureV1).Assembly.GetType("CircuitWeave.Cli.ScalarResumeInputV1")
            ?? throw new InvalidOperationException("Pinned scalar resume build required.");
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        byte[] schedule = [1, 2, 3]; // Synthetic codec payload, not a schedule certificate.
        object Selection(string request, string semantic, string bir, CompilerStep stop, string pin) =>
            Activator.CreateInstance(type, request, semantic, bir, stop, new ReadOnlyMemory<byte>(schedule), pin)!;
        byte[] Encode(object selection) => (byte[])type.GetMethod("Encode")!.Invoke(selection, null)!;
        // Use the byte-array adapter for the span-based reader.
        var read = type.GetMethod("ReadPinned")!.CreateDelegate<ReadPinnedDelegate>();
        static void Refuses(Action action)
        {
            try { action(); }
            catch (TargetInvocationException e) when (e.InnerException is InvalidDataException) { return; }
            catch (InvalidDataException) { return; }
            catch (System.Text.Json.JsonException) { return; }
            throw new InvalidOperationException("Scalar resume selection accepted invalid inputs.");
        }
        string request = new('1', 64), semantic = new('2', 64), bir = new('3', 64);
        var selection = Selection(request, semantic, bir, CompilerStep.Hwir, Hash(schedule));
        byte[] bytes = Encode(selection);
        object decoded = read(bytes, Hash(bytes));
        if (!Encode(decoded).SequenceEqual(bytes)) throw new InvalidOperationException("Scalar selection round trip changed bytes.");
        Refuses(() => read(bytes, new string('0', 64)));
        Refuses(() => Encode(Selection(request, semantic, semantic, CompilerStep.Hwir, Hash(schedule))));
        Refuses(() => Encode(Selection(request, semantic, bir, CompilerStep.Bir, Hash(schedule))));
        Refuses(() => Encode(Selection(request, semantic, bir, CompilerStep.Hwir, new string('0', 64))));
        var wire = JsonNode.Parse(bytes)!.AsObject();
        wire["stop"] = "bir";
        byte[] changed = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(wire);
        Refuses(() => read(changed, Hash(changed)));
        // A caller cannot add policy or deadline authority to the selection wire.
        foreach (var field in new[] { "policy", "deadline" })
        {
            wire = JsonNode.Parse(bytes)!.AsObject();
            wire[field] = "unapproved";
            changed = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(wire);
            Refuses(() => read(changed, Hash(changed)));
        }
        wire = JsonNode.Parse(bytes)!.AsObject();
        wire["scheduleSha256"] = new string('0', 64);
        changed = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(wire);
        Refuses(() => read(changed, Hash(changed)));
    }

    private delegate object ReadPinnedDelegate(ReadOnlySpan<byte> payload, string pin);
}
