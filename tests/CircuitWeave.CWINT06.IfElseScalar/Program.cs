using System.Numerics;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend.Roslyn;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Emit;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

const string Source = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                if (value == 0)
                    return 0x80;
                else
                    return value;
            }
        }
    }
    """;

const string WrongArmMutant = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                if (value == 0)
                    return 0x81;
                else
                    return value;
            }
        }
    }
    """;

const string EffectfulCondition = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                if (value++ == 0)
                    return 0x80;
                else
                    return value;
            }
        }
    }
    """;

const string ShortCircuitSource = """
    namespace CandidateIfElseScalar
    {
        public static class ShortCircuitExactSource
        {
            public static byte Select(bool left, bool right, bool extra)
            {
                if ((left && right) || extra)
                    return 0xA5;
                else
                    return 0x3C;
            }
        }
    }
    """;

const string ShortCircuitOperatorMutant = """
    namespace CandidateIfElseScalar
    {
        public static class ShortCircuitExactSource
        {
            public static byte Select(bool left, bool right, bool extra)
            {
                if ((left && right) && extra)
                    return 0xA5;
                else
                    return 0x3C;
            }
        }
    }
    """;

const string ShortCircuitArmMutant = """
    namespace CandidateIfElseScalar
    {
        public static class ShortCircuitExactSource
        {
            public static byte Select(bool left, bool right, bool extra)
            {
                if ((left && right) || extra)
                    return 0x3C;
                else
                    return 0xA5;
            }
        }
    }
    """;

const string ShortCircuitEffectfulRight = """
    namespace CandidateIfElseScalar
    {
        public static class ShortCircuitExactSource
        {
            public static byte Select(bool left, bool right, bool extra)
            {
                if (left && (right = extra))
                    return 0xA5;
                else
                    return 0x3C;
            }
        }
    }
    """;

const string ShortCircuitOverBound = """
    namespace CandidateIfElseScalar
    {
        public static class ShortCircuitExactSource
        {
            public static byte Select(bool left, bool right, bool extra)
            {
                if (((left && right) || extra) || !left)
                    return 0xA5;
                else
                    return 0x3C;
            }
        }
    }
    """;

const string AlphaRenamedOverload = """
    namespace RenamedNamespace
    {
        public static class RenamedContainer
        {
            public static byte Choose(ushort value) => (byte)(value ^ 0x55);

            public static byte Choose(byte value)
            {
                if (value == 0)
                    return 0x80;
                else
                    return value;
            }
        }
    }
    """;

const string SignedSource = """
    namespace CandidateIfElseScalar
    {
        public static class SignedExactSource
        {
            public static sbyte Select(sbyte value)
            {
                if (value < 0)
                    return -1;
                else
                    return value;
            }
        }
    }
    """;

const string SignedWrongArmMutant = """
    namespace CandidateIfElseScalar
    {
        public static class SignedExactSource
        {
            public static sbyte Select(sbyte value)
            {
                if (value < 0)
                    return 1;
                else
                    return value;
            }
        }
    }
    """;

const string SignedWrongComparisonMutant = """
    namespace CandidateIfElseScalar
    {
        public static class SignedExactSource
        {
            public static sbyte Select(sbyte value)
            {
                if (value <= 0)
                    return -1;
                else
                    return value;
            }
        }
    }
    """;

const string SignedSourceSha256 = "c86f90d13f4868aaac4b4e492144eff8d1d8a90f84cbf56aea17586ce90f8892";

const string DynamicNestedSource = """
    namespace CandidateIfElseScalar
    {
        public static class NestedExactSource
        {
            public static byte SelectNested(byte outer, byte inner)
            {
                if (outer == 0)
                {
                    if (inner == 0) return 0x10;
                    else return 0x20;
                }
                else
                {
                    if (inner == 0) return 0x30;
                    else return 0x40;
                }
            }
        }
    }
    """;

const string DynamicNestedEffectfulSource = """
    namespace CandidateIfElseScalar
    {
        public static class NestedExactSource
        {
            public static byte SelectNested(byte outer, byte inner)
            {
                if (outer == 0)
                {
                    if (inner++ == 0) return 0x10;
                    else return 0x20;
                }
                else
                {
                    if (inner == 0) return 0x30;
                    else return 0x40;
                }
            }
        }
    }
    """;

const string AssignedLocalMergeSource = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                byte result;
                if (value == 0)
                    result = 0x80;
                else
                    result = value;
                return result;
            }
        }
    }
    """;

const string AssignedLocalMergeWrongArmMutant = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                byte result;
                if (value == 0)
                    result = 0x81;
                else
                    result = value;
                return result;
            }
        }
    }
    """;

const string AssignedLocalMergeEffectful = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                byte result;
                if (value == 0)
                    result = value++;
                else
                    result = value;
                return result;
            }
        }
    }
    """;

const string TwoLocalBranchMergeSource = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                byte data, mask;
                if (value < 0x80)
                {
                    data = value;
                    mask = 0x40;
                }
                else
                {
                    data = value;
                    mask = 0x80;
                }
                return unchecked((byte)(data ^ mask));
            }
        }
    }
    """;

const string TwoLocalBranchMergeWrongArmMutant = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                byte data, mask;
                if (value < 0x80)
                {
                    data = value;
                    mask = 0x41;
                }
                else
                {
                    data = value;
                    mask = 0x80;
                }
                return unchecked((byte)(data ^ mask));
            }
        }
    }
    """;

