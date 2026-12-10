using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn;
using Microsoft.CodeAnalysis.CSharp;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

const string SourcePath = "fixture/StatefulCounter.cs";
const string AssemblyName = "CWINT06_ImplicitStaticStateRefusal";
const string Repository = "urn:circuitweave:test-only:implicit-static-state-refusal";
const string TypeName = "StatefulCounter";
const string Source = """
    public static class StatefulCounter
    {
        private static ulong Counter;

        public static ulong Echo(ulong input) => input;

        public static ulong Advance(ulong delta)
        {
            Counter = unchecked(Counter + delta);
            return Counter;
        }

        public static ulong Increment(ulong ignored)
        {
            Counter++;
            return Counter;
        }

        public static ulong Read(ulong ignored) => Counter;
    }
    """;

byte[] coreBytes = File.ReadAllBytes(typeof(object).Assembly.Location);
var toolchain = new HwToolchainIdentity("11.0.101", "15.0", "hwp-scalar-v1", "circt",
    typeof(CSharpCompilation).Assembly.GetName().Version!.ToString());
byte[] fixtureSourceBytes = Encoding.UTF8.GetBytes(Source);
Console.WriteLine($"SOURCE_PIN {SourcePath} {fixtureSourceBytes.Length} {Sha(fixtureSourceBytes)}");
Console.WriteLine($"TOOLCHAIN sdk={toolchain.SdkVersion} csharp={toolchain.LanguageVersion} roslyn={toolchain.RoslynVersion}");

PrototypeRoslynCandidateResult Extract(string methodName)
{
    byte[] sourceBytes = Encoding.UTF8.GetBytes(Source);
    var inputs = new PinnedRoslynCandidateInputs(SourcePath, AssemblyName,
        [(SourcePath, sourceBytes, Sha(sourceBytes))],
        [("refs/corelib.dll", coreBytes, Sha(coreBytes))], languageVersion: "15.0", outputType: "Library");
    HardwareBindingSource source = inputs.DescribeSource(Repository, "NotEstablished", TypeName,
        methodName, ["System.UInt64"], "System.UInt64");
    string selector = $"{TypeName}.{methodName}(System.UInt64):System.UInt64";
    Require(source.Repository == Repository && source.Commit == "NotEstablished" &&
            source.Path == SourcePath && source.Assembly == AssemblyName && source.Type == TypeName &&
            source.Member == methodName && source.MemberKind == "method" &&
            source.ParameterTypes.SequenceEqual(["System.UInt64"]) && source.ReturnType == "System.UInt64" &&
            source.GenericArity == 0 && !string.IsNullOrWhiteSpace(source.SourceDigest) &&
            !string.IsNullOrWhiteSpace(source.SymbolDigest),
        $"{methodName} did not bind the exact owned source method and its source/symbol digests.");
    Console.WriteLine($"SYMBOL_PIN {selector} source={source.SourceDigest} symbol={source.SymbolDigest}");
    var binding = new HardwareBindingEntry
    {
        BindingId = "state-refusal-" + methodName,
        Source = source,
        Hardware = new HardwareBindingHardware
        {
            Kind = "combinational", SemanticId = "test-only-state-refusal",
            ModuleName = "counter_" + methodName.ToLowerInvariant(), ResultWidth = 64,
            Signedness = "unsigned", Overflow = "wrap", LatencyCycles = 0, InitiationInterval = 1
        },
        Policy = new HardwareBindingPolicy { LanguageProfile = "hwp-scalar-v1" }
    };
    HardwareSourceRequest request = inputs.CreateRequest(toolchain, selector);
    Require(request.RootSelectors.SequenceEqual([selector]),
        $"{methodName} request did not retain the exact owned root selector.");
    return new BoundedRoslynHardwareFrontend(inputs).ExtractPrototypeCandidate(request, binding);
}

PrototypeRoslynCandidateResult echo = Extract("Echo");
Require(echo.Status == "CandidateOnly" &&
        echo.Extraction.Admission.Verdict == HwAdmissionVerdict.Admitted &&
        echo.Extraction.CandidateDesign is not null,
    "The stateless same-signature control method should remain CandidateOnly.");

foreach ((string method, string expectedCode) in new[]
         {
             ("Advance", "HWR0402"), ("Increment", "HWR0407"), ("Read", "HWR0407")
         })
{
    PrototypeRoslynCandidateResult result = Extract(method);
    Require(result.Status == "Refused" && result.SourceRevision == "NotEstablished" &&
            result.Extraction.Admission.Verdict == HwAdmissionVerdict.Refused &&
            result.Extraction.CandidateDesign is null && result.Extraction.SourceMaps.Count == 0,
        $"{method} must refuse without a candidate design, source-map/HWIR handoff, or revision claim.");
    Require(result.Diagnostics.Any(diagnostic => diagnostic.Code == expectedCode),
        $"{method} must retain the expected fail-closed effect diagnostic {expectedCode}; got " +
        string.Join(",", result.Diagnostics.Select(diagnostic => diagnostic.Code)));
}

Console.WriteLine("PASS implicit state boundary: Echo CandidateOnly; Advance refused HWR0402, Increment refused HWR0407, Read refused HWR0407; no stateful candidate/source maps; S3 remains open per ADR-0020.");
