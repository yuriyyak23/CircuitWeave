using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;

namespace CircuitWeave.Orchestration;

public sealed record DualElasticPortConnection(HwPortContract Child, string TargetSignal);
public sealed record DualElasticInstanceMap(int Ordinal, int Tag, string InstanceName, string InstancePath,
    string CoreInstancePath, string WorkerModule, string CoreModule,
    ImmutableArray<DualElasticPortConnection> Connections);
public sealed record DualElasticTopology(string TopModule, string FullSignal, string PreferenceSignal,
    string TagSignal, string AcceptSignal, ImmutableArray<string> SlotSignals,
    ImmutableArray<string> GrantSignals, ImmutableArray<DualElasticInstanceMap> Instances);

/// <summary>Candidate top containing two independent elastic workers and one shared output slot.</summary>
public sealed record DualElasticCandidate(string SystemVerilog, string Sha256, ImmutableArray<HwPortContract> Ports)
{
    [JsonIgnore]
    public DualElasticTopology? Topology { get; init; }
}

/// <summary>Wrap an issued elastic worker with a bounded two-way round-robin output arbiter.</summary>
public static class DualElasticWorkers
{
    public static DualElasticCandidate Wrap(ElasticPipelineCandidate worker, string topModule,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(worker);
        return WrapCore(worker, worker, topModule, token, sameWorker: true);
    }

    public static DualElasticCandidate Wrap(ElasticPipelineCandidate worker0, ElasticPipelineCandidate worker1,
        string topModule, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(worker0);
        ArgumentNullException.ThrowIfNull(worker1);
        return WrapCore(worker0, worker1, topModule, token, sameWorker: false);
    }

    internal static bool HaveMatchingPortContracts(ElasticHandshakePlan first, ElasticHandshakePlan second)
    {
        if (first.Ports.IsDefaultOrEmpty || second.Ports.IsDefaultOrEmpty ||
            first.Ports.Length > 64 || first.Ports.Length != second.Ports.Length ||
            first.ResetPort != second.ResetPort)
            return false;
        var unmatched = new Dictionary<string, HwPortContract>(first.Ports.Length, StringComparer.Ordinal);
        foreach (var port in first.Ports)
            if (port is null || string.IsNullOrEmpty(port.Name) || !unmatched.TryAdd(port.Name, port))
                return false;
        foreach (var port in second.Ports)
            if (port is null || string.IsNullOrEmpty(port.Name) ||
                !unmatched.Remove(port.Name, out var expected) || expected != port)
                return false;
        return true;
    }