const string TwoLocalBranchMergeMissingAssignment = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                byte data, mask;
                if (value < 0x80)
                {
                    data = value;
                    mask = 0x40;
                }
                else
                {
                    data = value;
                }
                return unchecked((byte)(data ^ mask));
            }
        }
    }
    """;

const string TwoLocalBranchMergeEffectful = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                byte data, mask;
                if (value < 0x80)
                {
                    data = value;
                    mask = value++;
                }
                else
                {
                    data = value;
                    mask = 0x80;
                }
                return unchecked((byte)(data ^ mask));
            }
        }
    }
    """;

const string TwoLocalBranchMergeWrongType = """
    namespace CandidateIfElseScalar
    {
        public static class ExactSource
        {
            public static byte Select(byte value)
            {
                byte data;
                short mask;
                if (value < 0x80)
                {
                    data = value;
                    mask = 0x40;
                }
                else
                {
                    data = value;
                    mask = 0x80;
                }
                return unchecked((byte)(data ^ mask));
            }
        }
    }
    """;

const string TwoLocalBranchMergeU16Source = """
    namespace CandidateIfElseScalar
    {
        public static class ExactU16Source
        {
            public static ushort SelectWord(ushort value)
            {
                ushort data, mask;
                if (value < 0x8000)
                {
                    data = value;
                    mask = 0x4000;
                }
                else
                {
                    data = value;
                    mask = 0x8000;
                }
                return unchecked((ushort)(data ^ mask));
            }
        }
    }
    """;

const string TwoLocalBranchMergeU16WrongArmMutant = """
    namespace CandidateIfElseScalar
    {
        public static class ExactU16Source
        {
            public static ushort SelectWord(ushort value)
            {
                ushort data, mask;
                if (value < 0x8000)
                {
                    data = value;
                    mask = 0x4001;
                }
                else
                {
                    data = value;
                    mask = 0x8000;
                }
                return unchecked((ushort)(data ^ mask));
            }
        }
    }
    """;

const string TwoLocalBranchMergeU16BoundaryMutant = """
    namespace CandidateIfElseScalar
    {
        public static class ExactU16Source
        {
            public static ushort SelectWord(ushort value)
            {
                ushort data, mask;
                if (value <= 0x8000)
                {
                    data = value;
                    mask = 0x4000;
                }
                else
                {
                    data = value;
                    mask = 0x8000;
                }
                return unchecked((ushort)(data ^ mask));
            }
        }
    }
    """;

const string TwoLocalBranchMergeU16EffectfulSelector = """
    namespace CandidateIfElseScalar
    {
        public static class ExactU16Source
        {
            public static ushort SelectWord(ushort value)
            {
                ushort data, mask;
                if (value++ < 0x8000)
                {
                    data = value;
                    mask = 0x4000;
                }
                else
                {
                    data = value;
                    mask = 0x8000;
                }
                return unchecked((ushort)(data ^ mask));
            }
        }
    }
    """;

const string TwoLocalBranchMergeU16WrongType = """
    namespace CandidateIfElseScalar
    {
        public static class ExactU16Source
        {
                public static ushort SelectWord(ushort value)
                {
                    ushort data;
                    short mask;
                    if (value < 0x8000)
                    {
                        data = value;
                        mask = 0x4000;
                    }
                    else
                    {
                        data = value;
                        mask = unchecked((short)0x8000);
                    }
                    return unchecked((ushort)(data ^ mask));
                }
        }
    }
    """;

