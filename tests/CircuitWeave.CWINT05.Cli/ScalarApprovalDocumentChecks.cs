using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CircuitWeave.Cli;
using CircuitWeave.Orchestration;

internal static class ScalarApprovalDocumentChecks
{
    private delegate object ReadPinned(ReadOnlySpan<byte> payload, string pin);

    public static void Run()
    {
        // This is the selection document codec, not a governance signature or a live Host approval.
        Type type = typeof(CSharpHlsProjectCaptureV1).Assembly.GetType("CircuitWeave.Cli.ScalarResumeInputV1")
            ?? throw new InvalidOperationException("Pinned scalar resume build required.");
        var read = type.GetMethod("ReadPinned")!.CreateDelegate<ReadPinned>();
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        static void Refuses(Action action)
        {
            try { action(); }
            catch (InvalidDataException) { return; }
            catch (JsonException) { return; }
            throw new InvalidOperationException("Malformed scalar selection document accepted.");
        }
        byte[] schedule = [4, 5, 6]; // Synthetic bytes for the document codec only.
        object selection = Activator.CreateInstance(type, new string('1', 64), new string('2', 64),
            new string('3', 64), CompilerStep.Schedule, new ReadOnlyMemory<byte>(schedule), Hash(schedule))!;
        byte[] valid = (byte[])type.GetMethod("Encode")!.Invoke(selection, null)!;
        _ = read(valid, Hash(valid));
        byte[] altered = valid.ToArray();
        altered[^2] ^= 1;
        Refuses(() => read(altered, Hash(valid)));
        Refuses(() => read([], Hash([])));
        byte[] oversized = new byte[2 * 1024 * 1024 + 1];
        Refuses(() => read(oversized, Hash(oversized)));

        var missing = JsonNode.Parse(valid)!.AsObject();
        missing.Remove("requestSha256");
        byte[] absent = JsonSerializer.SerializeToUtf8Bytes(missing);
        Refuses(() => read(absent, Hash(absent)));
        string json = Encoding.UTF8.GetString(valid);
        byte[] duplicate = Encoding.UTF8.GetBytes("{\"requestSha256\":\"" + new string('1', 64) + "\"," + json[1..]);
        Refuses(() => read(duplicate, Hash(duplicate)));
        var changed = JsonNode.Parse(valid)!.AsObject();
        changed["scheduleSha256"] = new string('0', 64);
        byte[] wrongSchedule = JsonSerializer.SerializeToUtf8Bytes(changed);
        Refuses(() => read(wrongSchedule, Hash(wrongSchedule)));
    }
}
