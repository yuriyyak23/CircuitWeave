using System.Reflection;
using System.Text;
using System.Text.Json;
using CircuitWeave.Frontend.Roslyn;

internal static class CheckpointInvalidJsonChecks
{
    internal static void Run()
    {
        Type codec = typeof(BoundedRoslynHardwareFrontend).Assembly.GetType(
            "CircuitWeave.Frontend.Roslyn.Behavioral.MemoryBoundaryCheckpointCodec", throwOnError: true)!;
        MethodInfo decode = codec.GetMethod("Decode", BindingFlags.NonPublic | BindingFlags.Static)!;
        // Synthetic JSON exercises the encoded collection guard before typed deserialization.
        foreach (int count in new[] { 250_000, 250_001 })
        {
            byte[] payload = Encoding.UTF8.GetBytes("{\"items\":[[" + string.Join(',', Enumerable.Repeat("0", count)) + "],[0]]}");
            try
            {
                decode.Invoke(null, [payload, CancellationToken.None]);
                throw new InvalidOperationException("Synthetic non-schema checkpoint was accepted.");
            }
            catch (TargetInvocationException error) when (error.InnerException is InvalidDataException invalid)
            {
                bool exceeded = invalid.Message.Contains("collection exceeds its bound", StringComparison.Ordinal);
                if (exceeded != (count > 250_000))
                    throw new InvalidOperationException($"Unexpected encoded collection guard for {count} items.", invalid);
            }
        }
        foreach (string input in new[] { "{", "null", "{}", "{\"schemaVersion\":1,\"schemaVersion\":1}",
            "{\"schemaVersion\":1,\"unknown\":true}", "{\"schemaVersion\":1,\"body\":null}" })
        {
            try
            {
                decode.Invoke(null, [Encoding.UTF8.GetBytes(input), CancellationToken.None]);
                throw new InvalidOperationException("Invalid checkpoint was accepted: " + input);
            }
            catch (TargetInvocationException error) when (error.InnerException is InvalidDataException invalid)
            {
                if (input == "{" && invalid.InnerException is not JsonException)
                    throw new InvalidOperationException("Malformed JSON lost its original cause.");
            }
        }
        using CancellationTokenSource cancellation = new();
        cancellation.Cancel();
        try
        {
            decode.Invoke(null, [Encoding.UTF8.GetBytes("{"), cancellation.Token]);
            throw new InvalidOperationException("Cancelled checkpoint decoding succeeded.");
        }
        catch (TargetInvocationException error) when (error.InnerException is OperationCanceledException) { }
        Type frontend = typeof(BoundedRoslynHardwareFrontend);
        MethodInfo readJson = frontend.GetMethod("ReadCheckpointJson", BindingFlags.NonPublic | BindingFlags.Static)!;
        foreach (string envelopeName in new[] { "MemoryBirEnvelope", "GroupedEnvelope", "SnapshotEnvelope" })
        {
            Type envelope = frontend.GetNestedType(envelopeName, BindingFlags.NonPublic)!;
            MethodInfo read = readJson.MakeGenericMethod(envelope);
            foreach (string input in new[] { "{", "{}", "{\"Schema\":null}",
                "{\"Schema\":\"x\",\"Schema\":\"x\"}", "{\"Schema\":\"x\",\"Unexpected\":true}" })
            {
                try
                {
                    read.Invoke(null, [(ReadOnlyMemory<byte>)Encoding.UTF8.GetBytes(input), null, CancellationToken.None]);
                    throw new InvalidOperationException(envelopeName + " accepted invalid JSON: " + input);
                }
                catch (TargetInvocationException error) when (error.InnerException is InvalidDataException invalid && invalid.InnerException is JsonException) { }
            }
            using (JsonDocument nested = JsonDocument.Parse("{\"Schema\":\"x\",\"Unexpected\":true}"))
            {
                try
                {
                    read.Invoke(null, [(ReadOnlyMemory<byte>)Encoding.UTF8.GetBytes("{}"), nested.RootElement, CancellationToken.None]);
                    throw new InvalidOperationException(envelopeName + " accepted an invalid nested envelope.");
                }
                catch (TargetInvocationException error) when (error.InnerException is InvalidDataException invalid && invalid.InnerException is JsonException) { }
            }
            try
            {
                read.Invoke(null, [(ReadOnlyMemory<byte>)Encoding.UTF8.GetBytes("{"), null, cancellation.Token]);
                throw new InvalidOperationException(envelopeName + " ignored cancellation.");
            }
            catch (TargetInvocationException error) when (error.InnerException is OperationCanceledException) { }
        }
        Console.WriteLine("SEM2 malformed checkpoint and cancellation PASS");
    }
}
