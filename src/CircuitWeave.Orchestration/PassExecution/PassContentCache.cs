using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.HWIR;

namespace CircuitWeave.Orchestration.PassExecution;

/// <summary>
/// External trust boundary. No production implementation is bundled in P09:
/// the HWIR canonical serializer in main is not implemented. A fixture codec
/// may be injected for controlled tests, not for production qualification.
/// The implementation must encode every module field and specialization.
/// </summary>
public interface IQualifiedHardwareModuleCanonicalCodec
{
    string SchemaId { get; }
    string QualificationSha256 { get; }
    byte[] Serialize(HwModule module);
}

public sealed record HardwarePassCacheEntry(
    string InputSha256, string OutputSha256, HwModule Module);

public interface IHardwarePassContentCache
{
    bool TryGet(string key, out HardwarePassCacheEntry? entry);
    void Put(string key, HardwarePassCacheEntry entry);
}

/// <summary>
/// A bounded, in-process content store. Every cached HWIR object is detached;
/// cache entries are not certificates of hardware semantic equivalence.
/// </summary>
public sealed class BoundedHardwarePassMemoryCache : IHardwarePassContentCache
{
    private readonly int _maxEntries;
    private readonly Dictionary<string, HardwarePassCacheEntry> _entries =
        new(StringComparer.Ordinal);
    private readonly object _sync = new();

    public BoundedHardwarePassMemoryCache(int maxEntries = 128)
    {
        if (maxEntries is < 1 or > 100_000)
            throw new ArgumentOutOfRangeException(nameof(maxEntries));
        _maxEntries = maxEntries;
    }

    public int Count { get { lock (_sync) return _entries.Count; } }

    public bool TryGet(string key, out HardwarePassCacheEntry? entry)
    {
        lock (_sync)
        {
            if (_entries.TryGetValue(key, out HardwarePassCacheEntry? stored))
            {
                entry = stored with { Module =
                    DeterministicHardwarePassExecutor.Clone(stored.Module) };
                return true;
            }
            entry = null;
            return false;
        }
    }

    public void Put(string key, HardwarePassCacheEntry entry)
    {
        if (!PassContentCache.IsSha256(key) || entry is null || entry.Module is null)
            throw new ArgumentException("Invalid cache content.", nameof(entry));
        lock (_sync)
        {
            if (!_entries.ContainsKey(key) && _entries.Count == _maxEntries)
            {
                // Lexical eviction is reproducible, not an LRU/benchmark claim.
                string victim = _entries.Keys.OrderBy(k => k, StringComparer.Ordinal).First();
                _entries.Remove(victim);
            }
            _entries[key] = entry with { Module =
                DeterministicHardwarePassExecutor.Clone(entry.Module) };
        }
    }
}

/// <summary>
/// Cache is opt-in and must be accompanied by separately qualified canonical
/// bytes plus pinned toolchain and target digests. It is OFF by default.
/// </summary>
public sealed record HardwarePassCacheConfiguration(
    IHardwarePassContentCache Store,
    IQualifiedHardwareModuleCanonicalCodec Codec,
    string ToolchainSha256,
    string TargetSha256);

internal static class PassContentCache
{
    private const int MaxCanonicalModuleBytes = 16 * 1024 * 1024;

    internal static bool IsSha256(string? value) =>
        value is { Length: 64 } &&
        value.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f');

    internal static void ValidateConfiguration(HardwarePassCacheConfiguration config)
    {
        if (config.Store is null || config.Codec is null ||
            string.IsNullOrWhiteSpace(config.Codec.SchemaId) ||
            !IsSha256(config.Codec.QualificationSha256) ||
            !IsSha256(config.ToolchainSha256) ||
            !IsSha256(config.TargetSha256))
            throw new HardwarePassExecutionException("P09E007",
                "Cache requires an explicitly qualified canonical module codec, " +
                "qualification digest, pinned toolchain and target SHA-256.");
    }

    internal static string ModuleDigest(IQualifiedHardwareModuleCanonicalCodec codec,
        HwModule module) => Hash(CanonicalBytes(codec, module));

    private static byte[] CanonicalBytes(IQualifiedHardwareModuleCanonicalCodec codec,
        HwModule module)
    {
        // A codec is an external extension point, not an authority to mutate
        // live candidate state. Use detached copies and check replay stability.
        byte[] EncodeSafely()
        {
            HwModule owned = DeterministicHardwarePassExecutor.Clone(module);
            string before = DeterministicHardwarePassExecutor.Snapshot(owned);
            byte[]? bytes;
            try { bytes = codec.Serialize(owned); }
            catch (HardwarePassExecutionException) { throw; }
            catch (Exception ex)
            {
                throw new HardwarePassExecutionException("P09E007",
                    "Canonical module codec refused '" + module.Id + "' (" +
                    ex.GetType().Name + ").");
            }
            if (DeterministicHardwarePassExecutor.Snapshot(owned) != before)
                throw new HardwarePassExecutionException("P09E007",
                    "Canonical module codec mutated a module input.");
            if (bytes is null || bytes.Length is < 1 or > MaxCanonicalModuleBytes)
                throw new HardwarePassExecutionException("P09E007",
                    "Canonical codec returned an empty or oversized module.");
            return bytes;
        }

        byte[] first = EncodeSafely();
        byte[] second = EncodeSafely();
        if (!first.AsSpan().SequenceEqual(second))
            throw new HardwarePassExecutionException("P09E007",
                "Canonical module codec produced non-reproducible bytes.");
        // Successful local replay is only an additional refusal check.
        // It does NOT qualify the codec or establish complete HWIR coverage.
        return first;
    }

    internal static (string Key, string InputDigest) ComputeKey(
        HwDesign design, HwModule module,
        IReadOnlyDictionary<string, HwModule> children,
        ExecutableHardwareModulePass pass, HardwarePassCacheConfiguration config)
    {
        string input = Hash(CanonicalBytes(config.Codec, module));
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        void Add(ReadOnlySpan<byte> data)
        {
            Span<byte> length = stackalloc byte[4];
            BinaryPrimitives.WriteInt32LittleEndian(length, data.Length);
            hash.AppendData(length);
            hash.AppendData(data);
        }
        void AddString(string value) => Add(Encoding.UTF8.GetBytes(value));

        AddString("CircuitWeave/P09/module-pass-cache/v2");
        AddString(config.Codec.SchemaId);
        AddString(config.Codec.QualificationSha256);
        AddString(design.SchemaVersion);
        AddString(design.TopModule);
        AddString(module.Id);
        AddString(input);
        AddString(pass.Definition.Id);
        AddString(pass.Version);
        AddString(pass.OptionsSha256);
        // CW-INT-07: profile and exact options are executable inputs, not
        // just reporting labels. A profile/argv mutation must invalidate cache.
        AddString(pass.ProfileId ?? "");
        AddString(pass.ExactOptions ?? "");
        AddString(config.ToolchainSha256);
        AddString(config.TargetSha256);
        // Actual design toolchain supplements, rather than trusts, the pins.
        AddString(JsonSerializer.Serialize(design.Toolchain));
        AddString(pass.Effects.ToString());
        foreach (KeyValuePair<string, HwModule> child in children.OrderBy(k => k.Key, StringComparer.Ordinal))
        {
            AddString(child.Key);
            AddString(Hash(CanonicalBytes(config.Codec, child.Value)));
        }

        return (Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant(), input);
    }

    private static string Hash(byte[] bytes) =>
        Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
}
