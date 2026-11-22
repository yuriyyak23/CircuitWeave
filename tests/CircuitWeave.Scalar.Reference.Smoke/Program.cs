using System.Numerics;
using CircuitWeave.Contracts;
using CircuitWeave.HWIR;
using CircuitWeave.Verification;

static void Check(bool condition, string reason)
{
    if (!condition) throw new Exception(reason);
}
static HwScalarValue Eval(string name, HwBitVectorType type,
    params HwScalarValue[] args) =>
    HwScalarReferenceEvaluator.Evaluate(
        new HwOperationNode(name, name, Enumerable.Range(0, args.Length)
            .Select(i => "operand" + i).ToArray(), type), args);
static void Refuses(string code, Action action)
{
    try { action(); }
    catch (HwScalarEvaluationException ex)
    {
        Check(ex.Code == code, $"Expected {code}, got {ex.Code}: {ex.Message}");
        return;
    }
    throw new Exception($"Expected refusal {code}");
}
var u64 = new HwBitVectorType(64);
var u32 = new HwBitVectorType(32);
var s32 = new HwBitVectorType(32, HwSignedness.Signed);
var s64 = new HwBitVectorType(64, HwSignedness.Signed);
HwScalarValue V(HwBitVectorType type, ulong bits) => new(type, new BigInteger(bits));
ulong AddWordReference(ulong lhs, ulong rhs)
{
    var sum = unchecked((uint)lhs + (uint)rhs);
    return unchecked((ulong)(long)(int)sum);
}
ulong AddWordFromOps(ulong lhs, ulong rhs)
{
    var l32 = Eval("trunc", u32, V(u64,lhs));
    var r32 = Eval("trunc", u32, V(u64,rhs));
    var sum = Eval("add", u32, l32,r32);
    var signed32 = Eval("bitcast", s32, sum);
    var signed64 = Eval("sext", s64, signed32);
    return (ulong)Eval("bitcast", u64, signed64).Bits;
}
var edges = new ulong[]
{
    0, 1, 2, 0x7fffffff, 0x80000000, 0xffffffff,
    0x100000000, 0xffffffffffffffff, 0xffffffff00000000,
    0x8000000000000000
};
foreach (var lhs in edges)
foreach (var rhs in edges)
    Check(AddWordReference(lhs,rhs) == AddWordFromOps(lhs,rhs),
        $"Golden-shaped AddWord edge mismatch ({lhs:x},{rhs:x}).");

var random = new Random(123456);
for (var i = 0; i < 4096; i++)
{
    var lhs = unchecked((ulong)random.NextInt64());
    var rhs = unchecked((ulong)random.NextInt64());
    Check(AddWordReference(lhs,rhs) == AddWordFromOps(lhs,rhs),
        $"Golden-shaped AddWord random mismatch at iteration {i}.");
}
Check(Eval("sub",u32,V(u32,0),V(u32,1)).Bits == uint.MaxValue,
    "wrap 32-bit subtraction");
foreach (ulong lhs in edges)
foreach (ulong rhs in edges)
{
    var left = Eval("trunc", u32, V(u64, lhs));
    var right = Eval("trunc", u32, V(u64, rhs));
    var product = Eval("mul", u32, left, right);
    var signedProduct = Eval("bitcast", s32, product);
    var extended = Eval("sext", s64, signedProduct);
    ulong expected = unchecked((ulong)(long)(int)((uint)lhs * (uint)rhs));
    Check(Eval("bitcast", u64, extended).Bits == expected,
        $"MultiplyWord-shaped edge mismatch ({lhs:x},{rhs:x}).");
}
Check(Eval("mul", s32, V(s32, uint.MaxValue), V(s32, 3)).Bits == 0xfffffffdu,
    "signed multiply retains the low two's-complement product bits");
Check(Eval("mul", u64, V(u64, ulong.MaxValue), V(u64, ulong.MaxValue)).Bits == BigInteger.One,
    "unsigned 64-bit multiply wraps after a full-width product");
Refuses("HWV0502", () => Eval("mul", u64, V(u32, 1), V(u64, 2)));
Refuses("HWV0502", () => Eval("mul", s32, V(u32, 1), V(s32, 2)));
Refuses("HWV0500", () => HwScalarReferenceEvaluator.Evaluate(
    new HwOperationNode("op","mul",["a","b"],u32,HwOverflowMode.CheckedTrap),
    [V(u32,1),V(u32,2)]));
Check(Eval("not",u32,V(u32,0)).Bits == uint.MaxValue,
    "complement masks to width");
Check(Eval("zext",u64,V(u32,uint.MaxValue)).Bits == uint.MaxValue,
    "zero extension retains unsigned value");
Refuses("HWV0502", () => Eval("sext",u64,V(u32,uint.MaxValue)));
Refuses("HWV0502", () => Eval("unsupported",u32,V(u32,3)));
Refuses("HWV0502", () => Eval("add",u64,V(u32,1),V(u32,2)));
Refuses("HWV0501", () => Eval("add",u32,new HwScalarValue(u32, new BigInteger(-1)),V(u32,2)));
Refuses("HWV0502", () => Eval("add",u32,V(u32,1)));
Refuses("HWV0501", () => HwScalarReferenceEvaluator.Evaluate(
    new HwOperationNode("op","add",["a","b"],u32), [V(u32,1)]));
Refuses("HWV0500", () => HwScalarReferenceEvaluator.Evaluate(
    new HwOperationNode("op","add",["a","b"],u32,HwOverflowMode.CheckedTrap),
    [V(u32,1),V(u32,2)]));
Refuses("HWV0500", () => Eval("not",new HwBitVectorType(32,FourState:true),V(u32,1)));
Console.WriteLine("Scalar reference evaluator PASS: 100 edge pairs each for AddWord and MultiplyWord, 4096 deterministic random AddWord tests, and multiply width/sign/overflow refusals.");
