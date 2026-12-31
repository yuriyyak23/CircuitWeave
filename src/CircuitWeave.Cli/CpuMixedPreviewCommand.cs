using System.Text.Json;
using CircuitWeave.Verification.IndependentLadder;

namespace CircuitWeave.Cli;

internal static partial class CpuWindowInspectCommand
{
    internal static int PreviewMixed(string[] args)
    {
        using var cancellation = new CancellationTokenSource();
        void Cancel(object? _, ConsoleCancelEventArgs e)
        {
            e.Cancel = true;
            cancellation.Cancel();
        }
        Console.CancelKeyPress += Cancel;
        try
        {
            var token = cancellation.Token;
            var options = PinnedFileOptions(args, false, "--request", "--cpu-input");
            byte[] request = ReadPinnedJson(options["--request"], options["--request-sha256"],
                CSharpHlsRequestReaderV2.MaxRequestBytes, token);
            byte[] bytes = ReadPinnedJson(options["--cpu-input"], options["--cpu-input-sha256"], 1024 * 1024, token);
            var input = JsonSerializer.Deserialize<CpuMixedCapturedInput>(bytes, RuntimePinOptions) ??
                throw new InvalidDataException("Expected a bounded captured mixed CPU input.");
            var candidate = CSharpHlsCompileService.PreviewCapturedMixedCpu(request, options["--request-sha256"], input, token);
            string json = JsonSerializer.Serialize(new
            {
                schemaVersion = "cw.cpu-mixed-preview/v1", status = "PreviewOnly",
                requestSha256 = options["--request-sha256"], cpuInputSha256 = options["--cpu-input-sha256"],
                candidate, hardware = "NotRun", qualification = "NotRun"
            });
            token.ThrowIfCancellationRequested();
            Console.WriteLine(json);
            return 0;
        }
        catch (VerificationRefusal refusal)
        {
            Console.Error.WriteLine($"{refusal.Code}: {refusal.Message}");
            return 2;
        }
        catch (Exception ex) when (ex is JsonException or InvalidDataException or IOException or
            UnauthorizedAccessException or ArgumentException or KeyNotFoundException or InvalidOperationException)
        {
            var refusal = new VerificationRefusal("FG-CPU-MIXED-PREVIEW", "Invalid mixed CPU preview input: " + ex.Message);
            Console.Error.WriteLine($"{refusal.Code}: {refusal.Message}");
            return 2;
        }
        finally { Console.CancelKeyPress -= Cancel; }
    }
}