const string SourcePath = "candidate/IfElseScalar.cs";
const string Repository = "urn:circuitweave:candidate-source:if-else-scalar";
const string AssemblyName = "CW_INT06_IfElseScalar";
byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
var toolchain = new HwToolchainIdentity("11.0.100", "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());

PrototypeRoslynCandidateResult Extract(string sourceText, string suffix = "")
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    string path = SourcePath + suffix;
    var inputs = new PinnedRoslynCandidateInputs(path, AssemblyName + suffix.Replace('.', '_'),
        [(path, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        "CandidateIfElseScalar.ExactSource", "Select", ["System.Byte"], "System.Byte");
    var binding = new HardwareBindingEntry
    {
        BindingId = "if-else-u8" + suffix.Replace('.', '-'),
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "if_else_u8",
            ModuleName = "if_else_u8", ResultWidth = 8,
            Signedness = "unsigned", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = source.Type + "." + source.Member + "(" +
        string.Join(',', source.ParameterTypes) + "):" + source.ReturnType;
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

PrototypeRoslynCandidateResult ExtractShortCircuit(string sourceText, string suffix = "")
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    string path = "candidate/IfElseScalarShortCircuit.cs" + suffix;
    var inputs = new PinnedRoslynCandidateInputs(path, AssemblyName + "_ShortCircuit" + suffix.Replace('.', '_'),
        [(path, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        "CandidateIfElseScalar.ShortCircuitExactSource", "Select",
        ["System.Boolean", "System.Boolean", "System.Boolean"], "System.Byte");
    var binding = new HardwareBindingEntry
    {
        BindingId = "if-else-u8-short-circuit" + suffix.Replace('.', '-'),
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "if_else_u8_short_circuit",
            ModuleName = "if_else_u8_short_circuit", ResultWidth = 8,
            Signedness = "unsigned", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = source.Type + "." + source.Member + "(" +
        string.Join(',', source.ParameterTypes) + "):" + source.ReturnType;
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

Func<bool, bool, bool, byte> CompileShortCircuitOracle(string sourceText)
{
    var compilation = CSharpCompilation.Create("IndependentOracle_ShortCircuit",
        [CSharpSyntaxTree.ParseText(sourceText,
            new CSharpParseOptions(LanguageVersion.CSharp15), "candidate/ShortCircuitOracle.cs", Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent short-circuit C# oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType("CandidateIfElseScalar.ShortCircuitExactSource")!;
    MethodInfo method = type.GetMethod("Select", [typeof(bool), typeof(bool), typeof(bool)]) ??
        throw new InvalidOperationException("Independent oracle method with exact (bool,bool,bool) signature was not found.");
    return method.CreateDelegate<Func<bool, bool, bool, byte>>();
}

PrototypeRoslynCandidateResult ExtractU16BranchMerge(string sourceText, string suffix = "")
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    string path = "candidate/IfElseScalarU16.cs" + suffix;
    const string typeName = "CandidateIfElseScalar.ExactU16Source";
    var inputs = new PinnedRoslynCandidateInputs(path, AssemblyName + "_U16" + suffix.Replace('.', '_'),
        [(path, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        typeName, "SelectWord", ["System.UInt16"], "System.UInt16");
    var binding = new HardwareBindingEntry
    {
        BindingId = "if-else-u16-two-local-merge" + suffix.Replace('.', '-'),
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "if_else_u16_two_local_merge",
            ModuleName = "if_else_u16_two_local_merge", ResultWidth = 16,
            Signedness = "unsigned", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = source.Type + "." + source.Member + "(" +
        string.Join(',', source.ParameterTypes) + "):" + source.ReturnType;
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

PrototypeRoslynCandidateResult ExtractRenamedMethod(string sourceText)
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    var inputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName + "_RenamedMethod",
        [(SourcePath, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        "CandidateIfElseScalar.ExactSource", "Choose", ["System.Byte"], "System.Byte");
    var binding = new HardwareBindingEntry
    {
        BindingId = "if-else-u8-renamed",
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "if_else_u8",
            ModuleName = "if_else_u8", ResultWidth = 8,
            Signedness = "unsigned", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    const string selector = "CandidateIfElseScalar.ExactSource.Choose(System.Byte):System.Byte";
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

PrototypeRoslynCandidateResult ExtractAlphaRenamedOverload(string sourceText)
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    const string path = "candidate/renamed/ValueTransform.cs";
    const string type = "RenamedNamespace.RenamedContainer";
    const string method = "Choose";
    var inputs = new PinnedRoslynCandidateInputs(path, AssemblyName + "_AlphaRenamed",
        [(path, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        type, method, ["System.Byte"], "System.Byte");
    var binding = new HardwareBindingEntry
    {
        BindingId = "if-else-u8-alpha-renamed-overload",
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "if_else_u8",
            ModuleName = "if_else_u8", ResultWidth = 8,
            Signedness = "unsigned", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    const string selector = "RenamedNamespace.RenamedContainer.Choose(System.Byte):System.Byte";
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

PrototypeRoslynCandidateResult ExtractSigned(string sourceText, string suffix = "")
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    string path = "candidate/SignedIfElseScalar.cs" + suffix;
    var inputs = new PinnedRoslynCandidateInputs(path, AssemblyName + "_Signed" + suffix.Replace('.', '_'),
        [(path, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        "CandidateIfElseScalar.SignedExactSource", "Select", ["System.SByte"], "System.SByte");
    var binding = new HardwareBindingEntry
    {
        BindingId = "if-else-i8" + suffix.Replace('.', '-'),
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "if_else_i8_signed_lt",
            ModuleName = "if_else_i8_signed_lt", ResultWidth = 8,
            Signedness = "signed", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    string selector = source.Type + "." + source.Member + "(" +
        string.Join(',', source.ParameterTypes) + "):" + source.ReturnType;
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

PrototypeRoslynCandidateResult ExtractDynamicNested(string sourceText, string suffix = "")
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(sourceText);
    const string path = "candidate/DynamicNestedReturns.cs";
    var inputs = new PinnedRoslynCandidateInputs(path, AssemblyName + "_DynamicNested" + suffix.Replace('.', '_'),
        [(path, sourceBytes, Sha(sourceBytes))], [("refs/corelib.dll", coreBytes, Sha(coreBytes))],
        languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished",
        "CandidateIfElseScalar.NestedExactSource", "SelectNested",
        ["System.Byte", "System.Byte"], "System.Byte");
    var binding = new HardwareBindingEntry
    {
        BindingId = "if-else-u8-dynamic-nested" + suffix.Replace('.', '-'),
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "if_else_u8_dynamic_nested",
            ModuleName = "if_else_u8_dynamic_nested", ResultWidth = 8,
            Signedness = "unsigned", Overflow = "wrap",
            LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    const string selector = "CandidateIfElseScalar.NestedExactSource.SelectNested(System.Byte,System.Byte):System.Byte";
    return new BoundedRoslynHardwareFrontend(inputs)
        .ExtractPrototypeCandidate(inputs.CreateRequest(toolchain, selector), binding);
}

Func<byte, byte, byte> CompileDynamicNestedOracle(string sourceText)
{
    var compilation = CSharpCompilation.Create("IndependentOracle_DynamicNested",
        [CSharpSyntaxTree.ParseText(sourceText,
            new CSharpParseOptions(LanguageVersion.CSharp15), "candidate/DynamicNestedReturns.cs", Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent dynamic nested C# oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType("CandidateIfElseScalar.NestedExactSource")!;
    MethodInfo method = type.GetMethod("SelectNested", [typeof(byte), typeof(byte)]) ??
        throw new InvalidOperationException("Independent oracle method with exact (byte,byte) signature was not found.");
    return method.CreateDelegate<Func<byte, byte, byte>>();
}

BigInteger Evaluate(HwDesign design, params byte[] inputs)
    => EvaluateBits(design, inputs.Select(input => new BigInteger(input)).ToArray());

BigInteger EvaluateBits(HwDesign design, params BigInteger[] inputs)
{
    HwModule module = design.Modules.Single();
    var values = new Dictionary<string, BigInteger>(StringComparer.Ordinal);
    var valueTypes = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal);
    HwPortContract[] inputPorts = module.Ports.Where(p => p.Direction == HwPortDirection.Input).ToArray();
    Require(inputPorts.Length == inputs.Length, "Candidate input arity differs from the semantic fixture.");
    for (int i = 0; i < inputs.Length; ++i)
    {
        values.Add(inputPorts[i].Name, inputs[i]);
        valueTypes.Add(inputPorts[i].Name, inputPorts[i].Type);
    }
    foreach (HwNode node in module.Nodes)
    {
        switch (node)
        {
            case HwConstantNode constant:
                values.Add(constant.Id, constant.BitPattern.Aggregate(BigInteger.Zero,
                    (value, bit) => value * 2 + (bit == '1' ? BigInteger.One : BigInteger.Zero)));
                valueTypes.Add(constant.Id, constant.Type);
                break;
            case HwOperationNode operation:
                BigInteger[] operands = operation.Operands.Select(id => values[id]).ToArray();
                BigInteger result = operation.Opcode switch
                {
                    "eq" => operands[0] == operands[1] ? BigInteger.One : BigInteger.Zero,
                    "lt_signed" => SignedValue(operands[0], valueTypes[operation.Operands[0]]) <
                        SignedValue(operands[1], valueTypes[operation.Operands[1]]) ? BigInteger.One : BigInteger.Zero,
                    "and" => operands[0] & operands[1],
                    "or" => operands[0] | operands[1],
                    "not" => ~operands[0],
                    "xor" => operands[0] ^ operands[1],
                    "sub" => operands[0] - operands[1],
                    "mux" => operands[0] != BigInteger.Zero ? operands[1] : operands[2],
                    "sext" => SignedValue(operands[0], valueTypes[operation.Operands[0]]),
                    "trunc" or "zext" or "bitcast" => operands[0],
                    _ => throw new InvalidOperationException("Unsupported if/else test opcode: " + operation.Opcode)
                };
                BigInteger mask = (BigInteger.One << operation.ResultType.Width) - BigInteger.One;
                values.Add(operation.Id, result & mask);
                valueTypes.Add(operation.Id, operation.ResultType);
                break;
        }
    }
    HwOutputDriveNode output = module.Nodes.OfType<HwOutputDriveNode>().Single();
    return values[output.Value];
}

Func<ushort, ushort> CompileU16BranchMergeOracle(string sourceText)
{
    var compilation = CSharpCompilation.Create("IndependentOracle_U16BranchMerge",
        [CSharpSyntaxTree.ParseText(sourceText,
            new CSharpParseOptions(LanguageVersion.CSharp15), "candidate/IfElseScalarU16.cs", Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent u16 branch-merge C# oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType("CandidateIfElseScalar.ExactU16Source")!;
    MethodInfo method = type.GetMethod("SelectWord", [typeof(ushort)]) ??
        throw new InvalidOperationException("Independent u16 oracle method with exact (ushort)->ushort signature was not found.");
    return method.CreateDelegate<Func<ushort, ushort>>();
}

static BigInteger SignedValue(BigInteger raw, HwBitVectorType type)
{
    BigInteger signBit = BigInteger.One << (type.Width - 1);
    return (raw & signBit) == BigInteger.Zero ? raw : raw - (BigInteger.One << type.Width);
}

BigInteger EvaluateSigned(HwDesign design, sbyte input) =>
    Evaluate(design, unchecked((byte)input));

Func<sbyte, sbyte> CompileSignedOracle(string sourceText)
{
    var compilation = CSharpCompilation.Create("IndependentOracle_SignedSelect",
        [CSharpSyntaxTree.ParseText(sourceText,
            new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent signed C# oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType("CandidateIfElseScalar.SignedExactSource")!;
    MethodInfo method = type.GetMethod("Select", [typeof(sbyte)]) ??
        throw new InvalidOperationException("Independent oracle method with exact sbyte signature was not found.");
    return method.CreateDelegate<Func<sbyte, sbyte>>();
}

T CompileOracle<T>(string sourceText, string typeName = "CandidateIfElseScalar.ExactSource",
    string methodName = "Select") where T : Delegate
{
    var compilation = CSharpCompilation.Create("IndependentOracle_Select",
        [CSharpSyntaxTree.ParseText(sourceText,
            new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    using var image = new MemoryStream();
    EmitResult result = compilation.Emit(image);
    Require(result.Success, "Independent C# oracle failed: " + string.Join(" | ",
        result.Diagnostics.Where(d => d.Severity == DiagnosticSeverity.Error).Take(8)));
    Type type = Assembly.Load(image.ToArray()).GetType(typeName)!;
    MethodInfo method = type.GetMethod(methodName, [typeof(byte)]) ??
        throw new InvalidOperationException("Independent oracle method with the exact byte signature was not found.");
    return (T)method.CreateDelegate(typeof(T));
}

string[] CompilerErrorCodes(string sourceText)
{
    var compilation = CSharpCompilation.Create("RefusalFixture",
        [CSharpSyntaxTree.ParseText(sourceText,
            new CSharpParseOptions(LanguageVersion.CSharp15), SourcePath, Encoding.UTF8)],
        [MetadataReference.CreateFromImage(coreBytes)],
        new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, deterministic: true, checkOverflow: false));
    return compilation.GetDiagnostics().Where(diagnostic => diagnostic.Severity == DiagnosticSeverity.Error)
        .Select(diagnostic => diagnostic.Id).ToArray();
}

var oracle = CompileOracle<Func<byte, byte>>(Source);
PrototypeRoslynCandidateResult candidate = Extract(Source);
Require(candidate.Status == "CandidateOnly" && candidate.SourceRevision == "NotEstablished" &&
        candidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        candidate.Extraction.CandidateDesign is not null,
    "Direct if/else candidate refused: " + string.Join(" | ",
        candidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign design = candidate.Extraction.CandidateDesign!;
for (int value = byte.MinValue; value <= byte.MaxValue; value++)
{
    byte input = (byte)value;
    byte actual = (byte)Evaluate(design, input);
    byte expected = oracle(input);
    Require(actual == expected, $"C# oracle mismatch at {input}: 0x{actual:X2} != 0x{expected:X2}");
}

var alphaRenamedOracle = CompileOracle<Func<byte, byte>>(AlphaRenamedOverload,
    "RenamedNamespace.RenamedContainer", "Choose");
PrototypeRoslynCandidateResult alphaRenamed = ExtractAlphaRenamedOverload(AlphaRenamedOverload);
Require(alphaRenamed.Status == "CandidateOnly" &&
        alphaRenamed.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        alphaRenamed.Extraction.CandidateDesign is not null &&
        alphaRenamed.Extraction.Admission.Symbol?.DeclaringType == "RenamedNamespace.RenamedContainer" &&
        alphaRenamed.Extraction.Admission.Symbol.Member == "Choose" &&
        alphaRenamed.Extraction.Admission.Symbol.ParameterTypes.SequenceEqual(["System.Byte"]),
    "Alpha-renamed namespace/type plus exact overloaded byte method did not lower: " + string.Join(" | ",
        alphaRenamed.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign alphaRenamedDesign = alphaRenamed.Extraction.CandidateDesign!;
for (int value = byte.MinValue; value <= byte.MaxValue; value++)
{
    byte input = (byte)value;
    byte actual = (byte)Evaluate(alphaRenamedDesign, input);
    byte expected = alphaRenamedOracle(input);
    Require(actual == expected, $"Alpha-renamed overload oracle mismatch at {input}: 0x{actual:X2} != 0x{expected:X2}");
}

string renamedSource = Source.Replace("Select", "Choose", StringComparison.Ordinal);
PrototypeRoslynCandidateResult renamed = ExtractRenamedMethod(renamedSource);
Require(renamed.Status == "CandidateOnly" &&
        renamed.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        renamed.Extraction.CandidateDesign is not null,
    "Renaming the method changed generic if/else lowering: " + string.Join(" | ",
        renamed.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign renamedDesign = renamed.Extraction.CandidateDesign!;
for (int value = byte.MinValue; value <= byte.MaxValue; value++)
{
    byte input = (byte)value;
    byte actual = (byte)Evaluate(renamedDesign, input);
    byte expected = oracle(input);
    Require(actual == expected, $"Renamed-method oracle mismatch at {input}: 0x{actual:X2} != 0x{expected:X2}");
}

PrototypeRoslynCandidateResult mutant = Extract(WrongArmMutant, ".mutant");
Require(mutant.Extraction.CandidateDesign is not null, "Wrong-arm mutant did not lower to a candidate.");
Require(Enumerable.Range(byte.MinValue, byte.MaxValue + 1).Select(value => (byte)value)
        .Any(input => (byte)Evaluate(mutant.Extraction.CandidateDesign!, input) != oracle(input)),
    "Independent C# oracle did not detect the if/else arm mutation.");

PrototypeRoslynCandidateResult effectful = Extract(EffectfulCondition, ".effectful");
Require(effectful.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
        effectful.Extraction.CandidateDesign is null,
    "An effectful if/else selector must refuse rather than lose C# evaluation order.");
Require(effectful.Extraction.Admission.Diagnostics.Count > 0,
    "Effectful if/else refusal must carry a diagnostic.");

Func<bool, bool, bool, byte> shortCircuitOracle = CompileShortCircuitOracle(ShortCircuitSource);
PrototypeRoslynCandidateResult shortCircuit = ExtractShortCircuit(ShortCircuitSource, ".short-circuit");
Require(shortCircuit.Status == "CandidateOnly" && shortCircuit.SourceRevision == "NotEstablished" &&
        shortCircuit.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        shortCircuit.Extraction.CandidateDesign is not null,
    "Bounded pure short-circuit selector refused: " + string.Join(" | ",
        shortCircuit.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
for (int left = 0; left <= 1; left++)
for (int right = 0; right <= 1; right++)
for (int extra = 0; extra <= 1; extra++)
{
    byte actual = (byte)Evaluate(shortCircuit.Extraction.CandidateDesign!, (byte)left, (byte)right,
        (byte)extra);
    byte expected = shortCircuitOracle(left != 0, right != 0, extra != 0);
    Require(actual == expected, $"Short-circuit C# oracle mismatch at ({left},{right},{extra}): " +
        $"0x{actual:X2} != 0x{expected:X2}");
}

Func<bool, bool, bool, byte> shortCircuitMutantOracle = CompileShortCircuitOracle(ShortCircuitOperatorMutant);
PrototypeRoslynCandidateResult shortCircuitMutant = ExtractShortCircuit(ShortCircuitOperatorMutant,
    ".short-circuit-mutant");
Require(shortCircuitMutant.Extraction.CandidateDesign is not null,
    "Short-circuit operator mutant did not lower to a candidate.");
Require(Enumerable.Range(0, 2).SelectMany(left => Enumerable.Range(0, 2).SelectMany(right =>
        Enumerable.Range(0, 2).Select(extra => (left, right, extra))))
        .Any(tuple => shortCircuitOracle(tuple.left != 0, tuple.right != 0, tuple.extra != 0) !=
                shortCircuitMutantOracle(tuple.left != 0, tuple.right != 0, tuple.extra != 0) &&
            (byte)Evaluate(shortCircuitMutant.Extraction.CandidateDesign!, (byte)tuple.left,
                (byte)tuple.right, (byte)tuple.extra) !=
                shortCircuitOracle(tuple.left != 0, tuple.right != 0, tuple.extra != 0)),
    "Independent C# oracle did not detect the short-circuit operator mutation.");

Func<bool, bool, bool, byte> shortCircuitArmMutantOracle = CompileShortCircuitOracle(ShortCircuitArmMutant);
PrototypeRoslynCandidateResult shortCircuitArmMutant = ExtractShortCircuit(ShortCircuitArmMutant,
    ".short-circuit-arm-mutant");
Require(shortCircuitArmMutant.Extraction.CandidateDesign is not null,
    "Short-circuit arm mutant did not lower to a candidate.");
Require(Enumerable.Range(0, 2).SelectMany(left => Enumerable.Range(0, 2).SelectMany(right =>
        Enumerable.Range(0, 2).Select(extra => (left, right, extra))))
        .Any(tuple => shortCircuitOracle(tuple.left != 0, tuple.right != 0, tuple.extra != 0) !=
                shortCircuitArmMutantOracle(tuple.left != 0, tuple.right != 0, tuple.extra != 0) &&
            (byte)Evaluate(shortCircuitArmMutant.Extraction.CandidateDesign!, (byte)tuple.left,
                (byte)tuple.right, (byte)tuple.extra) !=
                shortCircuitOracle(tuple.left != 0, tuple.right != 0, tuple.extra != 0)),
    "Independent C# oracle did not detect the short-circuit arm mutation.");

PrototypeRoslynCandidateResult effectfulShortCircuit = ExtractShortCircuit(ShortCircuitEffectfulRight,
    ".short-circuit-effectful");
Require(effectfulShortCircuit.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
        effectfulShortCircuit.Extraction.CandidateDesign is null,
    "An effectful short-circuit RHS must refuse rather than lose C# evaluation order.");
PrototypeRoslynCandidateResult overBoundShortCircuit = ExtractShortCircuit(ShortCircuitOverBound,
    ".short-circuit-over-bound");
Require(overBoundShortCircuit.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
        overBoundShortCircuit.Extraction.CandidateDesign is null,
    "A short-circuit selector over the bounded three-leaf profile must refuse.");

Func<sbyte, sbyte> signedOracle = CompileSignedOracle(SignedSource);
Require(Sha(Encoding.UTF8.GetBytes(SignedSource)) == SignedSourceSha256,
    "Signed i8 fixture source bytes differ from the pinned input.");
PrototypeRoslynCandidateResult signedCandidate = ExtractSigned(SignedSource);
Require(signedCandidate.Status == "CandidateOnly" && signedCandidate.SourceRevision == "NotEstablished" &&
        signedCandidate.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        signedCandidate.Extraction.CandidateDesign is not null,
    "Signed i8 if/else candidate refused: " + string.Join(" | ",
        signedCandidate.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign signedDesign = signedCandidate.Extraction.CandidateDesign!;
HwPrototypeValidationResult signedValidation = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(signedDesign);
Require(signedValidation.Accepted,
    "Signed i8 if/else candidate must pass fail-closed prototype HWIR validation: " +
    string.Join(" | ", signedValidation.Diagnostics.Select(d => d.Code + ":" + d.Message)));
PrototypeCandidatePayloadV1 signedPayload = PrototypeCandidatePayloadV1Codec.Create(signedValidation.Validated!);
byte[] signedPayloadBytes = PrototypeCandidatePayloadV1Codec.Serialize(signedPayload);
var signedPayloadRoundTrip = PrototypeCandidatePayloadV1Codec.Deserialize(signedPayloadBytes);
Require(signedPayloadBytes.SequenceEqual(PrototypeCandidatePayloadV1Codec.Serialize(signedPayloadRoundTrip.Artifact)) &&
        signedPayloadRoundTrip.Candidate.CandidateDesignDigest == signedValidation.Validated!.CandidateDesignDigest,
    "Signed i8 CandidateOnly payload must survive a byte-exact v1 round trip.");
for (int value = sbyte.MinValue; value <= sbyte.MaxValue; value++)
{
    sbyte input = (sbyte)value;
    sbyte actual = unchecked((sbyte)(byte)EvaluateSigned(signedDesign, input));
    sbyte expected = signedOracle(input);
    Require(actual == expected, $"Signed C# oracle mismatch at {input}: {actual} != {expected}");
}

PrototypeRoslynCandidateResult signedArmMutant = ExtractSigned(SignedWrongArmMutant, ".wrong-arm");
Require(signedArmMutant.Extraction.CandidateDesign is not null &&
        Enumerable.Range(sbyte.MinValue, byte.MaxValue + 1).Select(value => (sbyte)value)
            .Any(input => unchecked((sbyte)(byte)EvaluateSigned(signedArmMutant.Extraction.CandidateDesign!, input)) != signedOracle(input)),
    "Independent signed C# oracle did not detect the if/else return-arm mutation.");
PrototypeRoslynCandidateResult signedComparisonMutant = ExtractSigned(SignedWrongComparisonMutant, ".wrong-comparison");
Require(signedComparisonMutant.Extraction.CandidateDesign is not null &&
        Enumerable.Range(sbyte.MinValue, byte.MaxValue + 1).Select(value => (sbyte)value)
            .Any(input => unchecked((sbyte)(byte)EvaluateSigned(signedComparisonMutant.Extraction.CandidateDesign!, input)) != signedOracle(input)),
    "Independent signed C# oracle did not detect the signed comparison boundary mutation.");

Func<byte, byte, byte> dynamicNestedOracle = CompileDynamicNestedOracle(DynamicNestedSource);
PrototypeRoslynCandidateResult dynamicNested = ExtractDynamicNested(DynamicNestedSource);
Require(dynamicNested.Status == "CandidateOnly" &&
        dynamicNested.SourceRevision == "NotEstablished" &&
        dynamicNested.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        dynamicNested.Extraction.CandidateDesign is not null &&
        dynamicNested.Extraction.Admission.Symbol?.ParameterTypes.SequenceEqual(["System.Byte", "System.Byte"]) == true,
    "Fully dynamic nested direct-return tree did not lower with exact two-byte selector ownership: " +
    string.Join(" | ", dynamicNested.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
HwDesign dynamicNestedDesign = dynamicNested.Extraction.CandidateDesign!;
for (int outerValue = byte.MinValue; outerValue <= byte.MaxValue; ++outerValue)
for (int innerValue = byte.MinValue; innerValue <= byte.MaxValue; ++innerValue)
{
    byte outer = (byte)outerValue, inner = (byte)innerValue;
    byte actual = (byte)Evaluate(dynamicNestedDesign, outer, inner);
    byte expected = dynamicNestedOracle(outer, inner);
    Require(actual == expected,
        $"Fully dynamic nested return tree mismatch at outer={outer}, inner={inner}: {actual} != {expected}");
}
PrototypeRoslynCandidateResult nestedMuxMutant = ExtractDynamicNested(
    DynamicNestedSource.Replace("return 0x20;", "return 0x21;", StringComparison.Ordinal), ".mutated");
Require(nestedMuxMutant.Extraction.CandidateDesign is not null &&
        (byte)Evaluate(nestedMuxMutant.Extraction.CandidateDesign!, 0, 1) != dynamicNestedOracle(0, 1),
    "Nested return-arm mutation was not detected at its selected branch");
PrototypeRoslynCandidateResult dynamicNestedEffectful = ExtractDynamicNested(DynamicNestedEffectfulSource, ".effectful");
Require(dynamicNestedEffectful.Status == "Refused" &&
        dynamicNestedEffectful.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Effectful nested selector was not refused");

Func<byte, byte> assignedLocalMergeOracle = CompileOracle<Func<byte, byte>>(AssignedLocalMergeSource);
PrototypeRoslynCandidateResult assignedLocalMerge = Extract(AssignedLocalMergeSource, ".assigned-merge");
Require(assignedLocalMerge.Status == "CandidateOnly" &&
        assignedLocalMerge.SourceRevision == "NotEstablished" &&
        assignedLocalMerge.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        assignedLocalMerge.Extraction.CandidateDesign is not null,
    "Assigned-local branch merge did not lower as the bounded CandidateOnly profile: " +
    string.Join(" | ", assignedLocalMerge.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
for (int value = byte.MinValue; value <= byte.MaxValue; ++value)
{
    byte input = (byte)value;
    byte actual = (byte)Evaluate(assignedLocalMerge.Extraction.CandidateDesign!, input);
    byte expected = assignedLocalMergeOracle(input);
    Require(actual == expected, $"Assigned-local branch merge mismatch at {input}: {actual} != {expected}");
}
PrototypeRoslynCandidateResult assignedMergeMutant = Extract(AssignedLocalMergeWrongArmMutant, ".assigned-merge-mutant");
Require(assignedMergeMutant.Extraction.CandidateDesign is not null &&
        Enumerable.Range(byte.MinValue, byte.MaxValue + 1).Select(value => (byte)value)
            .Any(input => (byte)Evaluate(assignedMergeMutant.Extraction.CandidateDesign!, input) != assignedLocalMergeOracle(input)),
    "Independent C# oracle did not detect the assigned-local wrong-arm mutation.");
PrototypeRoslynCandidateResult assignedMergeEffectful = Extract(AssignedLocalMergeEffectful, ".assigned-merge-effectful");
Require(assignedMergeEffectful.Status == "Refused" &&
        assignedMergeEffectful.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "Effectful assignment in an assigned-local branch merge was not refused.");

Func<byte, byte> twoLocalMergeOracle = CompileOracle<Func<byte, byte>>(TwoLocalBranchMergeSource);
PrototypeRoslynCandidateResult twoLocalMerge = Extract(TwoLocalBranchMergeSource, ".two-local-merge");
Require(twoLocalMerge.Status == "CandidateOnly" &&
        twoLocalMerge.SourceRevision == "NotEstablished" &&
        twoLocalMerge.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        twoLocalMerge.Extraction.CandidateDesign is not null,
    "Two-local u8 branch merge did not lower as the bounded CandidateOnly profile: " +
    string.Join(" | ", twoLocalMerge.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
for (int value = byte.MinValue; value <= byte.MaxValue; ++value)
{
    byte input = (byte)value;
    byte actual = (byte)Evaluate(twoLocalMerge.Extraction.CandidateDesign!, input);
    byte expected = twoLocalMergeOracle(input);
    Require(actual == expected, $"Two-local u8 branch merge mismatch at {input}: {actual} != {expected}");
}
PrototypeRoslynCandidateResult twoLocalMergeMutant = Extract(
    TwoLocalBranchMergeWrongArmMutant, ".two-local-merge-mutant");
Require(twoLocalMergeMutant.Extraction.CandidateDesign is not null &&
        Enumerable.Range(byte.MinValue, byte.MaxValue + 1).Select(value => (byte)value)
            .Any(input => (byte)Evaluate(twoLocalMergeMutant.Extraction.CandidateDesign!, input) !=
                twoLocalMergeOracle(input)),
    "Independent C# oracle did not detect the two-local wrong-arm mutation.");
string[] unassignedErrors = CompilerErrorCodes(TwoLocalBranchMergeMissingAssignment);
Require(unassignedErrors.Contains("CS0165"),
    "The C# compiler did not reject a branch that leaves one merged local unassigned.");
PrototypeRoslynCandidateResult twoLocalMergeEffectful = Extract(
    TwoLocalBranchMergeEffectful, ".two-local-merge-effectful");
Require(twoLocalMergeEffectful.Status == "Refused" &&
        twoLocalMergeEffectful.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "An effectful assignment in a two-local branch merge was not refused.");
PrototypeRoslynCandidateResult twoLocalMergeWrongType = Extract(
    TwoLocalBranchMergeWrongType, ".two-local-merge-wrong-type");
Require(twoLocalMergeWrongType.Status == "Refused" &&
        twoLocalMergeWrongType.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "A two-local branch merge with a non-u8 merged local was not refused.");

Func<ushort, ushort> u16BranchMergeOracle = CompileU16BranchMergeOracle(TwoLocalBranchMergeU16Source);
PrototypeRoslynCandidateResult u16BranchMerge = ExtractU16BranchMerge(TwoLocalBranchMergeU16Source);
Require(u16BranchMerge.Status == "CandidateOnly" &&
        u16BranchMerge.SourceRevision == "NotEstablished" &&
        u16BranchMerge.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        u16BranchMerge.Extraction.CandidateDesign is not null,
    "Two-local u16 branch merge did not lower as the bounded CandidateOnly profile: " +
    string.Join(" | ", u16BranchMerge.Extraction.Admission.Diagnostics.Select(d => d.Code + ":" + d.Message)));
for (int value = ushort.MinValue; value <= ushort.MaxValue; ++value)
{
    ushort input = (ushort)value;
    ushort actual = (ushort)EvaluateBits(u16BranchMerge.Extraction.CandidateDesign!, new BigInteger(input));
    ushort expected = u16BranchMergeOracle(input);
    Require(actual == expected, $"Two-local u16 branch merge mismatch at 0x{input:X4}: 0x{actual:X4} != 0x{expected:X4}");
}
PrototypeRoslynCandidateResult u16WrongArmMutant = ExtractU16BranchMerge(
    TwoLocalBranchMergeU16WrongArmMutant, ".wrong-arm-mutant");
Require(u16WrongArmMutant.Extraction.CandidateDesign is not null &&
        (ushort)EvaluateBits(u16WrongArmMutant.Extraction.CandidateDesign!, new BigInteger(0x0000)) !=
            u16BranchMergeOracle(0x0000),
    "Independent u16 oracle did not detect the wrong-arm value mutation.");
PrototypeRoslynCandidateResult u16BoundaryMutant = ExtractU16BranchMerge(
    TwoLocalBranchMergeU16BoundaryMutant, ".boundary-mutant");
Require(u16BoundaryMutant.Extraction.CandidateDesign is not null &&
        (ushort)EvaluateBits(u16BoundaryMutant.Extraction.CandidateDesign!, new BigInteger(0x8000)) !=
            u16BranchMergeOracle(0x8000),
    "Independent u16 oracle did not detect the changed comparison boundary.");
PrototypeRoslynCandidateResult u16EffectfulSelector = ExtractU16BranchMerge(
    TwoLocalBranchMergeU16EffectfulSelector, ".effectful-selector");
Require(u16EffectfulSelector.Status == "Refused" &&
        u16EffectfulSelector.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "An effectful u16 branch-merge selector was not refused.");
PrototypeRoslynCandidateResult u16WrongType = ExtractU16BranchMerge(
    TwoLocalBranchMergeU16WrongType, ".wrong-type");
Require(u16WrongType.Status == "Refused" &&
        u16WrongType.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused,
    "A two-local u16 branch merge with a mismatched local type was not refused.");

Console.WriteLine("S1 bounded scalar branches: unsigned u8 and signed i8 direct returns, a two-level dynamic return tree, and one-/two-local u8/u16 uninitialized branch merges matched independent C# oracles over 256, 256, 65,536, 256, 256, and 65,536 inputs; bounded `(left && right) || extra` boolean selector matched all 8 inputs; operator and arm mutations detected; effectful RHS and four-leaf selector refused; alpha-rename/overload ownership and existing wrong-arm/boundary mutations detected; missed assignment, unsupported type, effectful selectors and merge assignments refused; CandidateOnly/sourceRevision=NotEstablished; prototype-payload-v1-roundtrip=Passed (" + signedPayloadBytes.Length + " bytes, sha256=" + Sha(signedPayloadBytes) + "); canonical HWIR/RTL=NotRun; signedSourceSha256=" + SignedSourceSha256 + "; assignedMergeSourceSha256=" + Sha(Encoding.UTF8.GetBytes(AssignedLocalMergeSource)) + "; twoLocalMergeSourceSha256=" + Sha(Encoding.UTF8.GetBytes(TwoLocalBranchMergeSource)) + "; twoLocalU16MergeSourceSha256=" + Sha(Encoding.UTF8.GetBytes(TwoLocalBranchMergeU16Source)) + ".");
