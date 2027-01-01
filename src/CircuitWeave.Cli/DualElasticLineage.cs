using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Orchestration;
using CircuitWeave.Verification.External.Simulation;

namespace CircuitWeave.Cli;

/// <summary>Source-to-instance lineage for the issued bounded dual elastic hierarchy.</summary>
internal static class DualElasticLineage
{
    private const int MaximumBytes = 256 * 1024;

    internal static string Build(JsonElement export, DualElasticCandidate dual, string exportSha256,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var topology = dual.Topology ?? throw Refuse("Missing issued topology.");
        if (topology.TopModule != export.GetProperty("topModule").GetString() ||
            dual.Sha256 != Pin(export, "topSha256") ||
            !topology.Instances.Select(i => i.Ordinal).SequenceEqual(new[] { 0, 1 }) ||
            !topology.Instances.Select(i => i.Tag).SequenceEqual(new[] { 0, 1 }) ||
            topology.Instances.Select(i => i.InstancePath).Distinct(StringComparer.Ordinal).Count() != 2 ||
            topology.Instances.Select(i => i.CoreInstancePath).Distinct(StringComparer.Ordinal).Count() != 2 ||
            topology.Instances.Any(i => i.WorkerModule != export.GetProperty("workerModule").GetString()))
            throw Refuse("Issued worker or tag identities differ.");

        byte[] mapping = JsonSerializer.SerializeToUtf8Bytes(topology, JsonSerializerOptions.Web);
        using var buffer = new BoundedCaptureStream(MaximumBytes, token);
        JsonSerializer.Serialize(buffer, new
        {
            schema = "circuitweave.dual-elastic-instance-lineage/v1", status = "CandidateOnly",
            exportSha256, invocation = export.GetProperty("invocation").GetGuid(),
            requestSha256 = Pin(export, "requestSha256"), snapshotSha256 = Pin(export, "snapshotSha256"),
            semanticId = export.GetProperty("semanticId").GetString(), birId = export.GetProperty("birId").GetString(),
            scheduleInputSha256 = Pin(export, "scheduleInputSha256"),
            producerImageSha256 = Pin(export, "producerImageSha256"),
            producerSourceSnapshotSha256 = Pin(export, "producerSourceSnapshotSha256"),
            coreHwirSha256 = Pin(export, "coreHwirSha256"), coreRtlSha256 = Pin(export, "coreRtlSha256"),
            workerSha256 = Pin(export, "workerSha256"), topSha256 = dual.Sha256,
            handshakeSha256 = Pin(export, "handshakeSha256"),
            mappingSha256 = Convert.ToHexStringLower(SHA256.HashData(mapping)), topology,
            publication = "NotRun", qualification = "NotRun"
        }, JsonSerializerOptions.Web);
        token.ThrowIfCancellationRequested();
        return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, checked((int)buffer.Length));
    }

    internal static void Require(JsonElement export, DualElasticCandidate dual, string exportSha256,
        string path, string pin, CancellationToken token)
    {
        byte[] supplied = CpuWindowInspectCommand.ReadPinnedJson(path, pin, MaximumBytes, token);
        byte[] expected = Encoding.UTF8.GetBytes(Build(export, dual, exportSha256, token));
        int length = supplied.Length;
        if (length > 0 && supplied[length - 1] == (byte)'\n')
        {
            length--;
            if (length > 0 && supplied[length - 1] == (byte)'\r') length--;
        }
        if (!supplied.AsSpan(0, length).SequenceEqual(expected))
            throw Refuse("Instance lineage differs from independently reconstructed topology.");
        token.ThrowIfCancellationRequested();
    }

    private static string Pin(JsonElement export, string name)
    {
        string? value = export.GetProperty(name).GetString();
        return ExternalSimulationDigests.IsSha256(value) ? value! : throw Refuse("Invalid " + name + ".");
    }

    private static InvalidDataException Refuse(string reason) => new("FG08-DUAL-LINEAGE: " + reason);
}