    private static DualElasticCandidate WrapCore(ElasticPipelineCandidate worker0, ElasticPipelineCandidate worker1,
        string topModule, CancellationToken token, bool sameWorker)
    {
        token.ThrowIfCancellationRequested();
        static InvalidDataException Refuse(string reason) => new("FG-DUAL-ELASTIC: " + reason);
        static bool Identifier(string? s) => s is { Length: > 0 and <= 128 } &&
            (char.IsAsciiLetter(s[0]) || s[0] == '_') && s.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');
        static string Hash(string s) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(s)));
        static string Name(string s) => "\\" + s + " ";
        static string Type(HwBitVectorType t) => (t.Signedness == HwSignedness.Signed ? "signed " : "") +
            (t.Width == 1 ? "" : FormattableString.Invariant($"[{t.Width - 1}:0] "));

        ElasticHandshakePlan ValidateWorker(ElasticPipelineCandidate worker)
        {
            var issued = worker.HandshakePlan ?? throw Refuse("An issued worker handshake plan is required.");
            if (!Identifier(topModule) || !Identifier(issued.WrapperModule) || !Identifier(issued.CoreModule) ||
                topModule == issued.WrapperModule || topModule == issued.CoreModule ||
                issued.WrapperModule == issued.CoreModule ||
                worker.Invocation != issued.Invocation || worker.RequestSha256 != issued.RequestSha256 ||
                worker.SnapshotSha256 != issued.SnapshotSha256 || worker.CoreHwirSha256 != issued.HwirSha256 ||
                worker.CoreHwirDigest != issued.CanonicalHwirDigest || worker.CoreRtlSha256 != issued.RtlSha256 ||
                worker.WrapperSha256 != issued.WrapperSha256 ||
                Hash(worker.WrapperSystemVerilog) != issued.WrapperSha256 ||
                issued.Ports.IsDefaultOrEmpty || issued.Ports.Length > 64)
                throw Refuse("Worker identity, interface or module name differs from the issued plan.");
            return issued;
        }

        var plan0 = ValidateWorker(worker0);
        var plan1 = sameWorker ? plan0 : ValidateWorker(worker1);
        if (!sameWorker)
        {
            string[] modules = [plan0.WrapperModule, plan0.CoreModule, plan1.WrapperModule, plan1.CoreModule];
            if (modules.Distinct(StringComparer.Ordinal).Count() != modules.Length)
                throw Refuse("The two issued workers must have distinct wrapper and core module names.");
            if (!HaveMatchingPortContracts(plan0, plan1))
                throw Refuse("The two issued workers must have identical port contracts by exact name.");
        }
        var plan = plan0;

        // The first worker defines the external tuple and slot order. Child ports
        // are wired by exact name and their complete contracts match on both workers.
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
        var grants = ImmutableArray.Create(N("grant0"), N("grant1"));
        var valids = ImmutableArray.Create(N("valid0"), N("valid1"));
        var slots = outputs.Select((_, i) => N($"slot{i}")).ToImmutableArray();
        var data = Enumerable.Range(0, 2).Select(w => outputs.Select((_, i) => N($"data{w}_{i}"))
            .ToImmutableArray()).ToImmutableArray();
        var text = new StringBuilder();
        void Line(string s) => text.Append(s).Append('\n');
        Line("// Candidate only. Two independent workers share one registered output slot.");
        if (sameWorker)
            Line($"// worker-wrapper-sha256: {plan.WrapperSha256}");
        else
        {
            Line($"// worker0-wrapper-sha256: {plan0.WrapperSha256}");
            Line($"// worker1-wrapper-sha256: {plan1.WrapperSha256}");
        }
        Line($"module {Name(topModule)}({string.Join(", ", topPorts.Select(p =>
            $"{(p.Direction == HwPortDirection.Input ? "input" : "output")} logic {Type(p.Type)}{Name(p.Name)}"))});");
        Line($"  logic {full}, {prefer}, {tag}, {accept};");
        for (int w = 0; w < 2; w++)
        {
            Line($"  logic {valids[w]}, {grants[w]};");
            foreach (var (p, i) in outputs.Select((p, i) => (p, i)))
                Line($"  logic {Type(p.Type)}{data[w][i]};");
        }
        Line($"  assign {accept} = (!{full} || out_ready) && !{Name(reset.Name)};");
        Line($"  assign {grants[0]} = {accept} && {valids[0]} && (!{valids[1]} || !{prefer});");
        Line($"  assign {grants[1]} = {accept} && {valids[1]} && (!{valids[0]} || {prefer});");
        Line($"  assign out_valid = {full} && !{Name(reset.Name)};");
        Line($"  assign out_worker = {tag};");
        foreach (var (p, i) in outputs.Select((p, i) => (p, i)))
            Line($"  logic {Type(p.Type)}{slots[i]};\n  assign {Name(p.Name)}= {slots[i]};");
        var instances = ImmutableArray.CreateBuilder<DualElasticInstanceMap>();
        for (int w = 0; w < 2; w++)
        {
            token.ThrowIfCancellationRequested();
            var workerPlan = w == 0 ? plan0 : plan1;
            var connections = ImmutableArray.CreateBuilder<DualElasticPortConnection>();
            connections.Add(new(clock, clock.Name));
            connections.Add(new(reset, reset.Name));
            connections.AddRange(inputs.Select(p => new DualElasticPortConnection(p, $"w{w}_{p.Name}")));
            connections.Add(new(ports.Single(p => p.Name == "in_ready"), $"w{w}_in_ready"));
            connections.Add(new(ports.Single(p => p.Name == "out_ready"), grants[w]));
            connections.Add(new(ports.Single(p => p.Name == "out_valid"), valids[w]));
            connections.AddRange(outputs.Select((p, i) => new DualElasticPortConnection(p, data[w][i])));
            string instanceName = N($"worker{w}");
            string path = topModule + "/" + instanceName;
            instances.Add(new(w, w, instanceName, path, path + "/core_instance", workerPlan.WrapperModule,
                workerPlan.CoreModule, connections.ToImmutable()));
            Line($"  {Name(workerPlan.WrapperModule)}{instanceName} ({string.Join(", ", connections.Select(c =>
                $".{Name(c.Child.Name)}({(c.TargetSignal.StartsWith(prefix, StringComparison.Ordinal) ? c.TargetSignal : Name(c.TargetSignal))})"))});");
        }
        Line($"  always_ff @(posedge {Name(clock.Name)}) begin");
        Line($"    if ({Name(reset.Name)}) begin");
        Line($"      {full} <= 1'b0; {prefer} <= 1'b0; {tag} <= 1'b0;");
        for (int i = 0; i < outputs.Length; i++) Line($"      {slots[i]} <= '0;");
        Line($"    end else if ({accept}) begin");
        Line($"      {full} <= {grants[0]} || {grants[1]};");
        for (int w = 0; w < 2; w++)
        {
            Line($"      if ({grants[w]}) begin");
            Line($"        {tag} <= 1'b{w}; {prefer} <= 1'b{1 - w};");
            for (int i = 0; i < outputs.Length; i++) Line($"        {slots[i]} <= {data[w][i]};");
            Line("      end");
        }
        Line("    end");
        Line("  end");
        Line("endmodule");
        token.ThrowIfCancellationRequested();
        string sv = text.ToString();
        var topology = new DualElasticTopology(topModule, full, prefer, tag, accept,
            slots, grants, instances.ToImmutable());
        return new(sv, Hash(sv), topPorts.ToImmutable()) { Topology = topology };
    }
}
