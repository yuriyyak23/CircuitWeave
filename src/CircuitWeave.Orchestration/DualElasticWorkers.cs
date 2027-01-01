using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Contracts;

namespace CircuitWeave.Orchestration;

/// <summary>Candidate top containing two independent elastic workers and one shared output slot.</summary>
public sealed record DualElasticCandidate(string SystemVerilog, string Sha256, ImmutableArray<HwPortContract> Ports);

/// <summary>Wrap an issued elastic worker with a bounded two-way round-robin output arbiter.</summary>
public static class DualElasticWorkers
{
    public static DualElasticCandidate Wrap(ElasticPipelineCandidate worker, string topModule,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(worker);
        token.ThrowIfCancellationRequested();
        static InvalidDataException Refuse(string reason) => new("FG-DUAL-ELASTIC: " + reason);
        static bool Identifier(string? s) => s is { Length: > 0 and <= 128 } &&
            (char.IsAsciiLetter(s[0]) || s[0] == '_') && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        static string Hash(string s) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
        static string Name(string s) => "\\" + s + " ";
        static string Type(HwBitVectorType t) => (t.Signedness == HwSignedness.Signed ? "signed " : "") +
            (t.Width == 1 ? "" : FormattableString.Invariant($"[{t.Width - 1}:0] "));

        var plan = worker.HandshakePlan ?? throw Refuse("An issued worker handshake plan is required.");
        if (!Identifier(topModule) || !Identifier(plan.WrapperModule) || !Identifier(plan.CoreModule) ||
            topModule == plan.WrapperModule || topModule == plan.CoreModule || plan.WrapperModule == plan.CoreModule ||
            worker.Invocation != plan.Invocation || worker.RequestSha256 != plan.RequestSha256 ||
            worker.SnapshotSha256 != plan.SnapshotSha256 || worker.CoreHwirSha256 != plan.HwirSha256 ||
            worker.CoreHwirDigest != plan.CanonicalHwirDigest || worker.CoreRtlSha256 != plan.RtlSha256 ||
            worker.WrapperSha256 != plan.WrapperSha256 || Hash(worker.WrapperSystemVerilog) != plan.WrapperSha256 ||
            plan.Ports.IsDefaultOrEmpty || plan.Ports.Length > 64)
            throw Refuse("Worker identity, interface or module name differs from the issued plan.");

        var ports = plan.Ports;
        if (ports.Any(p => !Identifier(p.Name) || p.Type.Width is < 1 or > 64 || p.Type.FourState ||
                p.Direction == HwPortDirection.InOut || p.Type.Signedness == HwSignedness.Mixed) ||
            ports.Select(p => p.Name).Distinct(StringComparer.Ordinal).Count() != ports.Length)
            throw Refuse("Unsupported worker port contract.");
        var clocks = ports.Where(p => p.Kind == HwSignalKind.Clock).ToArray();
        var resets = ports.Where(p => p.Kind == HwSignalKind.Reset).ToArray();
        if (clocks is not [{ Direction: HwPortDirection.Input, Type.Width: 1 } clock] ||
            resets is not [{ Direction: HwPortDirection.Input, Type.Width: 1 } reset] || reset.Name != plan.ResetPort)
            throw Refuse("One common clock and reset are required.");
        bool Bit(string name, HwPortDirection direction) => ports.Any(p => p.Name == name &&
            p.Direction == direction && p.Type.Width == 1);
        if (!Bit(HwClockedProfiles.ValidInput, HwPortDirection.Input) || !Bit("in_ready", HwPortDirection.Output) ||
            !Bit(HwClockedProfiles.ValidOutput, HwPortDirection.Output) || !Bit("out_ready", HwPortDirection.Input))
            throw Refuse("The worker must expose ready/valid handshake ports.");
        var inputs = ports.Where(p => p.Direction == HwPortDirection.Input && p != clock && p != reset &&
            p.Name != "out_ready").ToArray();
        var outputs = ports.Where(p => p.Direction == HwPortDirection.Output && p.Name != "in_ready" &&
            p.Name != HwClockedProfiles.ValidOutput).ToArray();
        if (outputs.Length == 0 || inputs.Any(p => p.Kind != HwSignalKind.Data) ||
            outputs.Any(p => p.Kind != HwSignalKind.Data) || ports.Any(p => p != clock && p != reset &&
                p.Kind is HwSignalKind.Clock or HwSignalKind.Reset))
            throw Refuse("Unsupported worker payload or control ports.");

        var topPorts = ImmutableArray.CreateBuilder<HwPortContract>();
        topPorts.Add(clock);
        topPorts.Add(reset);
        for (int w = 0; w < 2; w++)
        {
            foreach (var p in inputs) topPorts.Add(p with { Name = $"w{w}_{p.Name}" });
            topPorts.Add(ports.Single(p => p.Name == "in_ready") with { Name = $"w{w}_in_ready" });
        }
        topPorts.Add(ports.Single(p => p.Name == "out_ready"));
        topPorts.Add(ports.Single(p => p.Name == HwClockedProfiles.ValidOutput));
        topPorts.AddRange(outputs);
        topPorts.Add(new("out_worker", HwPortDirection.Output, new(1),
            ClockDomain: ports.Single(p => p.Name == HwClockedProfiles.ValidOutput).ClockDomain));
        if (topPorts.Any(p => !Identifier(p.Name)) || topPorts.Select(p => p.Name)
                .Distinct(StringComparer.Ordinal).Count() != topPorts.Count)
            throw Refuse("Generated top ports collide or exceed the identifier limit.");

        string prefix = "cw_dual_";
        while (topPorts.Any(p => p.Name.StartsWith(prefix, StringComparison.Ordinal))) prefix += "_";
        string full = prefix + "full", prefer = prefix + "prefer", tag = prefix + "tag";
        string accept = prefix + "accept";
        string N(string s) => prefix + s;
        var text = new StringBuilder();
        void Line(string s) => text.Append(s).Append('\n');
        Line("// Candidate only. Two independent workers share one registered output slot.");
        Line($"// worker-wrapper-sha256: {plan.WrapperSha256}");
        Line($"module {Name(topModule)}({string.Join(", ", topPorts.Select(p =>
            $"{(p.Direction == HwPortDirection.Input ? "input" : "output")} logic {Type(p.Type)}{Name(p.Name)}"))});");
        Line($"  logic {full}, {prefer}, {tag}, {accept};");
        for (int w = 0; w < 2; w++)
        {
            Line($"  logic {N($"valid{w}")}, {N($"grant{w}")};");
            foreach (var (p, i) in outputs.Select((p, i) => (p, i)))
                Line($"  logic {Type(p.Type)}{N($"data{w}_{i}")};");
        }
        Line($"  assign {accept} = (!{full} || out_ready) && !{Name(reset.Name)};");
        Line($"  assign {N("grant0")} = {accept} && {N("valid0")} && (!{N("valid1")} || !{prefer});");
        Line($"  assign {N("grant1")} = {accept} && {N("valid1")} && (!{N("valid0")} || {prefer});");
        Line($"  assign out_valid = {full} && !{Name(reset.Name)};");
        Line($"  assign out_worker = {tag};");
        foreach (var (p, i) in outputs.Select((p, i) => (p, i)))
            Line($"  logic {Type(p.Type)}{N($"slot{i}")};\n  assign {Name(p.Name)}= {N($"slot{i}")};");
        for (int w = 0; w < 2; w++)
        {
            token.ThrowIfCancellationRequested();
            var connections = new List<string> { $".{Name(clock.Name)}({Name(clock.Name)})", $".{Name(reset.Name)}({Name(reset.Name)})" };
            connections.AddRange(inputs.Select(p => $".{Name(p.Name)}({Name($"w{w}_{p.Name}")})"));
            connections.Add($".\\in_ready ({Name($"w{w}_in_ready")})");
            connections.Add($".\\out_ready ({N($"grant{w}")})");
            connections.Add($".\\out_valid ({N($"valid{w}")})");
            connections.AddRange(outputs.Select((p, i) => $".{Name(p.Name)}({N($"data{w}_{i}")})"));
            Line($"  {Name(plan.WrapperModule)}{N($"worker{w}")} ({string.Join(", ", connections)});");
        }
        Line($"  always_ff @(posedge {Name(clock.Name)}) begin");
        Line($"    if ({Name(reset.Name)}) begin");
        Line($"      {full} <= 1'b0; {prefer} <= 1'b0; {tag} <= 1'b0;");
        for (int i = 0; i < outputs.Length; i++) Line($"      {N($"slot{i}")} <= '0;");
        Line($"    end else if ({accept}) begin");
        Line($"      {full} <= {N("grant0")} || {N("grant1")};");
        for (int w = 0; w < 2; w++)
        {
            Line($"      if ({N($"grant{w}")}) begin");
            Line($"        {tag} <= 1'b{w}; {prefer} <= 1'b{1 - w};");
            for (int i = 0; i < outputs.Length; i++) Line($"        {N($"slot{i}")} <= {N($"data{w}_{i}")};");
            Line("      end");
        }
        Line("    end");
        Line("  end");
        Line("endmodule");
        token.ThrowIfCancellationRequested();
        string sv = text.ToString();
        return new(sv, Hash(sv), topPorts.ToImmutable());
    }
}
