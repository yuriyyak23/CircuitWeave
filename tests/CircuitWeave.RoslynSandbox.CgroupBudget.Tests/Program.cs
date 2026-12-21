using CircuitWeave.RoslynSandbox.Linux;

int assertions = 0;
void Check(bool condition, string description)
{
    if (!condition) throw new InvalidOperationException("FAIL: " + description);
    assertions++;
    Console.WriteLine("PASS: " + description);
}

void Refuses(IEnumerable<CgroupV2LimitSample> samples, string description)
{
    try
    {
        _ = CgroupV2EffectiveLimits.Reduce(samples);
    }
    catch (ArgumentException)
    {
        Check(true, description);
        return;
    }
    throw new InvalidOperationException("FAIL: " + description);
}

const long MiB = 1024 * 1024;
CgroupV2EffectiveLimitResult ancestorLimited = CgroupV2EffectiveLimits.Reduce([
    new("/host/attested-ancestor", 80_000, 100_000, CgroupV2LimitSample.Unlimited, CgroupV2LimitSample.UnlimitedPids),
    new("/host/attested-ancestor/delegated", 50_000, 100_000, 4 * 1024 * MiB, 128),
    new("/host/attested-ancestor/delegated/cw-worker", 100_000, 100_000, 1 * 1024 * MiB, 64)
]);
Check(ancestorLimited.MemoryMaxBytes == 1 * 1024 * MiB && ancestorLimited.PidsMax == 64,
    "attested ancestor and visible descendants all participate in memory and pids minima");

CgroupV2EffectiveLimitResult restrictiveMemory = CgroupV2EffectiveLimits.Reduce([
    new("/host/attested-hidden-parent", 100_000, 100_000, 256 * MiB, 512),
    new("/visible/delegated/worker", 100_000, 100_000, 2 * 1024 * MiB, 64)
]);
Check(restrictiveMemory.MemoryMaxBytes == 256 * MiB,
    "restrictive hidden 256 MiB ancestor dominates a larger child memory limit");

CgroupV2EffectiveLimitResult restrictiveCpu = CgroupV2EffectiveLimits.Reduce([
    new("/host/cpu-parent", 2_000_000, 1_000_000, 4096 * MiB, 128),
    new("/visible/cpu-child", 300_000, 1_000_000, 2048 * MiB, 64),
    new("/visible/cpu-leaf", 20_000, 100_000, 1024 * MiB, 32)
]);
Check(restrictiveCpu.CpuQuotaMicros == 20_000 && restrictiveCpu.CpuPeriodMicros == 100_000,
    "exact rational comparison selects the tightest ancestor CPU quota");

long nearLimit = long.MaxValue;
CgroupV2EffectiveLimitResult overflowSafeCpu = CgroupV2EffectiveLimits.Reduce([
    new("/host/near-one", nearLimit - 1, nearLimit, 1024 * MiB, 64),
    new("/visible/slightly-tighter", nearLimit - 2, nearLimit - 1, 1024 * MiB, 64)
]);
Check(overflowSafeCpu.CpuQuotaMicros == nearLimit - 2 &&
    overflowSafeCpu.CpuPeriodMicros == nearLimit - 1,
    "near-Int64 CPU ratios compare without cross-product overflow");

CgroupV2EffectiveLimitResult finiteAfterUnlimited = CgroupV2EffectiveLimits.Reduce([
    new("/host/unlimited", CgroupV2LimitSample.Unlimited, 100_000,
        CgroupV2LimitSample.Unlimited, CgroupV2LimitSample.UnlimitedPids),
    new("/visible/finite", 60_000, 100_000, 512 * MiB, 24)
]);
Check(finiteAfterUnlimited.CpuQuotaMicros == 60_000 && finiteAfterUnlimited.CpuPeriodMicros == 100_000 &&
    finiteAfterUnlimited.MemoryMaxBytes == 512 * MiB && finiteAfterUnlimited.PidsMax == 24,
    "finite controller limits dominate unlimited ancestor values");

CgroupV2EffectiveLimitResult reversed = CgroupV2EffectiveLimits.Reduce([
    new("/visible/finite", 60_000, 100_000, 512 * MiB, 24),
    new("/host/unlimited", CgroupV2LimitSample.Unlimited, 100_000,
        CgroupV2LimitSample.Unlimited, CgroupV2LimitSample.UnlimitedPids)
]);
Check(finiteAfterUnlimited.HierarchySha256 != reversed.HierarchySha256,
    "ordered hierarchy digest binds ancestor sample ordering");
Check(finiteAfterUnlimited.HierarchySha256.Length == 64 &&
    finiteAfterUnlimited.HierarchySha256.All(Uri.IsHexDigit),
    "hierarchy digest is lowercase SHA-256");

Refuses([], "empty hierarchy refuses");
Refuses([new("relative/path", 10_000, 100_000, 1024, 8)], "relative cgroup path refuses");
Refuses([new("/bad/../path", 10_000, 100_000, 1024, 8)], "path traversal segment refuses");
Refuses([new("/bad//path", 10_000, 100_000, 1024, 8)], "duplicate path separator refuses");
Refuses([new("/bad/quota", 0, 100_000, 1024, 8)], "zero CPU quota refuses");
Refuses([new("/bad/period", 10_000, 0, 1024, 8)], "zero CPU period refuses");
Refuses([new("/bad/memory", 10_000, 100_000, 0, 8)], "zero memory bound refuses");
Refuses([new("/bad/pids", 10_000, 100_000, 1024, 0)], "zero pids bound refuses");

Console.WriteLine($"CGROUP V2 EFFECTIVE LIMIT TESTS PASS ({assertions})");
return 0;
