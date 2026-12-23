using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Visualization;
using CircuitWeave.Visualization.Export;

internal static class ChannelIntentCoreChecks
{
    public static void Run()
    {
        static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
        static void Check(bool ok, string detail)
        {
            if (!ok) throw new Exception("A3 channel intent: " + detail);
        }
        static void Refuses(Action action, string detail)
        {
            try { action(); }
            catch (Exception error) when (error is InvalidDataException or StudioVisualizationException) { return; }
            throw new Exception("A3 expected refusal: " + detail);
        }
        var bit = new HwBitVectorType(1);
        var word = new HwBitVectorType(8);
        var origin = new HwSourceOrigin("synthetic-fixture", new string('a', 40), "fixture.cs",
            "fixtures", "Channel", "Step", new string('b', 64), HwSourceRole.Primary);
        HwPortContract[] ports =
        [
            new("clk", HwPortDirection.Input, bit, HwSignalKind.Clock, "clk"),
            new("validA", HwPortDirection.Output, bit), new("readyA", HwPortDirection.Input, bit),
            new("payloadA", HwPortDirection.Output, word),
            new("validB", HwPortDirection.Output, bit), new("readyB", HwPortDirection.Input, bit),
            new("payloadB", HwPortDirection.Output, word)
        ];
        var module = new HwModule("pipe", "pipe", ports,
            [new HwChannelNode("a", word, "validA", "readyA", "clk", origin),
             new HwChannelNode("b", word, "validB", "readyB", "clk", origin)], [],
            new HwHardwareContract("fixture.pipe.v1", HwModuleKind.Clocked, ports, new HwTimingContract(1, 1, "clk")),
            origin, ClockDomains: [new HwClockDomain("clk", HwClockEdge.Rising, null)]);
        HwDesign design = new("hwir/v0.1", "pipe", [module],
            new HwToolchainIdentity("11.0.100", "15.0", "hwp-clocked-sync-enable-v1", "candidate"), []);
        var codec = new CanonicalHwirSerializer();
        string domainPin = codec.ComputeSha256(design);
        string rawPin = Hash(codec.Serialize(new HwValidatedDesign(design, domainPin, [])));
        Check(domainPin != rawPin, "wire and domain digest are distinct");
        var intent = new HwSequentialIntentV1(HwSequentialIntentPreflight.ContractVersion, domainPin,
            new string('c', 64), [new("pipe", "clk", HwClockEdge.Rising, null, null, null)], [],
            [new("pipe", "b", "payloadB", "validB", "readyB", true),
             new("pipe", "a", "payloadA", "validA", "readyA", true)]);
        var options = new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
        options.Converters.Add(new JsonStringEnumConverter());
        byte[] source = JsonSerializer.SerializeToUtf8Bytes(intent, options);
        var projected = HwirStudioHierarchyProjection.ProjectDeclaredChannels(design, source, Hash(source));
        Check(projected.SourceIntent.SequenceEqual(source), "source bytes preserved");
        using (var sidecar = JsonDocument.Parse(projected.ChannelIntent))
        {
            var root = sidecar.RootElement;
            var rows = root.GetProperty("channels").EnumerateArray().ToArray();
            Check(root.GetProperty("canonicalHwirSha256").GetString() == domainPin &&
                root.GetProperty("sequentialIntentSha256").GetString() == Hash(source) &&
                rows.Select(r => r.GetProperty("channelNodeId").GetString()).SequenceEqual(["a", "b"]) &&
                rows.All(r => r.GetProperty("clockPort").GetString() == "clk" &&
                    r.GetProperty("protocol").GetString() == "ready-valid" &&
                    r.GetProperty("holdPayloadWhileStalled").GetBoolean()), "ordered pinned declarations");
        }
        Refuses(() => HwirStudioHierarchyProjection.ProjectDeclaredChannels(design, source, new string('0', 64)),
            "independent source pin");
        void RejectIntent(HwSequentialIntentV1 changed, string detail)
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(changed, options);
            Refuses(() => HwirStudioHierarchyProjection.ProjectDeclaredChannels(design, bytes, Hash(bytes)), detail);
        }
        RejectIntent(intent with { CanonicalHwirSha256 = rawPin }, "raw digest substituted for domain digest");
        RejectIntent(intent with { Channels = [intent.Channels[0] with { PayloadPort = "validB" }, intent.Channels[1]] },
            "payload aliases valid");
        RejectIntent(intent with { Channels = [intent.Channels[0] with { ReadyPort = "validB" }, intent.Channels[1]] },
            "control direction");
        RejectIntent(intent with { Channels = [intent.Channels[0] with { HoldPayloadWhileStalled = false }, intent.Channels[1]] },
            "hold declaration");
        RejectIntent(intent with { Channels = [intent.Channels[0] with { ChannelNodeId = "orphan" }, intent.Channels[1]] },
            "orphan");
        HwSequentialIntentV1 swappedNodeTuples = intent with
        {
            Channels = [
                intent.Channels[0] with { ChannelNodeId = "a" },
                intent.Channels[1] with { ChannelNodeId = "b" }
            ]
        };
        RejectIntent(swappedNodeTuples, "valid-looking tuple reassigned to the other channel node");
        RejectIntent(intent with { Channels = [intent.Channels[0] with { PayloadPort = new string('я', 513) }, intent.Channels[1]] },
            "UTF-8 identifier bound");
        RejectIntent(intent with { Channels = Enumerable.Repeat(intent.Channels[0], 513).ToArray() }, "row bound");

