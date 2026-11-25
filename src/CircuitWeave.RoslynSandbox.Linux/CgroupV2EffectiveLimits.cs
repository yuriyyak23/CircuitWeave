using System.Numerics;
using System.Security.Cryptography;
using System.Text.Json;

namespace CircuitWeave.RoslynSandbox.Linux;

/// <summary>
/// A sampled cgroup-v2 controller limit. Callers should provide samples in a deterministic
/// order from the attested outer ancestor through the visible leaf cgroup.
/// </summary>
public sealed record CgroupV2LimitSample(
    string Path,
    long CpuQuotaMicros,
    long CpuPeriodMicros,
    long MemoryMaxBytes,
    int PidsMax)
{
    /// <summary>Sentinel used when a controller reports an unlimited value.</summary>
    public const long Unlimited = long.MaxValue;
    /// <summary>Sentinel used when pids.max is unlimited.</summary>
    public const int UnlimitedPids = int.MaxValue;
}

/// <summary>The effective minimum controller bounds and digest of the ordered input chain.</summary>
public sealed record CgroupV2EffectiveLimitResult(
    long CpuQuotaMicros,
    long CpuPeriodMicros,
    long MemoryMaxBytes,
    int PidsMax,
    int SampleCount,
    string HierarchySha256);

/// <summary>
/// Pure reducer for cgroup-v2 hierarchical limits. An externally attested hidden ancestor is
/// represented by an ordinary first sample so it participates in the same minimum and digest.
/// </summary>
public static class CgroupV2EffectiveLimits
{
    /// <summary>
    /// Computes the strictest CPU quota ratio, memory.max, and pids.max across an ordered chain.
    /// An empty chain or malformed sample is rejected.
    /// </summary>
    public static CgroupV2EffectiveLimitResult Reduce(IEnumerable<CgroupV2LimitSample> orderedSamples)
    {
        ArgumentNullException.ThrowIfNull(orderedSamples);
        CgroupV2LimitSample[] samples = orderedSamples.ToArray();
        if (samples.Length == 0)
            throw new ArgumentException("At least one cgroup limit sample is required.", nameof(orderedSamples));

        CgroupV2LimitSample? tightestCpu = null;
        long memoryMax = CgroupV2LimitSample.Unlimited;
        int pidsMax = CgroupV2LimitSample.UnlimitedPids;
        foreach (CgroupV2LimitSample sample in samples)
        {
            Validate(sample);
            if (tightestCpu is null || IsTighterCpu(sample, tightestCpu))
                tightestCpu = sample;
            if (sample.MemoryMaxBytes < memoryMax)
                memoryMax = sample.MemoryMaxBytes;
            if (sample.PidsMax < pidsMax)
                pidsMax = sample.PidsMax;
        }

        CgroupV2LimitSample cpu = tightestCpu!;
        if (cpu.CpuQuotaMicros == CgroupV2LimitSample.Unlimited)
        {
            // Canonical representation for an all-unlimited CPU chain.
            cpu = cpu with { CpuPeriodMicros = 1 };
        }

        byte[] canonical = JsonSerializer.SerializeToUtf8Bytes(samples);
        string digest = Convert.ToHexString(SHA256.HashData(canonical)).ToLowerInvariant();
        return new CgroupV2EffectiveLimitResult(cpu.CpuQuotaMicros, cpu.CpuPeriodMicros,
            memoryMax, pidsMax, samples.Length, digest);
    }

    private static bool IsTighterCpu(CgroupV2LimitSample candidate, CgroupV2LimitSample current)
    {
        long unlimited = CgroupV2LimitSample.Unlimited;
        if (candidate.CpuQuotaMicros == unlimited) return false;
        if (current.CpuQuotaMicros == unlimited) return true;

        // BigInteger makes this exact for all positive Int64 quota/period values without
        // overflowing the cross-products used to compare rational CPU shares.
        return (BigInteger)candidate.CpuQuotaMicros * current.CpuPeriodMicros <
            (BigInteger)current.CpuQuotaMicros * candidate.CpuPeriodMicros;
    }

    private static void Validate(CgroupV2LimitSample? sample)
    {
        if (sample is null)
            throw new ArgumentException("A cgroup limit sample is null.", nameof(sample));
        if (!IsNormalizedAbsolutePath(sample.Path))
            throw new ArgumentException("Cgroup sample path must be a normalized absolute path.", nameof(sample));
        if (sample.CpuQuotaMicros < 1 || sample.CpuPeriodMicros < 1 ||
            sample.MemoryMaxBytes < 1 || sample.PidsMax < 1)
            throw new ArgumentOutOfRangeException(nameof(sample), "Cgroup limits must be positive or use the unlimited sentinel.");
    }

    private static bool IsNormalizedAbsolutePath(string path)
    {
        if (string.IsNullOrEmpty(path) || path[0] != '/' || path.Contains('\0')) return false;
        if (path == "/") return true;
        string[] segments = path.Split('/');
        return !segments.Skip(1).Any(segment => segment.Length == 0 || segment is "." or "..");
    }
}
