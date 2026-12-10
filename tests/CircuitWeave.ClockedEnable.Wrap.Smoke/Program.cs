using System.Globalization;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using CircuitWeave.Backend.Circt;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;

static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

static string Sha(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));
static string Bits(ulong value) => string.Concat(Enumerable.Range(0, 64)
    .Select(bit => ((value >> (63 - bit)) & 1UL) == 1 ? '1' : '0'));

if (args.Length != 1 || !Path.IsPathFullyQualified(args[0]) || Directory.Exists(args[0]))
    throw new ArgumentException("Expected a new absolute output directory.");

const ulong Initial = ulong.MaxValue;
const string ModuleId = "source_event_counter";
var bit = new HwBitVectorType(1, HwSignedness.Unsigned);
var u64 = new HwBitVectorType(64, HwSignedness.Unsigned);
var origin = new HwSourceOrigin("synthetic", new string('a', 40), "fixture.cs", "fixture",
    "WrapCounter", "Count", new string('b', 64), HwSourceRole.Primary);
HwPortContract[] ports =
[
    new("step_clk", HwPortDirection.Input, bit, HwSignalKind.Clock, "step_clk"),
    new("advance", HwPortDirection.Input, bit),
    new("count_out", HwPortDirection.Output, u64)
];
var contract = new HwHardwareContract("source-initialized-event-counter.v1", HwModuleKind.Clocked, ports,
    new HwTimingContract(1, 1, "step_clk"));
HwNode[] nodes =
[
    new HwConstantNode("one", u64, Bits(1), origin),
    new HwOperationNode("count_next", "add", ["count_q", "one"], u64, Origin: origin),
    new HwRegisterNode("count_q", u64, "step_clk", "count_next", "advance", null, origin,
        EnablePolicy: null, InitialValue: Bits(Initial)),
    new HwOutputDriveNode("count_drive", "count_out", "count_q", origin)
];
var module = new HwModule(ModuleId, ModuleId, ports, nodes, [], contract, origin,
    ClockDomains: [new HwClockDomain("step_clk", HwClockEdge.Rising, null)]);
var design = new HwDesign("hwir/v0.1", ModuleId, [module],
    new HwToolchainIdentity("11.0.101", "15.0", "hwp-clocked-init-enable-v1", "candidate"), []);
var validator = new FailClosedHardwareIrValidator();
var admission = validator.ValidatePrototypeCandidate(design);
if (!admission.Accepted || admission.Validated is null)
    throw new InvalidOperationException("UInt64 resetless initialized state was refused: " +
        string.Join("; ", admission.Diagnostics.Select(item => item.Code + ":" + item.Message)));
var admitted = admission.Validated;
HwModule admittedModule = admitted.Design.Modules.Single();
Require(admittedModule.ClockDomains!.Single() is { Name: "step_clk", Edge: HwClockEdge.Rising, ResetName: null },
    "The profile must be resetless and rising-edge clocked.");
Require(admittedModule.Ports.Single(port => port.Direction == HwPortDirection.Input && port.Name == "advance").Type.Width == 1 &&
        admittedModule.Ports.Single(port => port.Direction == HwPortDirection.Output).Type == u64,
    "The profile must preserve advance:u1 and count_out:u64.");
Require(admittedModule.Nodes.OfType<HwRegisterNode>().Single() is
    { Clock: "step_clk", Enable: "advance", Reset: null, InitialValue: var initial } && initial == Bits(Initial),
    "The register must be resetless, explicitly initialized to UInt64.MaxValue and enabled by advance.");
Require(admittedModule.Nodes.All(node => node is not
        (HwMemoryNode or HwChannelNode or HwAssertionNode)) && admittedModule.Instances.Count == 0 &&
    admittedModule.Nodes.OfType<HwOperationNode>().All(operation => operation.Faults == HwFaultSemantics.None),
    "The profile must be free of memory, channels, assertions, instances and faulting operations.");

var strictForEmitter = validator.Validate(design);
if (!strictForEmitter.Accepted || strictForEmitter.Validated is null)
    throw new InvalidOperationException("The fixed-profile RTL emitter input was not structurally valid: " +
        string.Join("; ", strictForEmitter.Diagnostics.Select(item => item.Code + ":" + item.Message)));
var emitter = new ClockedRegisterSystemVerilogEmitter();
string rtl = emitter.Emit(strictForEmitter.Validated);
try
{
    emitter.Emit(strictForEmitter.Validated with { CanonicalDigest = new string('0', 64) });
    throw new InvalidOperationException("A stale candidate digest was accepted.");
}
catch (InvalidDataException) { }

HwNode[] missingInitialNodes = nodes.Select(node => node is HwRegisterNode register
    ? register with { InitialValue = null }
    : node).ToArray();
var missingInitial = design with { Modules = [module with { Nodes = missingInitialNodes }] };
Require(!validator.ValidatePrototypeCandidate(missingInitial).Accepted,
    "A resetless register without explicit initial state was accepted.");

var noEnable = design with { Modules = [module with
{
    Nodes = nodes.Select(node => node is HwRegisterNode register
        ? register with { Enable = null }
        : node).ToArray()
}] };
Require(!validator.ValidatePrototypeCandidate(noEnable).Accepted,
    "The pure enabled-counter profile accepted an unconditional update.");

