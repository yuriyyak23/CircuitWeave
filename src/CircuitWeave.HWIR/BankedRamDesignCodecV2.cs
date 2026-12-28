using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

public static class BankedRamDesignCodecV2
{
    private const string Domain = "CircuitWeave/HWIR/canonical/v2";
    private const string Prefix = Domain + "\n";
    private const int MaxPayload = 8 * 1024 * 1024;

    // Candidate identity only: canonical decoding does not grant semantic admission.
    internal static string ReadCanonicalDigest(string schemaVersion, ReadOnlySpan<byte> payload,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (!string.Equals(schemaVersion, "hwir/v0.2", StringComparison.Ordinal))
            throw Refuse("HWI0401", "Unsupported canonical HWIR digest version.");
        _ = Deserialize(payload, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        hash.AppendData(Encoding.UTF8.GetBytes(Prefix));
        hash.AppendData(payload);
        cancellationToken.ThrowIfCancellationRequested();
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = false,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        MaxDepth = 48,
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) }
    };

    public static byte[] Serialize(HwDesign design, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        byte[] result = Encode(design, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    public static HwDesign Deserialize(ReadOnlySpan<byte> payload, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        if (payload.IsEmpty || payload.Length > MaxPayload)
            throw Refuse("HWI0400", "Missing or oversized payload.");
        var scan = new Utf8JsonReader(payload, new JsonReaderOptions { MaxDepth = 48 });
        var counts = new Stack<int>();
        bool ramImage = false;
        while (scan.Read())
        {
            if (scan.TokenType == JsonTokenType.PropertyName)
                ramImage = scan.ValueTextEquals("initialBytes"u8);
            else if (ramImage)
            {
                if (scan.TokenType != JsonTokenType.String || scan.ValueIsEscaped || scan.ValueSpan.Length > 5464)
                    throw Refuse("HWI0400", "RAM image exceeds codec bound.");
                ramImage = false;
            }
            if (scan.TokenType == JsonTokenType.StartArray || scan.TokenType == JsonTokenType.StartObject)
            {
                if (counts.Count > 0) { int n = counts.Pop() + 1; if (n > 4096) throw Refuse("HWI0400", "Collection exceeds codec bound."); counts.Push(n); }
                counts.Push(0);
            }
            else if (scan.TokenType == JsonTokenType.EndArray || scan.TokenType == JsonTokenType.EndObject) counts.Pop();
            else if (scan.TokenType != JsonTokenType.PropertyName && counts.Count > 0)
            {
                int n = counts.Pop() + 1; if (n > 4096) throw Refuse("HWI0400", "Collection exceeds codec bound."); counts.Push(n);
            }
            cancellationToken.ThrowIfCancellationRequested();
            if ((scan.TokenType == JsonTokenType.String || scan.TokenType == JsonTokenType.PropertyName) && scan.ValueSpan.Length > 131072)
                throw Refuse("HWI0400", "String exceeds codec bound.");
        }
        ScanBankedNodes(payload, cancellationToken);
        HwDesign result = Decode(payload, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return result;
    }

    private static void ScanBankedNodes(ReadOnlySpan<byte> payload, CancellationToken token)
    {
        var r = new Utf8JsonReader(payload, new JsonReaderOptions { MaxDepth = 48 });
        if (!r.Read() || r.TokenType != JsonTokenType.StartObject) throw Refuse("HWI0400", "Expected design object.");
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            token.ThrowIfCancellationRequested();
            if (r.TokenType != JsonTokenType.PropertyName) throw Refuse("HWI0400", "Expected property.");
            bool modules = r.ValueTextEquals("modules"u8);
            if (!r.Read()) throw Refuse("HWI0400", "Missing value.");
            if (!modules) { SkipValue(ref r, token); continue; }
            if (r.TokenType != JsonTokenType.StartArray) throw Refuse("HWI0400", "Expected modules array.");
            while (r.Read() && r.TokenType != JsonTokenType.EndArray)
            {
                token.ThrowIfCancellationRequested();
                if (r.TokenType != JsonTokenType.StartObject) throw Refuse("HWI0400", "Expected module object.");
                while (r.Read() && r.TokenType != JsonTokenType.EndObject)
                {
                    token.ThrowIfCancellationRequested();
                    if (r.TokenType != JsonTokenType.PropertyName) throw Refuse("HWI0400", "Expected module property.");
                    bool nodes = r.ValueTextEquals("nodes"u8);
                    if (!r.Read()) throw Refuse("HWI0400", "Missing module value.");
                    if (!nodes) { SkipValue(ref r, token); continue; }
                    if (r.TokenType != JsonTokenType.StartArray) throw Refuse("HWI0400", "Expected nodes array.");
                    while (r.Read() && r.TokenType != JsonTokenType.EndArray)
                    {
                        token.ThrowIfCancellationRequested();
                        if (r.TokenType != JsonTokenType.StartObject) throw Refuse("HWI0400", "Expected node object.");
                        bool banked = false, badPayload = false, duplicateKind = false, duplicatePayload = false;
                        int kindCount = 0, payloadCount = 0;
                        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
                        {
                            token.ThrowIfCancellationRequested();
                            if (r.TokenType != JsonTokenType.PropertyName) throw Refuse("HWI0400", "Expected node property.");
                            bool kind = r.ValueTextEquals("kind"u8), image = r.ValueTextEquals("payload"u8);
                            if (kind && ++kindCount > 1) duplicateKind = true;
                            if (image && ++payloadCount > 1) duplicatePayload = true;
                            if (!r.Read()) throw Refuse("HWI0400", "Missing node value.");
                            if (kind) banked = r.TokenType == JsonTokenType.String && r.ValueTextEquals("bankedRam1r1w"u8);
                            if (image) badPayload |= r.TokenType != JsonTokenType.String || r.ValueIsEscaped ||
                                (r.HasValueSequence ? r.ValueSequence.Length : r.ValueSpan.Length) > ((BankedRamNodeCodecV2.MaximumPayloadBytes + 2) / 3) * 4;
                            SkipValue(ref r, token);
                        }
                        if (duplicateKind || (banked && duplicatePayload)) throw Refuse("HWI0400", "Duplicate node discriminator or banked payload.");
                        if (banked && badPayload) throw Refuse("HWI0400", "Banked payload exceeds codec bound or is noncanonical.");
                    }
                }
            }
        }
    }

    private static void SkipValue(ref Utf8JsonReader reader, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (reader.TokenType != JsonTokenType.StartObject && reader.TokenType != JsonTokenType.StartArray) return;
        int depth = reader.CurrentDepth;
        while (reader.Read())
        {
            token.ThrowIfCancellationRequested();
            if ((reader.TokenType == JsonTokenType.EndObject || reader.TokenType == JsonTokenType.EndArray) && reader.CurrentDepth == depth) return;
        }
        throw Refuse("HWI0400", "Incomplete nested value.");
    }

    private static byte[] Encode(HwDesign design, CancellationToken token)
    {
        try { return EncodeCore(design, token); }
        catch (InvalidOperationException e) when (e.InnerException is OperationCanceledException && token.IsCancellationRequested)
        {
            token.ThrowIfCancellationRequested();
            throw;
        }
    }

    private static IComparer<string?> CancellableOrdinal(CancellationToken token) =>
        Comparer<string?>.Create((a, b) =>
        {
            token.ThrowIfCancellationRequested();
            return StringComparer.Ordinal.Compare(a, b);
        });

    private static byte[] EncodeCore(HwDesign design, CancellationToken token)
    {
        ArgumentNullException.ThrowIfNull(design);
        if (design.SchemaVersion != "hwir/v0.2" || string.IsNullOrWhiteSpace(design.TopModule) ||
            design.Modules is null || design.Modules.Count is < 1 or > 128 ||
            design.Toolchain is null || design.Evidence is null || design.Evidence.Count > 128)
            throw Refuse("HWI0400", "Version/top/modules/toolchain/evidence is missing or exceeds codec bounds.");
        Unique(design.Modules.Select(m => m?.Id), "module", token);
        Unique(design.Evidence.Select(e => e?.EvidenceId), "evidence", token);
        using MemoryStream stream = new LimitedStream(MaxPayload);
        using (Utf8JsonWriter w = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = false }))
        {
            w.WriteStartObject();
            w.WriteString("domain", Domain);
            w.WriteString("schemaVersion", design.SchemaVersion);
            w.WriteString("topModule", design.TopModule);
            w.WritePropertyName("modules");
            w.WriteStartArray();
            foreach (HwModule? module in design.Modules.OrderBy(m => m?.Id, CancellableOrdinal(token)))
            {
                token.ThrowIfCancellationRequested();
                if (module is null || string.IsNullOrWhiteSpace(module.Id) ||
                    string.IsNullOrWhiteSpace(module.Name) || module.Ports is null ||
                    module.Nodes is null || module.Instances is null ||
                    module.Ports.Count > 1024 || module.Nodes.Count > 4096 ||
                    module.Instances.Count > 512 || module.ClockDomains?.Count > 32 ||
                    module.ArchitecturalTags?.Count > 256)
                    throw Refuse("HWI0400", "Null/incomplete module or oversized graph.");
                if (module.Ports.Any(p => p is null || p.Type is null) ||
                    module.Contract?.Ports is { } contractPorts &&
                    contractPorts.Any(p => p is null || p.Type is null))
                    throw Refuse("HWI0400", "Null port or required port type in canonical HWIR.");
                if (module.Contract?.Ports is { } declaredPorts)
                    Unique(declaredPorts.Select(p => p.Name), "contract port", token);
                Unique(module.Ports.Select(p => p?.Name), "port", token);
                Unique(module.Nodes.Select(n => n?.Id), "node", token);
                Unique(module.Instances.Select(i => i?.Id), "instance", token);
                if (module.ClockDomains is not null)
                    Unique(module.ClockDomains.Select(d => d?.Name), "clock domain", token);
                if (module.Nodes.Any(n => { token.ThrowIfCancellationRequested(); return n is HwInstanceNode; }) ||
                    module.Instances.Any(i => { token.ThrowIfCancellationRequested(); return module.Nodes.Any(n => { token.ThrowIfCancellationRequested(); return n.Id == i.Id; }); }) ||
                    module.Ports.Any(p => { token.ThrowIfCancellationRequested(); return module.Nodes.Any(n => { token.ThrowIfCancellationRequested(); return n.Id == p.Name; }) ||
                        module.Instances.Any(i => { token.ThrowIfCancellationRequested(); return i.Id == p.Name; }); }))
                    throw Refuse("HWI0405", "Ambiguous HWIR symbol ownership.");
                w.WriteStartObject();
                w.WriteString("id", module.Id);
                w.WriteString("name", module.Name);
                w.WritePropertyName("ports");
                w.WriteStartArray();
                foreach (HwPortContract? port in module.Ports.OrderBy(p => p?.Name, CancellableOrdinal(token)))
                { token.ThrowIfCancellationRequested(); WriteTyped(w, port ?? throw Refuse("HWI0400", "Null port.")); }
                w.WriteEndArray();
                w.WritePropertyName("nodes");
                w.WriteStartArray();
                foreach (HwNode? node in module.Nodes.OrderBy(n => n?.Id, CancellableOrdinal(token)))
                    WriteNode(w, node ?? throw Refuse("HWI0400", "Null node."), false, token);
                w.WriteEndArray();
                w.WritePropertyName("instances");
                w.WriteStartArray();
                foreach (HwInstanceNode? inst in module.Instances.OrderBy(i => i?.Id, CancellableOrdinal(token)))
                    WriteNode(w, inst ?? throw Refuse("HWI0400", "Null instance."), true, token);
                w.WriteEndArray();
                WriteTypedProperty(w, "contract", module.Contract is null ? null :
                    module.Contract with
                    {
                        Ports = module.Contract.Ports?.OrderBy(p => p.Name, CancellableOrdinal(token)).ToArray()
                            ?? throw Refuse("HWI0400", "Null contract ports.")
                    });
                WriteTypedProperty(w, "origin", module.Origin);
                w.WritePropertyName("architecturalTags");
                WriteMap(w, module.ArchitecturalTags, token);
                w.WritePropertyName("clockDomains");
                if (module.ClockDomains is null) w.WriteNullValue();
                else
                {
                    w.WriteStartArray();
                    foreach (HwClockDomain? clock in module.ClockDomains.OrderBy(c => c?.Name, CancellableOrdinal(token)))
                    { token.ThrowIfCancellationRequested(); WriteTyped(w, clock ?? throw Refuse("HWI0400", "Null clock domain.")); }
                    w.WriteEndArray();
                }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            WriteTypedProperty(w, "toolchain", design.Toolchain);
            w.WritePropertyName("evidence");
            w.WriteStartArray();
            foreach (HwEvidenceReference? item in design.Evidence.OrderBy(e => e?.EvidenceId, CancellableOrdinal(token)))
            { token.ThrowIfCancellationRequested(); WriteTyped(w, item ?? throw Refuse("HWI0400", "Null evidence reference.")); }
            w.WriteEndArray();
            w.WriteEndObject();
            w.Flush();
        }
        if (stream.Length > MaxPayload)
            throw Refuse("HWI0400", "Canonical payload exceeds 8 MiB.");
        return stream.ToArray();
    }

    private static void Unique(IEnumerable<string?> values, string kind, CancellationToken token)
    {
        HashSet<string> found = new HashSet<string>(StringComparer.Ordinal);
        foreach (string? id in values)
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(id) || !found.Add(id))
                throw Refuse("HWI0405", $"Missing or duplicate {kind} identity '{id}'.");
        }
    }

    private static void WriteTyped<T>(Utf8JsonWriter w, T value) => JsonSerializer.Serialize(w, value, Options);

    // V2 node envelope includes both fields that the compact bank payload omits.
    // The full design codec must invoke this only for its v0.2 discriminator.
    private static void WriteBankedNodeV2(Utf8JsonWriter w, HwBankedRam1R1WNode node,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        w.WriteStartObject();
        w.WriteString("kind", "bankedRam1r1w");
        WriteTypedProperty(w, "contract", node.Contract);
        WriteTypedProperty(w, "origin", node.Origin);
        w.WriteBase64String("payload", BankedRamNodeCodecV2.Encode(node, token));
        w.WriteEndObject();
    }

    private static HwBankedRam1R1WNode ReadBankedNodeV2(JsonElement e, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        CheckProperties(e, token, "kind", "contract", "origin", "payload");
        if (Read<string>(e, "kind") != "bankedRam1r1w")
            throw Refuse("HWI0402", "Unsupported banked RAM discriminator.");
        JsonElement encoded = ReadElement(e, "payload");
        if (encoded.ValueKind != JsonValueKind.String)
            throw Refuse("HWI0400", "Banked RAM payload exceeds its bound.");
        return BankedRamNodeCodecV2.Decode(encoded.GetBytesFromBase64(),
            Read<HwMemoryContract>(e, "contract"), Optional<HwSourceOrigin>(e, "origin"), token);
    }
    private static void WriteTypedProperty<T>(Utf8JsonWriter w, string property, T? value)
    {
        w.WritePropertyName(property);
        WriteTyped(w, value);
    }
    private static void WriteMap(Utf8JsonWriter w, IReadOnlyDictionary<string, string>? map, CancellationToken token)
    {
        if (map is null) { w.WriteNullValue(); return; }
        w.WriteStartObject();
        foreach (KeyValuePair<string, string> item in map.OrderBy(e => e.Key, CancellableOrdinal(token)))
        {
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(item.Key) || item.Value is null)
                throw Refuse("HWI0400", "Invalid canonical map key/value.");
            w.WriteString(item.Key, item.Value);
        }
        w.WriteEndObject();
    }
    private static void WriteNode(Utf8JsonWriter w, HwNode node, bool instanceCollection, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        // V0.1 cannot encode the versioned banked-node envelope.
        if (node is HwBankedRam1R1WNode banked)
        {
            if (instanceCollection) throw Refuse("HWI0402", "Invalid instance.");
            WriteBankedNodeV2(w, banked, token);
            return;
        }
        if (string.IsNullOrWhiteSpace(node.Id))
            throw Refuse("HWI0400", "Empty HWIR node ID.");
        if (instanceCollection != (node is HwInstanceNode))
            throw Refuse("HWI0402", "Instance ownership is exclusive to Instances.");
        // An encoder must never emit bytes that its own mandatory typed reader
        // cannot reconstruct. Keep unsupported *valid* node kinds representable,
        // but reject absent required typed fields even for identity-only hashing.
        bool complete = node switch
        {
            HwConstantNode n => n.Type is not null && n.BitPattern is not null,
            HwOperationNode n => n.ResultType is not null && n.Opcode is not null &&
                n.Operands is not null && !n.Operands.Any(x => x is null),
            HwMuxNode n => n.ResultType is not null && n.Condition is not null &&
                n.WhenTrue is not null && n.WhenFalse is not null,
            HwRomReadNode n => n.Address is not null && n.ResultType is not null &&
                !n.Words.IsDefault && n.Words.Length is >= 1 and <= 256 &&
                n.Words.All(x => x is not null),
            HwWireNode n => n.WireType is not null,
            HwRegisterNode n => n.Type is not null && n.Clock is not null &&
                n.NextValue is not null,
            HwMemoryNode n => n.Contract is not null,
            HwRam1R1WNode n => n.Contract is not null && n.Clock is not null &&
                n.ReadAddress is not null && n.ReadEnable is not null &&
                n.WriteAddress is not null && n.WriteData is not null &&
                n.WriteEnable is not null && !n.InitialBytes.IsDefault && n.InitialBytes.Length <= 4096,
            HwChannelNode n => n.PayloadType is not null && n.Valid is not null &&
                n.Ready is not null && n.ClockDomain is not null,
            HwAssertionNode n => n.Expression is not null && n.ClockDomain is not null &&
                n.Scope is not null,
            HwOutputDriveNode n => n.OutputPort is not null && n.Value is not null,
            HwInstanceNode n => n.ModuleReference is not null &&
                n.PortConnections is not null && n.Parameters is not null,
            _ => throw Refuse("HWI0402", "Unsupported HWIR node discriminator.")
        };
        if (!complete)
            throw Refuse("HWI0400", $"Missing required typed fields in HWIR node '{node.Id}'.");
        w.WriteStartObject();
        switch (node)
        {
            case HwConstantNode c:
                w.WriteString("kind", "const");
                w.WriteString("id", c.Id);
                WriteTypedProperty(w, "type", c.Type);
                w.WriteString("bitPattern", c.BitPattern);
                WriteTypedProperty(w, "origin", c.Origin);
                break;
            case HwOperationNode o:
                w.WriteString("kind", "op");
                w.WriteString("id", o.Id);
                w.WriteString("opcode", o.Opcode);
                WriteTypedProperty(w, "operands", o.Operands);
                WriteTypedProperty(w, "resultType", o.ResultType);
                WriteTypedProperty(w, "overflow", o.Overflow);
                WriteTypedProperty(w, "faults", o.Faults);
                WriteTypedProperty(w, "origin", o.Origin);
                break;
            case HwMuxNode m:
                w.WriteString("kind", "mux");
                w.WriteString("id", m.Id);
                w.WriteString("condition", m.Condition);
                w.WriteString("whenTrue", m.WhenTrue);
                w.WriteString("whenFalse", m.WhenFalse);
                WriteTypedProperty(w, "resultType", m.ResultType);
                WriteTypedProperty(w, "origin", m.Origin);
                break;
            case HwRomReadNode r:
                w.WriteString("kind", "romRead");
                w.WriteString("id", r.Id);
                w.WriteString("address", r.Address);
                WriteTypedProperty(w, "resultType", r.ResultType);
                WriteTypedProperty(w, "words", r.Words);
                WriteTypedProperty(w, "origin", r.Origin);
                break;
            case HwWireNode wire:
                w.WriteString("kind", "wire");
                w.WriteString("id", wire.Id);
                WriteTypedProperty(w, "type", wire.WireType);
                WriteTypedProperty(w, "origin", wire.Origin);
                break;
            case HwRegisterNode r:
                w.WriteString("kind", "register");
                w.WriteString("id", r.Id);
                WriteTypedProperty(w, "type", r.Type);
                w.WriteString("clock", r.Clock);
                w.WriteString("nextValue", r.NextValue);
                w.WriteString("enable", r.Enable);
                WriteTypedProperty(w, "reset", r.Reset);
                if (r.EnablePolicy is not null) WriteTypedProperty(w, "enablePolicy", r.EnablePolicy);
                if (r.InitialValue is not null) w.WriteString("initialValue", r.InitialValue);
                WriteTypedProperty(w, "origin", r.Origin);
                break;
            case HwMemoryNode m:
                w.WriteString("kind", "memory");
                w.WriteString("id", m.Id);
                WriteTypedProperty(w, "contract", m.Contract);
                WriteTypedProperty(w, "origin", m.Origin);
                break;
            case HwRam1R1WNode ram:
                w.WriteString("kind", "ram1r1w");
                w.WriteString("id", ram.Id);
                WriteTypedProperty(w, "contract", ram.Contract);
                w.WriteString("clock", ram.Clock);
                w.WriteString("readAddress", ram.ReadAddress);
                w.WriteString("readEnable", ram.ReadEnable);
                w.WriteString("writeAddress", ram.WriteAddress);
                w.WriteString("writeData", ram.WriteData);
                w.WriteString("writeEnable", ram.WriteEnable);
                w.WriteBase64String("initialBytes", ram.InitialBytes.AsSpan());
                WriteTypedProperty(w, "origin", ram.Origin);
                break;
            case HwChannelNode c:
                w.WriteString("kind", "channel");
                w.WriteString("id", c.Id);
                WriteTypedProperty(w, "payloadType", c.PayloadType);
                w.WriteString("valid", c.Valid);
                w.WriteString("ready", c.Ready);
                w.WriteString("clockDomain", c.ClockDomain);
                WriteTypedProperty(w, "origin", c.Origin);
                break;
            case HwAssertionNode a:
                w.WriteString("kind", "assertion");
                w.WriteString("id", a.Id);
                w.WriteString("expression", a.Expression);
                w.WriteString("clockDomain", a.ClockDomain);
                w.WriteString("scope", a.Scope);
                WriteTypedProperty(w, "origin", a.Origin);
                break;
            case HwOutputDriveNode d:
                w.WriteString("kind", "drive");
                w.WriteString("id", d.Id);
                w.WriteString("outputPort", d.OutputPort);
                w.WriteString("value", d.Value);
                WriteTypedProperty(w, "origin", d.Origin);
                break;
            case HwInstanceNode i:
                token.ThrowIfCancellationRequested();
                w.WriteString("kind", "instance");
                w.WriteString("id", i.Id);
                w.WriteString("moduleReference", i.ModuleReference);
                w.WritePropertyName("portConnections");
                WriteMap(w, i.PortConnections, token);
                w.WritePropertyName("parameters");
                WriteMap(w, i.Parameters, token);
                w.WriteString("ipBindingId", i.IpBindingId);
                WriteTypedProperty(w, "origin", i.Origin);
                break;
            default:
                throw Refuse("HWI0402", "Unsupported HWIR node discriminator.");
        }
        w.WriteEndObject();
    }

    private static HwDesign Decode(ReadOnlySpan<byte> payload, CancellationToken token)
    {
        if (payload.IsEmpty || payload.Length > MaxPayload)
            throw Refuse("HWI0400", "Missing/oversized HWIR payload.");
        try
        {
            using JsonDocument document = JsonDocument.Parse(payload.ToArray(),
                new JsonDocumentOptions { AllowTrailingCommas = false, CommentHandling = JsonCommentHandling.Disallow, MaxDepth = 48 });
            JsonElement root = document.RootElement;
            CheckProperties(root, token, "domain", "schemaVersion", "topModule", "modules", "toolchain", "evidence");
            if (Read<string>(root, "domain") != Domain || Read<string>(root, "schemaVersion") != "hwir/v0.2")
                throw Refuse("HWI0401", "Unsupported canonical HWIR domain/version.");
            JsonElement modulesJson = ReadElement(root, "modules");
            if (modulesJson.ValueKind != JsonValueKind.Array || modulesJson.GetArrayLength() is < 1 or > 128)
                throw Refuse("HWI0400", "Module array bounds violated.");
            HwModule[] modules = modulesJson.EnumerateArray().Select(m => ReadModule(m, token)).ToArray();
            if (ReadElement(root, "evidence").ValueKind != JsonValueKind.Array || ReadElement(root, "evidence").GetArrayLength() > 128)
                throw Refuse("HWI0400", "Evidence exceeds codec bound.");
            HwEvidenceReference[] evidence = Read<HwEvidenceReference[]>(root, "evidence");
            HwDesign design = new HwDesign("hwir/v0.2", Read<string>(root, "topModule"),
                modules, Read<HwToolchainIdentity>(root, "toolchain"), evidence);
            // Reject out-of-order fields, whitespace, duplicate keys, unknown properties,
            // noncanonical scalar representation, and noncanonical array order.
            if (!payload.SequenceEqual(Encode(design, token)))
                throw Refuse("HWI0403", "Wire payload is valid JSON but not canonical bytes.");
            return design;
        }
        catch (HwCanonicalException) { throw; }
        catch (Exception e) when (e is JsonException or InvalidOperationException or
                                    ArgumentException or NullReferenceException or OverflowException)
        {
            throw Refuse("HWI0400", "Malformed HWIR JSON: " + e.Message);
        }
    }

    private static HwModule ReadModule(JsonElement e, CancellationToken token)
    {
        CheckProperties(e, token, "id", "name", "ports", "nodes", "instances", "contract",
            "origin", "architecturalTags", "clockDomains");
        token.ThrowIfCancellationRequested();
        if (ReadElement(e, "ports").ValueKind != JsonValueKind.Array || ReadElement(e, "ports").GetArrayLength() > 1024)
            throw Refuse("HWI0400", "Ports exceed codec bound.");
        JsonElement nodes = ReadElement(e, "nodes");
        JsonElement instances = ReadElement(e, "instances");
        if (nodes.ValueKind != JsonValueKind.Array || instances.ValueKind != JsonValueKind.Array ||
            nodes.GetArrayLength() > 4096 || instances.GetArrayLength() > 512)
            throw Refuse("HWI0400", "Node/instance array invalid or unbounded.");
        JsonElement clocks = ReadElement(e, "clockDomains");
        if (clocks.ValueKind != JsonValueKind.Null &&
            (clocks.ValueKind != JsonValueKind.Array || clocks.GetArrayLength() > 32))
            throw Refuse("HWI0400", "Clock domains exceed codec bounds.");
        JsonElement tags = ReadElement(e, "architecturalTags");
        if (tags.ValueKind != JsonValueKind.Null)
        {
            if (tags.ValueKind != JsonValueKind.Object)
                throw Refuse("HWI0400", "Architectural tags must be a map.");
            int count = 0;
            foreach (JsonProperty property in tags.EnumerateObject())
            {
                token.ThrowIfCancellationRequested();
                if (++count > 256)
                    throw Refuse("HWI0400", "Architectural tags exceed codec bounds.");
            }
        }
        return new HwModule(Read<string>(e,"id"), Read<string>(e,"name"),
            Read<HwPortContract[]>(e,"ports"),
            nodes.EnumerateArray().Select(n => ReadNode(n, false, token)).ToArray(),
            instances.EnumerateArray().Select(n => (HwInstanceNode)ReadNode(n, true, token)).ToArray(),
            Optional<HwHardwareContract>(e,"contract"),
            Optional<HwSourceOrigin>(e,"origin"),
            ReadOptionalMap(e, "architecturalTags"),
            Optional<HwClockDomain[]>(e,"clockDomains"));
    }

    private static HwNode ReadNode(JsonElement e, bool inInstances, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (e.ValueKind != JsonValueKind.Object)
            throw Refuse("HWI0402", "Node must be a tagged object.");
        string kind = Read<string>(e, "kind");
        if (kind == "bankedRam1r1w")
        {
            if (inInstances) throw Refuse("HWI0402", "Invalid instance.");
            return ReadBankedNodeV2(e, token);
        }
        string id = Read<string>(e, "id");
        HwSourceOrigin? origin = Optional<HwSourceOrigin>(e, "origin");
        if ((kind == "instance") != inInstances)
            throw Refuse("HWI0402", "Node/instance ownership mismatch.");
        switch (kind)
        {
            case "const":
                CheckProperties(e, token,"kind","id","type","bitPattern","origin");
                return new HwConstantNode(id,Read<HwBitVectorType>(e,"type"),Read<string>(e,"bitPattern"),origin);
            case "op":
                CheckProperties(e, token,"kind","id","opcode","operands","resultType","overflow","faults","origin");
                return new HwOperationNode(id,Read<string>(e,"opcode"),Read<string[]>(e,"operands"),
                    Read<HwBitVectorType>(e,"resultType"),Read<HwOverflowMode>(e,"overflow"),
                    Read<HwFaultSemantics>(e,"faults"),origin);
            case "mux":
                CheckProperties(e, token,"kind","id","condition","whenTrue","whenFalse","resultType","origin");
                return new HwMuxNode(id,Read<string>(e,"condition"),Read<string>(e,"whenTrue"),
                    Read<string>(e,"whenFalse"),Read<HwBitVectorType>(e,"resultType"),origin);
            case "romRead":
                if (ReadElement(e, "words").ValueKind != JsonValueKind.Array || ReadElement(e, "words").GetArrayLength() is < 1 or > 256)
                    throw Refuse("HWI0400", "ROM word count exceeds codec bounds.");
                CheckProperties(e, token,"kind","id","address","resultType","words","origin");
                return new HwRomReadNode(id,Read<string>(e,"address"),
                    Read<HwBitVectorType>(e,"resultType"),Read<ImmutableArray<string>>(e,"words"),origin);
            case "wire":
                CheckProperties(e, token,"kind","id","type","origin");
                return new HwWireNode(id,Read<HwBitVectorType>(e,"type"),origin);
            case "register":
                bool hasInitialValue = e.TryGetProperty("initialValue", out _);
                if (e.TryGetProperty("enablePolicy", out _))
                    CheckProperties(e, token, hasInitialValue ? ["kind","id","type","clock","nextValue","enable","reset","enablePolicy","initialValue","origin"] : ["kind","id","type","clock","nextValue","enable","reset","enablePolicy","origin"]);
                else CheckProperties(e, token, hasInitialValue ? ["kind","id","type","clock","nextValue","enable","reset","initialValue","origin"] : ["kind","id","type","clock","nextValue","enable","reset","origin"]);
                return new HwRegisterNode(id,Read<HwBitVectorType>(e,"type"),Read<string>(e,"clock"),
                    Read<string>(e,"nextValue"),Optional<string>(e,"enable"),
                    Optional<HwResetContract>(e,"reset"),origin,
                    e.TryGetProperty("enablePolicy", out _) ? Read<HwRegisterEnablePolicy>(e,"enablePolicy") : null,
                    e.TryGetProperty("initialValue", out _) ? Optional<string>(e,"initialValue") : null);
            case "memory":
                CheckProperties(e, token,"kind","id","contract","origin");
                return new HwMemoryNode(id,Read<HwMemoryContract>(e,"contract"),origin);
            case "ram1r1w":
                if (ReadElement(e, "initialBytes").ValueKind != JsonValueKind.String)
                    throw Refuse("HWI0400", "RAM image must be a string.");
                CheckProperties(e, token,"kind","id","contract","clock","readAddress","readEnable","writeAddress","writeData","writeEnable","initialBytes","origin");
                byte[] initialBytes = e.GetProperty("initialBytes").GetBytesFromBase64();
                if (initialBytes.Length > 4096) throw Refuse("HWI0400", "RAM image exceeds codec bound.");
                token.ThrowIfCancellationRequested();
                return new HwRam1R1WNode(id, Read<HwMemoryContract>(e,"contract"),
                    Read<string>(e,"clock"), Read<string>(e,"readAddress"),
                    Read<string>(e,"readEnable"), Read<string>(e,"writeAddress"),
                    Read<string>(e,"writeData"), Read<string>(e,"writeEnable"),
                    ImmutableArray.CreateRange(initialBytes), origin);
            case "channel":
                CheckProperties(e, token,"kind","id","payloadType","valid","ready","clockDomain","origin");
                return new HwChannelNode(id,Read<HwBitVectorType>(e,"payloadType"),
                    Read<string>(e,"valid"),Read<string>(e,"ready"),Read<string>(e,"clockDomain"),origin);
            case "assertion":
                CheckProperties(e, token,"kind","id","expression","clockDomain","scope","origin");
                return new HwAssertionNode(id,Read<string>(e,"expression"),Read<string>(e,"clockDomain"),
                    Read<string>(e,"scope"),origin);
            case "drive":
                CheckProperties(e, token,"kind","id","outputPort","value","origin");
                return new HwOutputDriveNode(id,Read<string>(e,"outputPort"),Read<string>(e,"value"),origin);
            case "instance":
                CheckProperties(e, token,"kind","id","moduleReference","portConnections","parameters","ipBindingId","origin");
                return new HwInstanceNode(id,Read<string>(e,"moduleReference"),
                    Read<Dictionary<string,string>>(e,"portConnections"),
                    Read<Dictionary<string,string>>(e,"parameters"),Optional<string>(e,"ipBindingId"),origin);
            default:
                throw Refuse("HWI0402", "Unknown HWIR node kind '" + kind + "'.");
        }
    }

    private static IReadOnlyDictionary<string,string>? ReadOptionalMap(JsonElement e, string property)
    {
        JsonElement child = ReadElement(e,property);
        if (child.ValueKind == JsonValueKind.Null) return null;
        return child.Deserialize<Dictionary<string,string>>(Options)
            ?? throw Refuse("HWI0400", "Null map.");
    }
    private static JsonElement ReadElement(JsonElement e, string property) =>
        e.TryGetProperty(property, out JsonElement v) ? v :
            throw Refuse("HWI0400", "Missing required key '" + property + "'.");
    private static T Read<T>(JsonElement e, string property) =>
        ReadElement(e,property).Deserialize<T>(Options) ??
            throw Refuse("HWI0400", "Null required key '" + property + "'.");
    private static T? Optional<T>(JsonElement e, string property) =>
        !e.TryGetProperty(property, out JsonElement value) || value.ValueKind == JsonValueKind.Null ? default :
            Read<T>(e, property);

    private static void CheckProperties(JsonElement e, CancellationToken token, params string[] allowed)
    {
        if (e.ValueKind != JsonValueKind.Object)
            throw Refuse("HWI0400", "Expected JSON object.");
        HashSet<string> known = allowed.ToHashSet(StringComparer.Ordinal);
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty property in e.EnumerateObject())
        {
            token.ThrowIfCancellationRequested();
            if (!known.Contains(property.Name) || !seen.Add(property.Name))
                throw Refuse("HWI0400", "Unknown or duplicate JSON property '" + property.Name + "'.");
            CheckNestedDuplicates(property.Value, token);
        }
        if (seen.Count != known.Count)
            throw Refuse("HWI0400", "Missing required JSON property.");
    }
    private static void CheckNestedDuplicates(JsonElement e, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        if (e.ValueKind == JsonValueKind.Array)
            foreach (JsonElement child in e.EnumerateArray()) CheckNestedDuplicates(child, token);
        if (e.ValueKind != JsonValueKind.Object) return;
        HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (JsonProperty prop in e.EnumerateObject())
        {
            token.ThrowIfCancellationRequested();
            if (!seen.Add(prop.Name))
                throw Refuse("HWI0400", "Duplicate JSON property '" + prop.Name + "'.");
            CheckNestedDuplicates(prop.Value, token);
        }
    }
    private sealed class LimitedStream(int limit) : MemoryStream
    {
        private void Check(int count)
        {
            if (count < 0 || Position > limit - (long)count)
                throw Refuse("HWI0400", "Canonical output exceeds its bound.");
        }
        public override void Write(byte[] buffer, int offset, int count) { Check(count); base.Write(buffer, offset, count); }
        public override void Write(ReadOnlySpan<byte> buffer) { Check(buffer.Length); base.Write(buffer); }
        public override void WriteByte(byte value) { Check(1); base.WriteByte(value); }
        public override void SetLength(long value) { if (value > limit) throw Refuse("HWI0400", "Canonical output exceeds its bound."); base.SetLength(value); }
    }
    private static HwCanonicalException Refuse(string code, string message) => new(code, message);
}
