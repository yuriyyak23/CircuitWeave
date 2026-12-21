using System.Security.Cryptography;
using CircuitWeave.Contracts;

namespace CircuitWeave.HWIR;

/// <summary>Source access identity supplied by the Roslyn analyzer, bound to one declared region.</summary>
public sealed record HwMemorySourceBindingV1(string RegionId, string SourceSymbolDigest,
    int ParameterOrdinal, string ParameterSymbol, HwMemorySsaAnalysisV1 Analysis,
    IReadOnlyList<HwMemoryEffectBlockV1> Blocks);

/// <summary>Explicit initial bytes and collision handling for one bounded synchronous RAM candidate.</summary>
public sealed record HwBoundedRamIntentV1(string ModuleId, string MemoryNodeId,
    ReadOnlyMemory<byte> InitialBytes, string InitialBytesSha256,
    string BoundsPolicy, string ConflictPolicy);

public enum HwBoundedRamPreflightStatus { Refused, Blocked }

public sealed record HwBoundedRamPreflightResultV1(HwBoundedRamPreflightStatus Status,
    int Depth, int AddressWidth, int WordWidth, int ReadCount, int WriteCount,
    int MemoryPhiCount, IReadOnlyList<string> PotentialReadWriteConflictBlocks,
    string? InitialBytesSha256, IReadOnlyList<HwDiagnostic> Diagnostics)
{
    public bool CanAdmitOrEmit => false;
}

/// <summary>
/// Static preflight for one explicit, single-module 1R/1W byte RAM. It never admits or
/// emits memory behavior because this input shape supplies no executable data dependencies.
/// </summary>
public sealed class HwBoundedRamProfilePreflightV1
{
    public const string BoundsPolicy = "PowerOfTwoFullAddressRange";
    public const string ConflictPolicy = "ExplicitReadDuringWrite";
    private const int MaximumDepth = 4096;
    private const int MaximumAccesses = 512;

