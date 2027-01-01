using System.Text.Json;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Cold comparison of two raw EXT03 observations. Host pins are separate from the observed bytes.</summary>
internal static class ClockedParityReceipt
{
    internal const int MaximumBytes = 32 * 1024 * 1024;
    internal const int HostProfileBytes = 32 * 1024;
    internal const string Schema = "circuitweave.clocked-pair-receipt/v1";

    private static JsonSerializerOptions Wire => ClockedParityCommand.Strict;

    internal sealed record HostProfile(string Schema, ClockedParityPlan Approved, string Workspace,
        string IverilogPath, ExternalSimulationToolPin Iverilog, string VvpPath, ExternalSimulationToolPin Vvp);

    private sealed record Envelope(string Schema, string HostProfileSha256, ClockedParityResult Result);

    internal static HostProfile ReadProfile(byte[] bytes)
    {
        var host = JsonSerializer.Deserialize<HostProfile>(bytes, Wire)
            ?? throw new InvalidDataException("Missing Host approval.");
        ValidateTool(host.Iverilog);
        ValidateTool(host.Vvp);
        if (host.Schema != "circuitweave.clocked-pair-host/v1" || host.Approved is null ||
            JsonSerializer.Deserialize<JsonElement>(bytes, Wire).GetProperty("approved").GetProperty("schema").GetString()
                != host.Approved.Schema ||
            host.Iverilog is not { ToolId: "iverilog" } || host.Vvp is not { ToolId: "vvp" } ||
            host.IverilogPath == host.VvpPath || !ClockedParityObservation.CanonicalLinuxPath(host.Workspace) ||
            !ClockedParityObservation.CanonicalLinuxPath(host.IverilogPath) ||
            !ClockedParityObservation.CanonicalLinuxPath(host.VvpPath) ||
            host.IverilogPath == "/" || host.VvpPath == "/" || host.Workspace == "/")
            throw new InvalidDataException("Invalid approved pair profile, workspace or tool paths.");
        return host;
    }

    private static void ValidateTool(ExternalSimulationToolPin tool)
    {
        if (tool is null || !ExternalSimulationDigests.IsSha256(tool.BinarySha256) ||
            !ExternalSimulationDigests.IsSha256(tool.VersionTranscriptSha256) ||
            string.IsNullOrWhiteSpace(tool.ExactVersion) || tool.ExactVersion.Length is < 4 or > 128 ||
            tool.ExactVersion.Any(char.IsControl))
            throw new InvalidDataException("Incomplete Host tool approval.");
    }

    private static string StageDirectory(string root, string? artifactDirectory)
    {
        const string prefix = "cw-clocked-pair-";
        if (string.IsNullOrEmpty(artifactDirectory) || !artifactDirectory.StartsWith(root + "/" + prefix, StringComparison.Ordinal))
            throw new InvalidDataException("Unexpected attempt directory.");
        int slash = artifactDirectory.LastIndexOf('/');
        string directory = artifactDirectory[..slash];
        int start = root.Length + 1 + prefix.Length;
        if (directory.Length != start + 32 || !Guid.TryParseExact(directory[start..], "N", out var attempt) ||
            attempt == Guid.Empty || attempt.ToString("N") != directory[start..])
            throw new InvalidDataException("Unexpected clocked staging identity.");
        return directory;
    }

    private static byte[] Encode(ClockedParityResult result, string hostPin)
    {
        using var buffer = new BoundedCaptureStream(MaximumBytes, default);
        JsonSerializer.Serialize(buffer, new Envelope(Schema, hostPin, result), Wire);
        return buffer.ToArray();
    }

