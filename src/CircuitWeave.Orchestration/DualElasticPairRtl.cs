using System.Security.Cryptography;
using System.Text;

namespace CircuitWeave.Orchestration;

/// <summary>Assembles the exact five-module RTL input for a dual-root EXT03 run.</summary>
public static class DualElasticPairRtl
{
    private const int MaximumExt03RtlBytes = 8 * 1024 * 1024;

    public static byte[] Assemble(DualElasticRootPair pair, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(pair);
        token.ThrowIfCancellationRequested();

        static InvalidDataException Refuse(string reason) =>
            new("FG-08/09-EXT03: " + reason);
        static bool Identifier(string? value) => value is { Length: > 0 and <= 128 } &&
            (char.IsAsciiLetter(value[0]) || value[0] == '_') &&
            value.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        static string Sha(ReadOnlySpan<byte> bytes) =>
            Convert.ToHexStringLower(SHA256.HashData(bytes));

        var first = pair.First ?? throw Refuse("Missing first worker.");
        var second = pair.Second ?? throw Refuse("Missing second worker.");
        var firstCandidate = first.Candidate ?? throw Refuse("Missing first worker candidate.");
        var secondCandidate = second.Candidate ?? throw Refuse("Missing second worker candidate.");
        var firstPlan = firstCandidate.HandshakePlan ?? throw Refuse("Missing first worker handshake plan.");
        var secondPlan = secondCandidate.HandshakePlan ?? throw Refuse("Missing second worker handshake plan.");
        var top = pair.Top ?? throw Refuse("Missing dual worker top.");
        var topology = top.Topology ?? throw Refuse("Missing dual worker topology.");

        static void ValidateWorker(DualElasticRootPair.Worker worker, ElasticPipelineCandidate candidate,
            ElasticHandshakePlan plan, CancellationToken token)
        {
            if (worker.CoreRtl.IsDefaultOrEmpty || candidate.Invocation != plan.Invocation ||
                candidate.RequestSha256 != plan.RequestSha256 || candidate.SnapshotSha256 != plan.SnapshotSha256 ||
                candidate.CoreHwirSha256 != plan.HwirSha256 ||
                candidate.CoreHwirDigest != plan.CanonicalHwirDigest ||
                candidate.CoreRtlSha256 != plan.RtlSha256 || candidate.WrapperSha256 != plan.WrapperSha256)
                throw Refuse("Worker RTL bytes differ from the issued handshake plan.");
            token.ThrowIfCancellationRequested();
        }

        ValidateWorker(first, firstCandidate, firstPlan, token);
        ValidateWorker(second, secondCandidate, secondPlan, token);
        if (firstPlan.Invocation == secondPlan.Invocation ||
            firstPlan.Ports.IsDefaultOrEmpty ||
            !firstPlan.Ports.AsSpan().SequenceEqual(secondPlan.Ports.AsSpan()))
            throw Refuse("Expected two distinct invocations with identical ordered worker ports.");

        string topModule = topology.TopModule;
        string[] modules =
        [
            firstPlan.CoreModule, firstPlan.WrapperModule,
            secondPlan.CoreModule, secondPlan.WrapperModule, topModule
        ];
        if (modules.Any(name => !Identifier(name) || name == "cw_ext03_tb") ||
            modules.Distinct(StringComparer.Ordinal).Count() != modules.Length)
            throw Refuse("The five EXT03 module names must be valid, distinct and non-reserved.");

        if (topology.Instances.IsDefault || topology.Instances.Length != 2 ||
            topology.Instances[0] is not { Ordinal: 0, Tag: 0 } firstMap ||
            topology.Instances[1] is not { Ordinal: 1, Tag: 1 } secondMap ||
            firstMap.WorkerModule != firstPlan.WrapperModule || firstMap.CoreModule != firstPlan.CoreModule ||
            secondMap.WorkerModule != secondPlan.WrapperModule || secondMap.CoreModule != secondPlan.CoreModule)
            throw Refuse("Dual topology does not identify the two issued worker modules.");

        var ports = top.Ports;
        if (ports.IsDefault || ports.Length is < 4 or > 64 ||
            ports.Any(p => p is null || !Identifier(p.Name) || p.Name.Length > 64 ||
                p.Name is "cw_ext03_tb" or "dut" || p.Type.Width is < 1 or > 64 ||
                p.Type.FourState || !Enum.IsDefined(p.Direction)) ||
            ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != ports.Length ||
            ports.All(p => p.Direction != CircuitWeave.Contracts.HwPortDirection.Input) ||
            ports.Count(p => p.Direction == CircuitWeave.Contracts.HwPortDirection.Output) is < 1 or > 17 ||
            ports.Where(p => p.Direction == CircuitWeave.Contracts.HwPortDirection.Output)
                .Sum(p => p.Type.Width) > 256)
            throw Refuse("Top ports exceed the paired EXT03 shape or name limits.");

        long length = (long)first.CoreRtl.Length + second.CoreRtl.Length + 4 +
            Encoding.UTF8.GetByteCount(firstCandidate.WrapperSystemVerilog) +
            Encoding.UTF8.GetByteCount(secondCandidate.WrapperSystemVerilog) +
            Encoding.UTF8.GetByteCount(top.SystemVerilog);
        if (length > MaximumExt03RtlBytes)
            throw Refuse("Combined five-module RTL exceeds the EXT03 byte budget.");

        byte[] joined = new byte[(int)length];
        int offset = 0;
        void Append(ReadOnlySpan<byte> bytes, string pin)
        {
            token.ThrowIfCancellationRequested();
            if (bytes.IsEmpty || Sha(bytes) != pin) throw Refuse("RTL bytes differ from the issued pin.");
            if (offset != 0) joined[offset++] = 10;
            bytes.CopyTo(joined.AsSpan(offset));
            offset += bytes.Length;
        }
        Append(first.CoreRtl.AsSpan(), firstPlan.RtlSha256);
        Append(Encoding.UTF8.GetBytes(firstCandidate.WrapperSystemVerilog), firstPlan.WrapperSha256);
        Append(second.CoreRtl.AsSpan(), secondPlan.RtlSha256);
        Append(Encoding.UTF8.GetBytes(secondCandidate.WrapperSystemVerilog), secondPlan.WrapperSha256);
        Append(Encoding.UTF8.GetBytes(top.SystemVerilog), top.Sha256);
        return joined;
    }
}
