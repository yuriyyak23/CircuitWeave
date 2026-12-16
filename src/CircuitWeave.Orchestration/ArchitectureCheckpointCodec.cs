using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Verification.Scheduling;

namespace CircuitWeave.Orchestration;

internal static class ArchitectureCheckpointCodec
{
    private const int MaximumBytes = 48 * 1024 * 1024;
    private const string Schema = "circuitweave.architecture-checkpoint/v1";
    private sealed record Payload(string Schema, byte[] Design, string[] Ports, string[] Nodes,
        BehavioralScheduleProjectionV1 Projection, ScheduleProblemInput Problem,
        string[] Names, Dictionary<string, string> Resets,
        ScheduledRootBinding[] Roots, ConditionalUnitBinding[] ConditionalUnits);
    private static readonly JsonSerializerOptions Options = new()
    {
        MaxDepth = 48, AllowDuplicateProperties = false,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    internal static byte[] Encode(PreparedHardwareSchedule prepared)
    {
        ArgumentNullException.ThrowIfNull(prepared);
        if (prepared.Design.Modules is not [var module])
            throw new InvalidDataException("Architecture checkpoints require one composed root module.");
        string digest = CanonicalHwirCodec.ComputeSha256(prepared.Design);
        byte[] design = new CanonicalHwirSerializer().Serialize(new(prepared.Design, digest, []));
        var payload = new Payload(Schema, design, [.. module.Ports.Select(p => p.Name)],
            [.. module.Nodes.Select(n => n.Id)], prepared.Projection, prepared.Problem,
            [.. prepared.Names.Order(StringComparer.Ordinal)],
            prepared.Resets.ToDictionary(StringComparer.Ordinal), [.. prepared.Roots],
            [.. prepared.ConditionalUnits]);
        byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(payload, Options);
        if (bytes.Length is < 1 or > MaximumBytes)
            throw new InvalidDataException("Architecture checkpoint exceeds its byte budget.");
        return bytes;
    }

    internal static PreparedHardwareSchedule Decode(byte[] bytes, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(bytes);
        token.ThrowIfCancellationRequested();
        if (bytes.Length is < 1 or > MaximumBytes) throw new InvalidDataException("Invalid checkpoint size.");
        var p = JsonSerializer.Deserialize<Payload>(bytes, Options)
            ?? throw new InvalidDataException("Missing architecture checkpoint.");
        if (p.Schema != Schema || p.Design is not { Length: > 0 } || p.Ports is null || p.Nodes is null ||
            p.Projection?.Operations is null || p.Problem is null || p.Names is null || p.Resets is null ||
            p.Roots is null || p.ConditionalUnits.IsDefault ||
            !bytes.AsSpan().SequenceEqual(JsonSerializer.SerializeToUtf8Bytes(p, Options)))
            throw new InvalidDataException("Malformed or noncanonical architecture checkpoint.");
        var design = new CanonicalHwirSerializer().Deserialize(p.Design);
        if (design.Modules is not [var module] || module.Contract is null)
            throw new InvalidDataException("Invalid composed architecture design.");
        var ports = Restore(p.Ports, module.Ports, x => x.Name);
        var nodes = Restore(p.Nodes, module.Nodes, x => x.Id);
        design = design with { Modules = [module with { Ports = ports, Nodes = nodes,
            Contract = module.Contract with { Ports = ports } }] };
        if (p.Problem.Operations.IsDefault || p.Problem.Dependences.IsDefault || p.Problem.Resources.IsDefault ||
            p.Problem.Operations.Any(x => x is null) || p.Problem.Dependences.Any(x => x is null) ||
            p.Problem.Resources.Any(x => x is null) || p.Names.Distinct(StringComparer.Ordinal).Count() != p.Names.Length ||
            p.Roots.Length is < 1 or > 16 || p.Roots.Any(x => x is null) ||
            p.ConditionalUnits.Any(x => x is null))
            throw new InvalidDataException("Invalid architecture checkpoint schedule data.");
        token.ThrowIfCancellationRequested();
        return new(design, p.Projection, p.Problem, p.Names.ToImmutableHashSet(StringComparer.Ordinal),
            p.Resets.ToImmutableDictionary(StringComparer.Ordinal), [.. p.Roots])
        { ConditionalUnits = p.ConditionalUnits };

        static T[] Restore<T>(string[] order, IReadOnlyList<T> rows, Func<T, string> key)
        {
            var map = rows.ToDictionary(key, StringComparer.Ordinal);
            if (order.Length != rows.Count || order.Distinct(StringComparer.Ordinal).Count() != rows.Count ||
                order.Any(x => x is null || !map.ContainsKey(x)))
                throw new InvalidDataException("Invalid checkpoint declaration order.");
            return order.Select(x => map[x]).ToArray();
        }
    }
}