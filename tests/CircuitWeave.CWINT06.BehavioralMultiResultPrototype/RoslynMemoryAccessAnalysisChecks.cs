using System.Text;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;

namespace CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

internal static class RoslynMemoryAccessAnalysisChecks
{
    private const string Repository = "diagnostic-fixture";
    private const string Commit = "0123456789abcdef0123456789abcdef01234567";
    private const string SourcePath = "MemoryFixture.cs";

    public static void Run()
    {
        const string positiveSource = """
            public static class MemoryFixture
            {
                public static byte Exchange(byte[] memory, byte value)
                {
                    byte previous = memory[0];
                    memory[1] = value;
                    return previous;
                }
            }
            """;
        var (frontend, bindingSource) = Build(positiveSource,
            "Exchange", ["byte[]", "System.Byte"]);
        var region = new HwMemoryRegionV1("bytes", 4);
        var view = new HwMemoryViewV1("bytes.whole", "bytes", 0, 4);
        SourceMemoryAccessReportV1 positive = frontend.AnalyzeMemoryAccesses(bindingSource, 0, region, view);
        Require(positive.SymbolDigest is { Length: 64 } && positive.Analysis.Accepted &&
            positive.Accesses.Select(access => (access.Kind, access.Offset, access.SequenceOrder)).SequenceEqual(
                new[] { (HwMemoryAccessKind.Read, 0UL, 0L), (HwMemoryAccessKind.Write, 1UL, 1L) }) &&
            positive.Analysis.Versions.Select(version =>
                (version.VersionBefore, version.VersionAfter, version.ObservedVersion)).SequenceEqual(
                new[] { (0L, 0L, (long?)0), (0L, 1L, (long?)null) }),
            "Pinned constant-index byte read/write did not preserve source order and region versions.");

        const string dynamicIndex = """
            public static class MemoryFixture
            {
                public static byte Read(byte[] memory, int index) => memory[index];
            }
            """;
        Refuse(dynamicIndex, "Read", ["byte[]", "System.Int32"], region, view,
            "dynamic index");

        const string alias = """
            public static class MemoryFixture
            {
                public static byte Read(byte[] memory)
                {
                    byte[] alias = memory;
                    return alias[0];
                }
            }
            """;
        Refuse(alias, "Read", ["byte[]"], region, view, "array alias");

        const string conditional = """
            public static class MemoryFixture
            {
                public static void Write(byte[] memory, bool enable, byte value)
                {
                    if (enable) memory[0] = value;
                }
            }
            """;
        Refuse(conditional, "Write", ["byte[]", "System.Boolean", "System.Byte"],
            region, view, "conditional access");

        const string outOfBounds = """
            public static class MemoryFixture
            {
                public static byte Read(byte[] memory) => memory[4];
            }
            """;
        var (boundsFrontend, boundsSource) = Build(outOfBounds, "Read", ["byte[]"]);
        SourceMemoryAccessReportV1 bounds = boundsFrontend.AnalyzeMemoryAccesses(boundsSource, 0, region, view);
        Require(bounds.SymbolDigest is { Length: 64 } && !bounds.Analysis.Accepted &&
            bounds.Analysis.Diagnostics.Any(diagnostic => diagnostic.Code == "HWMEM0001"),
            "A constant source access outside the explicitly bounded memory view did not produce a region refusal.");

        Console.WriteLine("DiagnosticOnly Roslyn memory access analysis PASS; orderedReadWrite=passed; " +
            "refusals=dynamicIndex/alias/conditional; bounds=refused");
    }

    private static (BoundedRoslynHardwareFrontend Frontend, HardwareBindingSource Source) Build(
        string source, string member, IReadOnlyList<string> parameters)
    {
        byte[] sourceBytes = Encoding.UTF8.GetBytes(source);
        string[] requiredReferences = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ??
            throw new InvalidOperationException("Runtime reference set is unavailable."))
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var metadata = requiredReferences.Select((path, index) =>
        {
            byte[] bytes = File.ReadAllBytes(path);
            return ($"references/{index}.dll", bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        }).ToArray();
        var inputs = new PinnedRoslynCandidateInputs(SourcePath, "MemoryFixture",
            [(SourcePath, sourceBytes, Convert.ToHexStringLower(SHA256.HashData(sourceBytes)))], metadata);
        HardwareBindingSource binding = inputs.DescribeSource(Repository, Commit, "MemoryFixture",
            member, parameters, member == "Write" ? "System.Void" : "System.Byte");
        return (new BoundedRoslynHardwareFrontend(inputs), binding);
    }

    private static void Refuse(string source, string member, IReadOnlyList<string> parameters,
        HwMemoryRegionV1 region, HwMemoryViewV1 view, string label)
    {
        var (frontend, binding) = Build(source, member, parameters);
        SourceMemoryAccessReportV1 result = frontend.AnalyzeMemoryAccesses(binding, 0, region, view);
        Require(result.SymbolDigest is null && !result.Analysis.Accepted &&
            result.Analysis.Diagnostics.Any(diagnostic => diagnostic.Code == "HWMEM0002"),
            $"Unsupported memory source shape was not refused ({label}).");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