    public HwBoundedRamPreflightResultV1 Inspect(HwDesign? design,
        HwSequentialIntentV1? sequentialIntent, HwBoundedRamIntentV1? ramIntent,
        HwMemorySourceBindingV1? source,
        CancellationToken cancellationToken = default)
    {
        List<HwDiagnostic> diagnostics = [];
        void Refuse(string code, string message) => diagnostics.Add(new(code, HwDiagnosticSeverity.Error, message));
        HwBoundedRamPreflightResultV1 Failure() => new(HwBoundedRamPreflightStatus.Refused,
            0, 0, 0, 0, 0, 0, [], null, diagnostics.AsReadOnly());

        if (design is null || sequentialIntent is null || ramIntent is null || source is null)
        {
            Refuse("CW-RAM-001", "Design, sequential intent, RAM intent, and source access binding are required.");
            return Failure();
        }
        cancellationToken.ThrowIfCancellationRequested();
        if (design.SchemaVersion != "hwir/v0.1" || design.Modules is not { Count: 1 } ||
            design.Modules[0] is not { } module || module.Id != design.TopModule ||
            module.Id != ramIntent.ModuleId || module.Instances.Count != 0)
        {
            Refuse("CW-RAM-002", "RAM profile requires exactly one selected top module and no hierarchy instances.");
            return Failure();
        }
        if (sequentialIntent.Version != HwSequentialIntentPreflight.ContractVersion ||
            !StringComparer.Ordinal.Equals(sequentialIntent.CanonicalHwirSha256,
                new CanonicalHwirSerializer().ComputeSha256(design)) || !IsDigest(sequentialIntent.GoldenSourceSha256))
        {
            Refuse("CW-RAM-003", "Sequential intent version or canonical HWIR digest does not bind this design.");
            return Failure();
        }
        HwSequentialIntentReview sequentialReview = new HwSequentialIntentPreflight()
            .Inspect(design, sequentialIntent, cancellationToken);
        if (sequentialReview.Status != HwSequentialIntentStatus.Blocked ||
            sequentialReview.Diagnostics.Any(diagnostic => diagnostic.Severity == HwDiagnosticSeverity.Error))
        {
            diagnostics.AddRange(sequentialReview.Diagnostics);
            if (diagnostics.Count == 0)
                Refuse("CW-RAM-014", "Existing sequential intent preflight did not preserve the blocked profile boundary.");
            return Failure();
        }

        HwMemoryNode[] memories = module.Nodes.OfType<HwMemoryNode>().ToArray();
        if (memories is not [var memory] || memory.Id != ramIntent.MemoryNodeId ||
            module.Nodes.Any(node => node is HwRegisterNode or HwChannelNode))
        {
            Refuse("CW-RAM-004", "The bounded RAM profile contains exactly one memory and no implicit register/channel state.");
            return Failure();
        }
        HwMemoryContract contract = memory.Contract;
        int addressWidth = AddressWidth(contract.Depth);
        if (contract.Depth is < 2 or > MaximumDepth || !HwMemoryRegionAnalyzerV1.IsPowerOfTwoExtent(contract.Depth) ||
            contract.WordWidth != 8 || contract.ReadPorts != 1 || contract.WritePorts != 1 ||
            contract.ReadLatency != 1 || contract.ByteEnable || contract.ClockDomain is null ||
            !Enum.IsDefined(contract.ReadDuringWrite) || contract.ReadDuringWrite == HwReadDuringWrite.Undefined ||
            module.Contract?.Kind != HwModuleKind.Clocked || module.Contract.Memory != contract ||
            module.Contract.Reset is not null ||
            sequentialIntent.Memories.Count != 1 || sequentialIntent.Clocks.Count != 1 ||
            sequentialIntent.Channels.Count != 0)
        {
            Refuse("CW-RAM-005", "RAM geometry, clocking, latency, ports, bounds, or read-during-write policy is outside the explicit 1R/1W profile.");
            return Failure();
        }

        HwSequentialMemoryIntent memoryBinding = sequentialIntent.Memories[0];
        HwSequentialClockIntent clock = sequentialIntent.Clocks[0];
        if (memoryBinding.ModuleId != module.Id || memoryBinding.MemoryNodeId != memory.Id ||
            clock.ModuleId != module.Id || clock.Edge != HwClockEdge.Rising ||
            clock.Reset is not null || clock.EnablePort is not null || clock.StallPort is not null ||
            contract.ClockDomain != clock.ClockPort || module.ClockDomains is not { Count: 1 } ||
            module.ClockDomains[0] != new HwClockDomain(clock.ClockPort, HwClockEdge.Rising, null) ||
            module.Contract.Timing is null || module.Contract.Timing.LatencyCycles != 1 ||
            module.Contract.Timing.InitiationInterval != 1 ||
            module.Contract.Timing.ClockDomain != clock.ClockPort)
        {
            Refuse("CW-RAM-006", "RAM must use one rising clock, no inferred reset/enable/stall, and explicit one-cycle read timing.");
            return Failure();
        }

        string[] boundPorts = [memoryBinding.ReadAddressPort, memoryBinding.ReadDataPort,
            memoryBinding.ReadEnablePort, memoryBinding.WriteAddressPort,
            memoryBinding.WriteDataPort, memoryBinding.WriteEnablePort];
        if (boundPorts.Any(string.IsNullOrWhiteSpace) || boundPorts.Distinct(StringComparer.Ordinal).Count() != 6 ||
            !Input(module, clock.ClockPort, 1, HwSignalKind.Clock) ||
            !Input(module, memoryBinding.ReadAddressPort, addressWidth, HwSignalKind.Data) ||
            !Output(module, memoryBinding.ReadDataPort, 8) ||
            !Input(module, memoryBinding.ReadEnablePort, 1, HwSignalKind.Data) ||
            !Input(module, memoryBinding.WriteAddressPort, addressWidth, HwSignalKind.Data) ||
            !Input(module, memoryBinding.WriteDataPort, 8, HwSignalKind.Data) ||
            !Input(module, memoryBinding.WriteEnablePort, 1, HwSignalKind.Data) ||
            module.Nodes.OfType<HwOutputDriveNode>().Any(drive => drive.OutputPort == memoryBinding.ReadDataPort) ||
            module.Contract.Ports is not { } contractPorts || contractPorts.Count != module.Ports.Count ||
            !contractPorts.OrderBy(port => port.Name, StringComparer.Ordinal)
                .SequenceEqual(module.Ports.OrderBy(port => port.Name, StringComparer.Ordinal)))
        {
            Refuse("CW-RAM-007", "Explicit 1R/1W ports must be unique, typed, directionally correct, and match the module contract.");
            return Failure();
        }

        if (ramIntent.BoundsPolicy != BoundsPolicy || ramIntent.ConflictPolicy != ConflictPolicy ||
            ramIntent.InitialBytes.Length != contract.Depth ||
            !IsDigest(ramIntent.InitialBytesSha256))
        {
            Refuse("CW-RAM-008", "RAM bounds, conflict, and complete initial-content policies must be explicitly declared.");
            return Failure();
        }
        byte[] initialSnapshot = ramIntent.InitialBytes.ToArray();
        string actualInitialDigest = Convert.ToHexString(SHA256.HashData(initialSnapshot)).ToLowerInvariant();
        if (!StringComparer.Ordinal.Equals(actualInitialDigest, ramIntent.InitialBytesSha256))
        {
            Refuse("CW-RAM-009", "Initial bytes do not match their SHA-256 pin.");
            return Failure();
        }

        if (source.RegionId != memory.Id || source.SourceSymbolDigest is not { Length: 64 } symbolDigest ||
            !IsDigest(symbolDigest) || source.ParameterOrdinal < 0 || string.IsNullOrWhiteSpace(source.ParameterSymbol) ||
            source.Analysis is not { Accepted: true } analysis || source.Blocks is null ||
            analysis.Accesses.Count > MaximumAccesses ||
            !StringComparer.Ordinal.Equals(module.Origin?.IdentityDigest, source.SourceSymbolDigest))
        {
            Refuse("CW-RAM-010", "Source access SSA must be accepted and bound to this memory region and exact module source symbol.");
            return Failure();
        }

        HashSet<string> sourceAccessIds = source.Blocks.SelectMany(block => block.Accesses).Select(access => access.Id)
            .ToHashSet(StringComparer.Ordinal);
        Dictionary<string, HwMemorySsaAccessV1> versionsByAccess = source.Analysis.Accesses
            .GroupBy(access => access.AccessId, StringComparer.Ordinal)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single(), StringComparer.Ordinal);
        HwMemoryAccessV1[] flattenedAccesses = source.Blocks.SelectMany(block => block.Accesses).ToArray();
        if (sourceAccessIds.Count != source.Analysis.Accesses.Count ||
            source.Analysis.Accesses.Any(access => !sourceAccessIds.Contains(access.AccessId)) ||
            source.Blocks.SelectMany(block => block.Accesses).Any(access => access.ViewId != memory.Id + ".whole" ||
                access.Length != 1 || access.Offset >= (ulong)contract.Depth) ||
            flattenedAccesses.Any(access => !versionsByAccess.TryGetValue(access.Id, out HwMemorySsaAccessV1? version) ||
                string.IsNullOrWhiteSpace(version.VersionBefore) || string.IsNullOrWhiteSpace(version.VersionAfter) ||
                (access.Kind == HwMemoryAccessKind.Read
                    ? version.ObservedVersion != version.VersionBefore || version.VersionAfter != version.VersionBefore
                    : version.ObservedVersion is not null || version.VersionAfter == version.VersionBefore)))
        {
            Refuse("CW-RAM-011", "Source access versions, view identity, or declared RAM bounds are inconsistent.");
            return Failure();
        }

