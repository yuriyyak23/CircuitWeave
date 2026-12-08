using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Cli;

namespace CircuitWeave.WindowsAppContainerHost.Tests;

internal static class CSharpHlsTargetResolvedAnalyzerInventoryV1ReaderFixtures
{
    public static void Run()
    {
        CSharpHlsTargetResolvedAnalyzerInventoryV1Pins pins = new(
            "fixture-run-8080-001", "acba25512100f80b56fc3ccd14c65be55d94800cda77585c5f41a887e398f9be",
            "244210e48437b6556980a70249a99369934a352429034cef9d7bd253b3bf2c01",
            "eff5ed34d581a4b9b8bd90773907e61dd0072631394f0515983524c4327a879f",
            "11.0.100", "net11.0", "Release");
        CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin[] rows =
        [
            new(@"C:\sdk\11.0.100\analyzers\Example.Analyzers.dll", 3, "039058c6f2c0cb492c533b0a4d14ef77cc0f78abccced5287d84a1a2011cfb81"),
            new(@"C:\packages\example.generator\1.0.0\analyzers\Example.Generator.dll", 4, "c6d44cf418f610e3fe9e1d9294ff43def81c6cdcad6cbb1820cff48d3aa4355d")
        ];
        string fixtureDirectory = Path.Combine(AppContext.BaseDirectory, "fixtures", "csharp-hls-target-resolved-analyzer-inventory-v1");
        byte[] positive = File.ReadAllBytes(Path.Combine(fixtureDirectory, "positive-diagnostic.json"));
        if (!CSharpHlsTargetResolvedAnalyzerInventoryV1DiagnosticReader.TryRead(positive, Sha(positive), pins, rows,
                out CSharpHlsTargetResolvedAnalyzerInventoryV1DiagnosticResult? result, out string error))
            throw new InvalidDataException("Valid target-resolved analyzer fixture was refused: " + error);
        if (result is null || result.Qualification != "DiagnosticOnly" || result.Admission != "NotAdmitted" ||
            result.AnalyzerRowCount != 2 || !result.TargetListStructurallyBound || !result.AnalyzerRowsStructurallyBound)
            throw new InvalidDataException("Target-resolved analyzer fixture did not remain diagnostic-only and not admitted.");

        byte[] promoted = File.ReadAllBytes(Path.Combine(fixtureDirectory, "negative", "admission-promoted.json"));
        ExpectRefusal(promoted, pins, rows, "admission promotion");
        ExpectRefusal(Replace(positive, "\"cscRequested\": false", "\"cscRequested\": true"), pins, rows,
            "Csc request promotion");
        ExpectRefusal(Replace(positive, "\"ResolveLockFileAnalyzers\"", "\"ResolveTargetingPackAssets\""), pins, rows,
            "Target sequence mutation");
        ExpectRefusal(Replace(positive, "\"runId\": \"fixture-run-8080-001\"",
            "\"runId\": \"fixture-run-mutated\""), pins, rows, "Run ID mutation");
        ExpectRefusal(Replace(positive, "\"fullPath\": \"C:\\\\sdk\\\\11.0.100\\\\analyzers\\\\Example.Analyzers.dll\"",
            "\"fullPath\": \"C:\\\\sdk\\\\11.0.100\\\\analyzers\\\\Other.dll\""), pins, rows, "Analyzer path mutation");
        ExpectRefusal(Replace(positive, "\"qualification\": \"DiagnosticOnly\"",
            "\"qualification\": \"DiagnosticOnly\", \"qualification\": \"DiagnosticOnly\""), pins, rows,
            "Duplicate JSON member");
        ExpectRefusal(positive, pins, rows, "Wrong external document digest", Sha("wrong-document-sha"));
        ExpectRefusal(positive, pins with { ProjectAssetsSha256 = Sha("different-assets") }, rows,
            "External assets pin mutation");
    }

    private static void ExpectRefusal(byte[] bytes, CSharpHlsTargetResolvedAnalyzerInventoryV1Pins pins,
        IReadOnlyList<CSharpHlsTargetResolvedAnalyzerInventoryV1AnalyzerPin> rows, string label,
        string? expectedDocumentSha = null)
    {
        expectedDocumentSha ??= Sha(bytes);
        if (CSharpHlsTargetResolvedAnalyzerInventoryV1DiagnosticReader.TryRead(bytes, expectedDocumentSha, pins, rows,
                out _, out _))
            throw new InvalidDataException("Target-resolved analyzer inventory reader did not refuse: " + label + ".");
    }

    private static byte[] Replace(byte[] bytes, string search, string replacement)
    {
        string json = Encoding.UTF8.GetString(bytes);
        if (!json.Contains(search, StringComparison.Ordinal))
            throw new InvalidDataException("Target analyzer fixture mutation token not found: " + search);
        return Encoding.UTF8.GetBytes(json.Replace(search, replacement, StringComparison.Ordinal));
    }

    private static string Sha(string value) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
    private static string Sha(byte[] value) => Convert.ToHexStringLower(SHA256.HashData(value));
}
