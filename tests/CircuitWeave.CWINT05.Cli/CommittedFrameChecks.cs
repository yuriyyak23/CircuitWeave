using System.Diagnostics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Cli;
using CircuitWeave.Orchestration;

internal static class CommittedFrameChecks
{
    private static readonly string Challenge = new('a', 64);
    private static readonly string Request = new('b', 64);
    private static readonly string Manifest = new('c', 64);
    private const string Payload = "{\"status\":\"CandidateOnly\"}";

    public static void Emit()
    {
        Console.WriteLine(Payload);
        Console.Out.Flush();
        var type = typeof(CSharpHlsProduceCommand);
        var encode = type.GetMethod("CommittedFrame", BindingFlags.NonPublic | BindingFlags.Static)!;
        if (encode.Invoke(null, [Challenge, Request, "invalid", Payload]) is not null ||
            encode.Invoke(null, [Challenge, Request, Manifest, new string('x', 512 * 1024)]) is not null)
            throw new InvalidOperationException("Invalid or oversized frame was accepted.");
        var frame = (byte[]?)encode.Invoke(null, [Challenge, Request, Manifest, Payload]);
        if (frame is null) throw new InvalidOperationException("Valid frame was rejected.");
        type.GetMethod("MirrorCommittedResponse", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, [frame]);
    }

    public static void Run()
    {
        var start = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true,
            UseShellExecute = false, CreateNoWindow = true };
        start.ArgumentList.Add(typeof(CommittedFrameChecks).Assembly.Location);
        start.ArgumentList.Add("--emit-committed-frame");
        using var child = Process.Start(start) ?? throw new InvalidOperationException("Could not start frame fixture.");
        var stdout = child.StandardOutput.ReadToEndAsync();
        var stderr = child.StandardError.ReadToEndAsync();
        child.WaitForExit();
        string primary = stdout.GetAwaiter().GetResult();
        string mirror = stderr.GetAwaiter().GetResult();
        byte[] responseBytes = Encoding.UTF8.GetBytes(Payload + "\n");
        string hash = Convert.ToHexStringLower(SHA256.HashData(responseBytes));
        string expected = $"CW-COMMITTED/1 {Challenge} {Request} {Manifest} {hash}\n{Payload}\n";
        if (child.ExitCode != 0 || primary.Replace("\r\n", "\n") != Payload + "\n" || mirror != expected)
            throw new InvalidOperationException($"Committed response channels differ from the expected frame. Exit={child.ExitCode}; stdout={primary}; stderr={mirror}");

        var error = new CompilerPublicationUnconfirmedException(new string('a', 64), null, new IOException("synthetic failure"));
        var response = CSharpHlsPublicationService.UnconfirmedResponse(error);
        using var json = System.Text.Json.JsonDocument.Parse(response.Payload!);
        var root = json.RootElement;
        if (response.Publication != CircuitWeave.Orchestration.PublicationOutcome.CommitUnknown ||
            root.GetProperty("publication").GetString() != "CommitUnknown" ||
            root.GetProperty("proposedManifestSha256").GetString() != new string('a', 64) ||
            root.GetProperty("observedManifestSha256").ValueKind != System.Text.Json.JsonValueKind.Null)
            throw new InvalidOperationException("Unconfirmed publication lost its recovery identity.");
        Console.WriteLine("CommitUnknown response identity PASS");
    }
}