    internal static ClockedParityResult Read(byte[] receiptBytes, HostProfile host, string profilePin,
        ClockedParityCommand.Inputs pair, string exportPin, string expectedPin)
    {
        if (receiptBytes.Length is 0 or > MaximumBytes)
            throw new InvalidDataException("Clocked pair receipt exceeds its byte budget.");
        var reader = new Utf8JsonReader(receiptBytes, new JsonReaderOptions { MaxDepth = Wire.MaxDepth });
        int tokens = 0;
        while (reader.Read())
            if (++tokens > 160_000)
                throw new InvalidDataException("Paired receipt exceeds the token budget.");
        var envelope = JsonSerializer.Deserialize<Envelope>(receiptBytes, Wire)
            ?? throw new InvalidDataException("Missing paired receipt.");
        if (envelope.Schema != Schema || envelope.HostProfileSha256 != profilePin ||
            envelope.Result is not { Native: { } native, Circt: { } circt, Plan: { } stored } result ||
            stored != host.Approved || stored.ExportSha256 != exportPin || stored.ExpectedSha256 != expectedPin)
            throw new InvalidDataException("Receipt, export, expectations or approved plan differ.");

        if (!receiptBytes.AsSpan().SequenceEqual(Encode(result, profilePin)))
            throw new InvalidDataException("Receipt differs from the canonical paired encoding.");
        var (plan, scenario) = ClockedParityExecution.Bind(pair, exportPin, expectedPin);
        if (plan != stored || result.MatchedEdges != plan.EdgeCount)
            throw new InvalidDataException("Reconstructed vector plan or rising edge count differs.");
        string directory = StageDirectory(host.Workspace, native.ArtifactDirectory);
        if (directory != StageDirectory(host.Workspace, circt.ArtifactDirectory))
            throw new InvalidDataException("Simulator runs belong to separate staging attempts.");
        var requests = ClockedParityExecution.Requests(plan, scenario, directory, host.Iverilog, host.Vvp);
        int matched = ClockedParityObservation.Compare(requests.Native, native, requests.Circt, circt);
        if (matched != plan.EdgeCount)
            throw new InvalidDataException("Replayed edge count differs from the approved plan.");
        ClockedParityObservation.CheckReceipt(native, circt, host.IverilogPath, host.VvpPath, plan.ModuleName, scenario);
        return result;
    }

    internal static byte[] Seal(ClockedParityResult result, HostProfile host, string profilePin,
        ClockedParityCommand.Inputs pair)
    {
        var approved = host.Approved;
        if (result.Plan != approved)
            throw new InvalidDataException("Host approval differs from the completed invocation.");
        byte[] bytes = Encode(result, profilePin);
        _ = Read(bytes, host, profilePin, pair, approved.ExportSha256, approved.ExpectedSha256);
        return bytes;
    }

    internal static int Reopen(string[] args)
    {
        var options = CpuWindowInspectCommand.PinnedFileOptions(args, false,
            ["--export", "--expected", "--receipt", "--host-profile"], []);
        byte[] ReadPinned(string key, int limit) =>
            CpuWindowInspectCommand.ReadPinnedJson(options[key], options[key + "-sha256"], limit, default);

        var host = ReadProfile(ReadPinned("--host-profile", HostProfileBytes));
        var pair = ClockedParityCommand.Open(ReadPinned("--export", 8 * 1024 * 1024),
            options["--export-sha256"], ReadPinned("--expected", 8 * 1024 * 1024));
        var result = Read(ReadPinned("--receipt", MaximumBytes), host, options["--host-profile-sha256"],
            pair, options["--export-sha256"], options["--expected-sha256"]);
        Console.WriteLine(JsonSerializer.Serialize(new
        {
            schema = "circuitweave.clocked-pair-replay/v1", result.Status, result.Plan,
            hostProfileSha256 = options["--host-profile-sha256"], receiptSha256 = options["--receipt-sha256"],
            nativeInvocationSha256 = result.Native.ToolInvocationSha256,
            circtInvocationSha256 = result.Circt.ToolInvocationSha256,
            result.MatchedEdges, observation = "Matched", publication = "NotRun", qualification = "NotRun"
        }, JsonSerializerOptions.Web));
        return 0;
    }
}
