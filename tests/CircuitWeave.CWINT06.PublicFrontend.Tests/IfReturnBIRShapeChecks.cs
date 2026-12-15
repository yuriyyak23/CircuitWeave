using System.Security.Cryptography;
using System.Text;
using System.Numerics;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using CircuitWeave.Verification;

internal static class IfReturnBIRShapeChecks
{
    public static void Run()
    {
        const string path = "IfReturn.cs";
        const string source = "public static class IfReturn { public static uint Select(uint a, uint b) { if (a < b) return a; else return b; } }";
        byte[] sourceBytes = Encoding.UTF8.GetBytes(source);
        string[] referencePaths = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ??
            throw new InvalidOperationException("Runtime reference set is unavailable."))
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var metadata = referencePaths.Select((referencePath, index) =>
        {
            byte[] bytes = File.ReadAllBytes(referencePath);
            return ($"references/{index}.dll", bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
        }).ToArray();
        var inputs = new PinnedRoslynCandidateInputs(path, "IfReturn",
            [(path, sourceBytes, Convert.ToHexStringLower(SHA256.HashData(sourceBytes)))], metadata);
        var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "fixture",
            typeof(Microsoft.CodeAnalysis.CSharp.CSharpCompilation).Assembly.GetName().Version!.ToString());
        var sourceIdentity = inputs.DescribeSource("diagnostic-fixture", "0123456789abcdef0123456789abcdef01234567",
            "IfReturn", "Select", ["System.UInt32", "System.UInt32"], "System.UInt32");
        var binding = new HardwareBindingEntry
        {
            BindingId = "if-return-select",
            Source = sourceIdentity,
            Hardware = new HardwareBindingHardware
            {
                Kind = "combinational", SemanticId = "if-return-select", ModuleName = "if_return_select",
                ResultWidth = 32, Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0,
                InitiationInterval = 1
            },
            Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
        };
        var request = inputs.CreateRequest(toolchain,
            "IfReturn.Select(System.UInt32,System.UInt32):System.UInt32");
        var result = new BoundedRoslynHardwareFrontend(inputs).Extract(request, binding);
        HwModule module = result.CandidateDesign?.Modules.Single() ??
            throw new InvalidOperationException("Pinned direct-return fixture was not admitted: " +
                string.Join(" | ", result.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
        string[] nodes = module.Nodes.Select(node => node switch
        {
            HwOperationNode operation => $"op:{operation.Opcode}({string.Join(',', operation.Operands)}):{operation.ResultType}",
            HwMuxNode mux => $"mux:{mux.Condition}?{mux.WhenTrue}:{mux.WhenFalse}:{mux.ResultType}",
            HwOutputDriveNode output => $"out:{output.OutputPort}={output.Value}",
            HwConstantNode constant => $"const:{constant.BitPattern}:{constant.Type}",
            _ => node.GetType().Name
        }).ToArray();
        Console.WriteLine("DiagnosticOnly direct if/else public API shape: " + string.Join("; ", nodes));
        bool operationMux = module.Nodes.OfType<HwOperationNode>().Any(node => node.Opcode == "mux" &&
            node.Operands.Count == 3 && new[] { node.Operands[1], node.Operands[2] }
                .Order(StringComparer.Ordinal).SequenceEqual(new[] { "a", "b" }, StringComparer.Ordinal));
        bool structuralMux = module.Nodes.OfType<HwMuxNode>().Any(node => node.Condition.Length > 0 &&
            new[] { node.WhenTrue, node.WhenFalse }.Order(StringComparer.Ordinal)
                .SequenceEqual(new[] { "a", "b" }, StringComparer.Ordinal));
        bool sourceComparison = module.Nodes.OfType<HwOperationNode>().Any(node =>
            node.Opcode == "lt_unsigned" && node.Operands.SequenceEqual(new[] { "a", "b" }, StringComparer.Ordinal));
        var sampleValues = new uint[] { 0, 1, 2, 255, 256, 0x7fffffff, 0x80000000, uint.MaxValue };
        bool oracleMatches = sampleValues.All(a => sampleValues.All(b => Evaluate(module, a, b) == (a < b ? a : b)));
        if (result.Admission.Symbol?.Member != "Select" || !(operationMux || structuralMux) ||
            !sourceComparison || !oracleMatches)
            throw new InvalidOperationException("Direct if/else must project to typed unsigned comparison and mux; nodes=" +
                string.Join("; ", nodes));
        Console.WriteLine("DiagnosticOnly direct if/else BIR PASS; unsignedComparison=true; mux=true; samples=" +
            (sampleValues.Length * sampleValues.Length).ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    private static uint Evaluate(HwModule module, uint a, uint b)
    {
        var values = new Dictionary<string, HwScalarValue>(StringComparer.Ordinal)
        {
            ["a"] = new(new HwBitVectorType(32, HwSignedness.Unsigned), a),
            ["b"] = new(new HwBitVectorType(32, HwSignedness.Unsigned), b)
        };
        foreach (HwNode node in module.Nodes)
        {
            switch (node)
            {
                case HwConstantNode constant:
                    values[constant.Id] = new(constant.Type, Convert.ToUInt32(constant.BitPattern, 2));
                    break;
                case HwOperationNode operation:
                    if (operation.Opcode == "lt_unsigned")
                    {
                        HwScalarValue left = values[operation.Operands[0]];
                        HwScalarValue right = values[operation.Operands[1]];
                        values[operation.Id] = new(operation.ResultType,
                            left.Bits < right.Bits ? BigInteger.One : BigInteger.Zero);
                    }
                    else if (operation.Opcode == "mux")
                    {
                        HwScalarValue condition = values[operation.Operands[0]];
                        values[operation.Id] = new(operation.ResultType,
                            values[operation.Operands[condition.Bits.IsZero ? 2 : 1]].Bits);
                    }
                    else values[operation.Id] = HwScalarReferenceEvaluator.Evaluate(operation,
                        operation.Operands.Select(id => values[id]).ToArray());
                    break;
            }
        }
        HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
        return checked((uint)values[output.Value].Bits);
    }
}
