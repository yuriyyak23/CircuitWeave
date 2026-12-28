using CircuitWeave.Frontend.Roslyn;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

internal static class Fg01MultiRootRefusalChecks
{
    public static void Run()
    {
        const string path = "Pair.cs";
        string source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures",
            "fg01-public-multiroot-Pair.cs.txt"));
        byte[] sourceBytes = System.Text.Encoding.UTF8.GetBytes(source);
        string sourceSha = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(sourceBytes));
        byte[] coreLibrary = File.ReadAllBytes(typeof(object).Assembly.Location);
        var inputs = new PinnedRoslynCandidateInputs(path, "MultiRoot", sourceBytes, coreLibrary);
        var frontend = new BoundedRoslynHardwareFrontend(inputs);
        var compilation = inputs.Compile();
        IMethodSymbol pair = compilation.GetTypeByMetadataName("Roots")!.GetMembers("Pair")
            .OfType<IMethodSymbol>().Single();
        var selected = new PackedStateSelectionV1("MultiRoot", path, sourceSha,
            pair.GetDocumentationCommentId()!, 0, RefKind.None, 24,
            [new("Registers.PC", 0, 16), new("Registers.A", 16, 8)])
        { ReceiverDomain = PackedStateSelectionV1.NonNullSelectedPaths };
        PackedStateProjectionResultV1 result = frontend.AnalyzePackedState(selected);
        Require(!result.Accepted && result.StateSsa is null && result.Accesses.Count == 0 &&
            result.Refusal?.Contains("additional object input", StringComparison.OrdinalIgnoreCase) == true,
            "public multi-root analysis did not return the bounded additional-object refusal: " + result.Refusal);
        Require(inputs.MatchesSourcePin("MultiRoot", path, sourceSha), "Pair source pin was not retained");
        Console.WriteLine("FG01 public multi-root Pair refusal PASS (candidate-only; no BIR/HWIR/retirement).");
    }

    private static void Require(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