        void CheckUnreferencedPortBoundary(string portName, bool accepted, string detail)
        {
            HwPortContract[] expandedPorts = [.. ports, new(portName, HwPortDirection.Input, word)];
            HwModule expandedModule = module with
            {
                Ports = expandedPorts,
                Contract = module.Contract! with { Ports = expandedPorts }
            };
            HwDesign expandedDesign = design with { Modules = [expandedModule] };
            string expandedDomainPin = codec.ComputeSha256(expandedDesign);
            HwSequentialIntentV1 expandedIntent = intent with { CanonicalHwirSha256 = expandedDomainPin };
            byte[] expandedSource = JsonSerializer.SerializeToUtf8Bytes(expandedIntent, options);
            if (!accepted)
            {
                Refuses(() => HwirStudioHierarchyProjection.ProjectDeclaredChannels(
                    expandedDesign, expandedSource, Hash(expandedSource)), detail);
                return;
            }

            var expandedProjection = HwirStudioHierarchyProjection.ProjectDeclaredChannels(
                expandedDesign, expandedSource, Hash(expandedSource));
            using JsonDocument expandedSidecar = JsonDocument.Parse(expandedProjection.ChannelIntent);
            Check(expandedProjection.SourceIntent.SequenceEqual(expandedSource) &&
                expandedSidecar.RootElement.GetProperty("canonicalHwirSha256").GetString() == expandedDomainPin &&
                expandedSidecar.RootElement.GetProperty("sequentialIntentSha256").GetString() == Hash(expandedSource),
                "accepted unreferenced port changed source/sidecar pin binding: " + detail);
        }

        CheckUnreferencedPortBoundary(new string('x', 1024), accepted: true, "exactly 1024 UTF-8 bytes");
        CheckUnreferencedPortBoundary(new string('я', 512) + "x", accepted: false, "multibyte unreferenced port at 1025 UTF-8 bytes");
        CheckUnreferencedPortBoundary(new string('я', 513), accepted: false, "multibyte unreferenced port at 1026 UTF-8 bytes");
        string json = Encoding.UTF8.GetString(source);
        foreach (string malformed in new[]
        {
            json.Replace("\"version\":", "\"version\":null,\"version\":", StringComparison.Ordinal),
            json.Replace("\"cpu\":null", "\"unknown\":null", StringComparison.Ordinal),
            json.Replace("\"cpu\":null", "", StringComparison.Ordinal),
            json.Replace("\"Rising\"", "\"rising\"", StringComparison.Ordinal),
            json.Replace("\"Rising\"", "0", StringComparison.Ordinal)
        })
        {
            Check(malformed != json, "malformed fixture changed");
            byte[] bytes = Encoding.UTF8.GetBytes(malformed);
            Refuses(() => HwirStudioHierarchyProjection.ProjectDeclaredChannels(design, bytes, Hash(bytes)), "wire schema");
        }
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        try
        {
            HwirStudioHierarchyProjection.ProjectDeclaredChannels(design, source, Hash(source), cancelled.Token);
            throw new Exception("A3 cancelled projection was accepted.");
        }
        catch (OperationCanceledException) when (cancelled.IsCancellationRequested) { }
        Console.WriteLine("A3 synthetic pinned channel projection, exact node/port tuple binding, and refusal matrix PASS");
    }
}
