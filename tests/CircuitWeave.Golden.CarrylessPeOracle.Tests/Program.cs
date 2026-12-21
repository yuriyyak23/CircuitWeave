using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;

static string Hash(ReadOnlySpan<byte> bytes) => Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
static void Require(bool condition, string message)
{
    if (!condition) throw new InvalidDataException(message);
}

if (args.Length != 7)
    throw new ArgumentException("Expected <pinned-ScalarAluOps.cs> <candidate-ScalarAluOps.cs> <pinned-Golden-PE.dll> <candidate-vectors.txt> <new-PE-vectors.txt> <expected-count> <required-opcode-hex-list>.");
byte[] source = File.ReadAllBytes(args[0]);
Require(Hash(source) == "f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe",
    "Pinned ScalarAluOps bytes differ from the Golden source blob.");
byte[] candidateSource = File.ReadAllBytes(args[1]);
Require(Hash(candidateSource) == "83de112d1233fbd7e9782512cbb7d37f4542d5e9987720883da9b1a978ca0d62" &&
    Normalize(source).SequenceEqual(Normalize(candidateSource)),
    "Candidate ScalarAluOps text differs from the pinned source blob after line-ending normalization.");
byte[] peBytes = File.ReadAllBytes(args[2]);
Require(Hash(peBytes) == "dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0",
    "Golden PE bytes differ from the pinned build used by the current word candidate rechecks.");
Assembly golden = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[2]));
Require(golden.ManifestModule.ModuleVersionId == Guid.Parse("0c68887d-128e-4a50-add2-d38aafc99d72"),
    "Golden PE MVID mismatch.");
MethodInfo method = golden.GetType("YAKSys_Hybrid_CPU.Core.ScalarAluOps", throwOnError: true)!
    .GetMethod("Compute", BindingFlags.Public | BindingFlags.Static)!;
Require(method.ReturnType == typeof(ulong) && method.GetParameters().Select(p => p.ParameterType)
        .SequenceEqual([typeof(uint), typeof(ulong), typeof(ulong), typeof(ulong), typeof(ulong)]) &&
    method.MetadataToken == 0x06001841,
    "Golden Compute MethodDef/signature mismatch.");
Func<uint, ulong, ulong, ulong, ulong, ulong> invoke = method.CreateDelegate<Func<uint, ulong, ulong, ulong, ulong, ulong>>();
uint[] requiredOpcodes = args[6].Split(',', StringSplitOptions.RemoveEmptyEntries)
    .Select(x => Convert.ToUInt32(x, 16)).ToArray();
HashSet<uint> seen = new HashSet<uint>();
int count = 0;
int fatalCount = 0;
int expectedCount = int.Parse(args[5], System.Globalization.CultureInfo.InvariantCulture);
using StreamWriter output = new StreamWriter(new FileStream(args[4], FileMode.CreateNew, FileAccess.Write, FileShare.None));
foreach (string line in File.ReadLines(args[3]))
{
    string[] fields = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
    Require(fields.Length is 6 or 8, $"Malformed candidate vector row {count}.");
    uint opcode = Convert.ToUInt32(fields[0], 16);
    seen.Add(opcode & 0xffff);
    ulong op1 = Convert.ToUInt64(fields[1], 16);
    ulong op2 = Convert.ToUInt64(fields[2], 16);
    ulong immediate = Convert.ToUInt64(fields[3], 16);
    ulong pc = Convert.ToUInt64(fields[4], 16);
    ulong candidate = Convert.ToUInt64(fields[5], 16);
    bool expectedFatal = fields.Length == 8 && Convert.ToUInt32(fields[6], 16) != 0;
    uint fatalCode = fields.Length == 8 ? Convert.ToUInt32(fields[7], 16) : 0;
    ulong actual;
    try
    {
        actual = invoke(opcode, op1, op2, immediate, pc);
        Require(!expectedFatal, $"Golden PE did not throw where the candidate encodes fatal at row {count}.");
    }
    catch (OverflowException) when (expectedFatal)
    {
        actual = 0;
        fatalCount++;
    }
    Require(actual == candidate,
        $"Golden PE/source-projection mismatch at row {count} opcode={opcode:x8}: PE={actual:x16}, candidate={candidate:x16}.");
    if (fields.Length == 8)
        output.WriteLine($"{opcode:x8} {op1:x16} {op2:x16} {immediate:x16} {pc:x16} {actual:x16} {(expectedFatal ? 1 : 0):x2} {(expectedFatal ? fatalCode : 0):x2}");
    else
        output.WriteLine($"{opcode:x8} {op1:x16} {op2:x16} {immediate:x16} {pc:x16} {actual:x16}");
    count++;
}
output.Flush();
Require(count == expectedCount, $"Expected {expectedCount} candidate vectors, observed {count}.");
Require(requiredOpcodes.All(seen.Contains), "The vector corpus omits one or more required opcode values.");
Console.WriteLine($"PASS: {count} actual Golden PE Compute outputs matched candidate source vectors; distinct opcode values={seen.Count}; expected fatal cases observed={fatalCount}; Compute MethodDef=0x{method.MetadataToken:x8}; MVID={golden.ManifestModule.ModuleVersionId}; PE SHA-256={Hash(peBytes)}");

static byte[] Normalize(byte[] bytes) => System.Text.Encoding.UTF8.GetBytes(
    System.Text.Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n'));
