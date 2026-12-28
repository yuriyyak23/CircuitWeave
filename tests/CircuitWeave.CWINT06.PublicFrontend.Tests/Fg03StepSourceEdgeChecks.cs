using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.Frontend.Roslyn.Behavioral;
using Microsoft.CodeAnalysis;

internal static class Fg03StepSourceEdgeChecks
{
    public static void Run()
    {
        string sample = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "../../../../../../CircuitWeave-Studio-main/samples/Actual8080/source/emu8080.Core"));
        if (!Directory.Exists(sample))
            sample = @"C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\samples\Actual8080\source\emu8080.Core";
        string[] names = ["Bus.cs", "Cpu.cs", "Flags.cs", "Memory.cs", "OpcodeFetch.cs", "Ops.cs", "Registers.cs", "Utils.cs"];
        var trees = names.Select(name => Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
            File.ReadAllText(Path.Combine(sample, name)), path: name)).ToArray();
        var references = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES"))!
            .Split(Path.PathSeparator).Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("emu8080.Core", trees,
            references, new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(
                Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        var errors = compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error).ToArray();
        if (errors.Length != 0)
            throw new InvalidOperationException("Actual8080 Step fixture did not compile: " + string.Join("; ", errors));
        var cpu = compilation.GetTypeByMetadataName("emu8080.Core.Cpu")!;
        var process = cpu.GetMembers("ProcessOp").OfType<IMethodSymbol>().Single();
        var step = cpu.GetMembers("Step").OfType<IMethodSymbol>().Single();
        var evidence = StepSourceBinding.BindProcessEdge(compilation, step, process, CancellationToken.None);
        if (evidence.SourcePath != "Cpu.cs" || evidence.CallLength <= 0 ||
            evidence.StepSymbol != step.GetDocumentationCommentId() ||
            evidence.ProcessSymbol != process.GetDocumentationCommentId())
            throw new InvalidOperationException("StepSourceBinding evidence does not match the Actual8080 Step edge.");
        string cpuText = File.ReadAllText(Path.Combine(sample, "Cpu.cs"));
        var mutatedTrees = names.Select(name => Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(
            name == "Cpu.cs" ? cpuText.Replace("return cycles;", "return cycles + 1;", StringComparison.Ordinal) :
                File.ReadAllText(Path.Combine(sample, name)), path: name)).ToArray();
        var mutatedCompilation = Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("emu8080.Core.Mutated",
            mutatedTrees, references, new Microsoft.CodeAnalysis.CSharp.CSharpCompilationOptions(
                Microsoft.CodeAnalysis.OutputKind.DynamicallyLinkedLibrary));
        var mutatedCpu = mutatedCompilation.GetTypeByMetadataName("emu8080.Core.Cpu")!;
        var mutatedStep = mutatedCpu.GetMembers("Step").OfType<IMethodSymbol>().Single();
        var mutatedProcess = mutatedCpu.GetMembers("ProcessOp").OfType<IMethodSymbol>().Single();
        try
        {
            _ = StepSourceBinding.BindProcessEdge(mutatedCompilation, mutatedStep, mutatedProcess, CancellationToken.None);
        }
        catch (InvalidDataException)
        {
            Console.WriteLine("FG-03 StepSourceBinding actual sample edge and mutation refusal PASS (source evidence only).");
            return;
        }
        throw new InvalidOperationException("StepSourceBinding accepted a mutated Step return path.");
    }
}