string normalized = rtl.Replace("\r\n", "\n", StringComparison.Ordinal).ToLowerInvariant();
Require(normalized.Contains("initial count_q = 64'hffffffffffffffff;", StringComparison.Ordinal),
    "The maximum UInt64 initial value was not emitted exactly.");
Require(normalized.Contains("always_ff @(posedge step_clk) if (advance)", StringComparison.Ordinal),
    "The enabled rising-edge transition was not emitted explicitly.");
Require(normalized.Contains("count_q + 64'h1", StringComparison.Ordinal),
    "The update must use modulo-2^64 unsigned addition by one.");

var payloadValidation = new FailClosedHardwareIrValidator().ValidatePrototypeCandidate(design);
Require(payloadValidation.Accepted && payloadValidation.Validated is { Status: "CandidateOnly" },
    "Validated counter did not remain CandidateOnly.");
byte[] payload = PrototypeCandidatePayloadV1Codec.Serialize(
    PrototypeCandidatePayloadV1Codec.Create(payloadValidation.Validated!));
var decoded = PrototypeCandidatePayloadV1Codec.Deserialize(payload);
byte[] payloadRoundTrip = PrototypeCandidatePayloadV1Codec.Serialize(decoded.Artifact);
Require(payload.AsSpan().SequenceEqual(payloadRoundTrip) && decoded.Candidate.Status == "CandidateOnly",
    "CandidateOnly HWIR payload did not round-trip byte-exactly.");

Directory.CreateDirectory(args[0]);
string rtlPath = Path.Combine(args[0], "counter.sv");
File.WriteAllText(rtlPath, rtl, new UTF8Encoding(false));
string vectorsPath = Path.Combine(args[0], "counter-vectors.txt");
var vectors = new List<string>();
ulong state = Initial;
int vectorCount = 0;
void AddVector(bool advance)
{
    ulong before = state;
    if (advance) state = unchecked(state + 1UL);
    vectors.Add($"{(advance ? 1 : 0)} {before:x16} {state:x16}");
    vectorCount++;
}

// Explicit transition points satisfy the bounded S3 contract before random coverage.
AddVector(advance: false); // disabled-at-max: max stays max
AddVector(advance: true);  // enabled wrap: max becomes zero
AddVector(advance: false); // held-zero: zero stays zero
AddVector(advance: true);  // increment-to-one
var random = new Random(0xC10C_64);
for (int index = 0; index < 512; index++) AddVector(random.Next(2) != 0);
File.WriteAllLines(vectorsPath, vectors, new UTF8Encoding(false));

var summary = new
{
    schemaVersion = "circuitweave.semantic-slice-run/v1",
    slice = "S3/ClockedEnable.Wrap.u64",
    sdk = "11.0.101",
    status = "CandidateOnly",
    sourceRevision = "NotEstablished",
    initialState = $"0x{Initial:x16}",
    update = "S[t+1] = (advance ? S[t] + 1 : S[t]) modulo 2^64 at rising edge of step_clk",
    outputSampling = "count_out reports old S[t] before the active edge and S[t+1] after commit",
    timing = new { latencyCycles = 1, initiationInterval = 1, edge = "rising" },
    state = new { width = 64, signedness = "unsigned", reset = "none", initializationQualification = "NotEstablished" },
    effects = new { memory = "none", channels = "none", assertions = "none", faults = "none", overflow = "wrap modulo 2^64" },
    checks = new { vectors = vectorCount, explicitEdgeTransitions = new[] { "disabled-at-max", "enabled-wrap-to-zero", "held-zero", "increment-to-one" },
        missingInitialRefused = true, unconditionalUpdateRefused = true, staleDigestRefused = true,
        candidatePayloadRoundTrip = "byte-exact", rtlSimulation = "NotRun" },
    payloadSha256 = Sha(payload),
    rtlPath = Path.GetFileName(rtlPath),
    rtlBytes = new FileInfo(rtlPath).Length,
    rtlSha256 = Sha(File.ReadAllBytes(rtlPath)),
    vectorsPath = Path.GetFileName(vectorsPath),
    vectorsBytes = new FileInfo(vectorsPath).Length,
    vectorsSha256 = Sha(File.ReadAllBytes(vectorsPath)),
    physicalInitialization = "NotEstablished",
    csharpStateLowering = "NotRun",
    s3Closure = "NotEstablished"
};
File.WriteAllText(Path.Combine(args[0], "candidate-summary.json"),
    JsonSerializer.Serialize(summary, new JsonSerializerOptions { WriteIndented = true }) + Environment.NewLine,
    new UTF8Encoding(false));

Console.WriteLine($"PASS CandidateOnly u64 enabled counter; initial=0x{Initial:x16}; vectors={vectorCount}; " +
    "explicit disabled-at-max/wrap/held-zero/increment-to-one; stale/missing-init/unconditional-update refusals; " +
    "payload byte-exact. RTL simulation pending; physical initialization, C# state lowering and S3 closure NotEstablished.");