        HwMemoryAccessV1[] accesses = flattenedAccesses;
        int readCount = accesses.Count(access => access.Kind == HwMemoryAccessKind.Read);
        int writeCount = accesses.Count(access => access.Kind == HwMemoryAccessKind.Write);
        string[] conflictBlocks = accesses.GroupBy(access => source.Blocks.Single(block =>
                block.Accesses.Any(item => item.Id == access.Id)).Id, StringComparer.Ordinal)
            .Where(group => group.Any(access => access.Kind == HwMemoryAccessKind.Read) &&
                group.Any(access => access.Kind == HwMemoryAccessKind.Write) &&
                group.Where(access => access.Kind == HwMemoryAccessKind.Read).Any(read =>
                    group.Where(access => access.Kind == HwMemoryAccessKind.Write).Any(write =>
                        read.Offset == write.Offset)))
            .Select(group => group.Key).Order(StringComparer.Ordinal).ToArray();

        // A structural RAM profile still cannot establish address-to-memory wiring or
        // execute the declared read-during-write/initialization semantics with hwir/v0.1.
        List<HwDiagnostic> blockedDiagnostics = new List<HwDiagnostic>
        {
            new("CW-RAM-012", HwDiagnosticSeverity.Warning,
                "The explicit 1R/1W RAM shape, initial bytes, and source memory SSA are structurally bound. This inspection does not bind source address/data expressions to an executable RAM read result.")
        };
        if (conflictBlocks.Length != 0)
            blockedDiagnostics.Add(new("CW-RAM-013", HwDiagnosticSeverity.Info,
                "Same-address read/write pairs occur in source CFG blocks " + string.Join(", ", conflictBlocks) +
                ". The declared read-during-write policy is retained, and no cycle assignment is inferred."));

        return new(HwBoundedRamPreflightStatus.Blocked, contract.Depth, addressWidth,
            contract.WordWidth, readCount, writeCount, analysis.Phis.Count,
            Array.AsReadOnly(conflictBlocks), actualInitialDigest, blockedDiagnostics.AsReadOnly());
    }

    private static bool Input(HwModule module, string name, int width, HwSignalKind kind) =>
        module.Ports.Any(port => port.Name == name && port.Direction == HwPortDirection.Input &&
            port.Kind == kind && port.Type == new HwBitVectorType(width));

    private static bool Output(HwModule module, string name, int width) =>
        module.Ports.Any(port => port.Name == name && port.Direction == HwPortDirection.Output &&
            port.Kind == HwSignalKind.Data && port.Type == new HwBitVectorType(width));

    private static int AddressWidth(int depth)
    {
        if (depth <= 1) return 0;
        int width = 0;
        for (int value = depth - 1; value > 0; value >>= 1) width++;
        return width;
    }

    private static bool IsDigest(string? value) => value is { Length: 64 } &&
        value.All(character => character is >= '0' and <= '9' or >= 'a' and <= 'f');
}
