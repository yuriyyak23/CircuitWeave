using System.Collections.Immutable;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Operations;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal sealed record ImmediateReadSemanticEvidence(
    Compilation Compilation, IMethodSymbol ReadImmediate, IMethodSymbol ReadAddress,
    IParameterSymbol MemoryParameter, IFieldSymbol BackingField,
    ImmutableArray<IArrayElementReferenceOperation> Reads,
    string ImmediatePath, string ImmediateSha256, string ReadAddressPath, string ReadAddressSha256,
    string MemoryId);

/// <summary>Projects the exact pinned 8080 immediate-word helper into ordered byte-memory BIR.</summary>
internal static class ImmediateReadProjection
{
    private static readonly BehavioralScalarType U16 = new("ushort", 16, false, false);
    private static readonly BehavioralScalarType I32 = new("int", 32, true, false);
    private static readonly BehavioralScalarType Byte = new("byte", 8, false, false);

    internal static BehavioralFunctionBoundary Build(Compilation compilation, IMethodSymbol method,
        IReadOnlyDictionary<string, string> pins, CancellationToken token, ImmutableArray<ulong> image,
        IFieldSymbol? expectedBacking = null, CoreIdentityAdmission? identity = null)
        => BuildCore(compilation, method, pins, token, image, expectedBacking, identity, false).Boundary;

    internal static (BehavioralFunctionBoundary Boundary, ImmediateReadSemanticEvidence Evidence) BuildWithEvidence(
        Compilation compilation, IMethodSymbol method, IReadOnlyDictionary<string, string> pins,
        CancellationToken token, ImmutableArray<ulong> image, IFieldSymbol expectedBacking, CoreIdentityAdmission identity)
    {
        ArgumentNullException.ThrowIfNull(expectedBacking);
        ArgumentNullException.ThrowIfNull(identity);
        var result = BuildCore(compilation, method, pins, token, image, expectedBacking, identity, true);
        return (result.Boundary, result.Evidence!);
    }

    private static (BehavioralFunctionBoundary Boundary, ImmediateReadSemanticEvidence? Evidence) BuildCore(
        Compilation compilation, IMethodSymbol method, IReadOnlyDictionary<string, string> pins,
        CancellationToken token, ImmutableArray<ulong> image, IFieldSymbol? expectedBacking,
        CoreIdentityAdmission? identity, bool requireEvidence)
    {
        ArgumentNullException.ThrowIfNull(compilation);
        ArgumentNullException.ThrowIfNull(method);
        ArgumentNullException.ThrowIfNull(pins);
        if (image.IsDefault || image.Length != 65_536 || image.Any(value => value > byte.MaxValue))
            throw new InvalidDataException("Immediate-read image must contain exactly 65536 byte values.");
        // Match complete executable bodies, including evaluation order, unchecked casts
        // and the byte roles. A method name or the presence of two array nodes alone
        // cannot establish this specialization.
        (IMethodBodyOperation Body, string Path, string Pin) Bind(IMethodSymbol symbol, string id, string expected)
        {
            token.ThrowIfCancellationRequested();
            if (symbol.GetDocumentationCommentId() != id || symbol.IsVirtual || symbol.IsOverride ||
                symbol.IsAbstract || symbol.IsExtern || symbol.IsAsync || symbol.IsGenericMethod ||
                symbol.ReturnsByRef || symbol.ReturnsByRefReadonly || symbol.GetAttributes().Length != 0 ||
                !SymbolEqualityComparer.Default.Equals(symbol.ContainingAssembly, compilation.Assembly) ||
                symbol.DeclaringSyntaxReferences is not [var site] ||
                site.GetSyntax(token) is not MethodDeclarationSyntax syntax ||
                !SyntaxFactory.AreEquivalent(syntax, SyntaxFactory.ParseMemberDeclaration(expected)) ||
                compilation.GetSemanticModel(site.SyntaxTree).GetOperation(syntax, token) is not IMethodBodyOperation body ||
                !pins.TryGetValue(Normalize(site.SyntaxTree.FilePath), out string? pin) || !IsSha256(pin))
                throw new InvalidDataException($"Unsupported or unpinned immediate helper {id}.");
            return (body, Normalize(site.SyntaxTree.FilePath), pin);
        }

        var (body, rootPath, rootPin) = Bind(method, "M:emu8080.Core.Registers.ReadImmediate(emu8080.Core.Memory)",
            "public ushort ReadImmediate(Memory memory) => memory.ReadAddress(unchecked((ushort)(this.ProgramCounter + 1)));");
        var call = body.DescendantsAndSelf().OfType<IInvocationOperation>().Single();
        if (call.Instance is not IParameterReferenceOperation { Parameter.Ordinal: 0 } ||
            body.DescendantsAndSelf().OfType<IFieldReferenceOperation>().Single().Field is not
                { IsStatic: false, IsVolatile: false, Type.SpecialType: SpecialType.System_UInt16 } pcField ||
            !SymbolEqualityComparer.Default.Equals(pcField.ContainingType, method.ContainingType))
            throw new InvalidDataException("Expected the selected Registers.ProgramCounter and Memory parameter.");
        var addressAdd = body.DescendantsAndSelf().OfType<IBinaryOperation>().Single();
        var (memoryBody, memoryPath, memoryPin) = Bind(call.TargetMethod, "M:emu8080.Core.Memory.ReadAddress(System.Int32)",
            "public ushort ReadAddress(int startLoc) { var lo = _bytes[startLoc]; var hi = _bytes[unchecked((ushort)(startLoc + 1))]; return Utils.GetValue(hi, lo); }");
        var reads = memoryBody.DescendantsAndSelf().OfType<IArrayElementReferenceOperation>().ToArray();
        if (reads.Length != 2 || reads.Any(read => read.ArrayReference is not IFieldReferenceOperation
                { Instance: IInstanceReferenceOperation, Field: { IsReadOnly: true, IsStatic: false,
                  Type: IArrayTypeSymbol { Rank: 1, ElementType.SpecialType: SpecialType.System_Byte } } field } ||
                !SymbolEqualityComparer.Default.Equals(field.ContainingType, call.TargetMethod.ContainingType)))
            throw new InvalidDataException("ReadAddress requires the same readonly Memory._bytes backing.");
        var firstBacking = ((IFieldReferenceOperation)reads[0].ArrayReference).Field;
        var secondBacking = ((IFieldReferenceOperation)reads[1].ArrayReference).Field;
        if (!SymbolEqualityComparer.Default.Equals(firstBacking, secondBacking) ||
            (expectedBacking is not null && !SymbolEqualityComparer.Default.Equals(firstBacking, expectedBacking)) ||
            ((expectedBacking is null) != (identity is null)))
            throw new InvalidDataException("ReadAddress and STA require the same proven Memory backing field.");
        string regionId = identity is null ? "memory" : identity.MemoryId + "/" +
            (firstBacking.GetDocumentationCommentId() ?? throw new InvalidDataException("Memory backing field identity is unavailable."));
        var combine = memoryBody.DescendantsAndSelf().OfType<IInvocationOperation>().Single();
        var (combineBody, _, combinePin) = Bind(combine.TargetMethod, "M:emu8080.Core.Utils.GetValue(System.Byte,System.Byte)",
            "public static ushort GetValue(byte hi, byte lo) { return (ushort)((hi << 8) | lo); }");
        string semanticHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(rootPin + memoryPin + combinePin)));
        int order = 0;
        List<BehavioralInstruction> instructions = [];

        string Emit(string id, BehavioralOpcode opcode, IReadOnlyList<string> operands, BehavioralScalarType type,
            IOperation origin, BigInteger? constant = null, int? arg = null,
            BehavioralConversionKind? conversion = null)
        {
            BehavioralInstruction instruction = new(id, opcode, operands, type,
                constant, Origin(origin), arg, conversion);
            if (opcode is not (BehavioralOpcode.Argument or BehavioralOpcode.Constant))
                instruction = instruction with { EffectOrder = order++ };
            instructions.Add(instruction);
            return id;
        }
        BehavioralOrigin Origin(IOperation op) => new(Normalize(op.Syntax.SyntaxTree.FilePath), op.Syntax.SpanStart, op.Syntax.Span.Length);
        string pc = Emit("arg_pc", BehavioralOpcode.Argument, [], U16, body, arg: 0);
        string one = Emit("const_one", BehavioralOpcode.Constant, [], U16, body, BigInteger.One);

        List<BehavioralMemoryOperation> memoryOperations = [];
        string Read(string index, string result, IArrayElementReferenceOperation element)
        {
            memoryOperations.Add(new BehavioralMemoryReadOperation(order++, "entry", regionId, index, 0, result)
            {
                Origin = new(memoryPath, element.Syntax.SpanStart, element.Syntax.Span.Length, memoryPin.ToLowerInvariant())
            });
            return result;
        }

        // Both unchecked casts reduce the address modulo 2^16. Both reads consume
        // version zero of the same backing, including when the high address wraps.
        string addr0 = Emit("addr_0", BehavioralOpcode.Add, [pc, one], U16, addressAdd);
        string lo = Read(addr0, "read_lo", reads[0]);
        string addr1 = Emit("addr_1", BehavioralOpcode.Add, [addr0, one], U16, reads[1]);
        string hi = Read(addr1, "read_hi", reads[1]);
        string hi32 = Emit("hi_i32", BehavioralOpcode.Convert, [hi], I32, combineBody, conversion: BehavioralConversionKind.ZeroExtend);
        string eight = Emit("shift_8", BehavioralOpcode.Constant, [], I32, combineBody, new BigInteger(8));
        string shift = Emit("hi_shift", BehavioralOpcode.ShiftLeft, [hi32, eight], I32, combineBody);
        string lo32 = Emit("lo_i32", BehavioralOpcode.Convert, [lo], I32, combineBody, conversion: BehavioralConversionKind.ZeroExtend);
        string combined = Emit("word_i32", BehavioralOpcode.BitwiseOr, [shift, lo32], I32, combineBody);
        string result = Emit("word_u16", BehavioralOpcode.Convert, [combined], U16, combineBody, conversion: BehavioralConversionKind.Truncate);
        BehavioralFunctionBoundary boundary = new(method.GetDocumentationCommentId() ?? method.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            semanticHash, [new(0, U16)], [new(0, "return", U16)], [new(0, null, result)],
            new("entry", [new("entry", instructions.AsReadOnly(), BehavioralTerminatorKind.Return, null, null, null, [result])],
                [], BehavioralFunctionEffectStatus.ExplicitStateTransition))
        {
            MemoryTargets = [new(regionId, regionId, Byte, 65_536, 0, 0) { InitialElements = image }],
            MemoryOperations = memoryOperations.AsReadOnly(),
            MemoryBlockVersions = [new("entry", regionId, 0, 0)],
            MemoryVersionIdentities = [new(regionId, 0, "mem_v0")]
        };

        ImmediateReadSemanticEvidence? evidence = null;
        if (requireEvidence)
        {
            if (identity is null || string.IsNullOrWhiteSpace(identity.MemoryId) || expectedBacking is null ||
                call.Instance is not IParameterReferenceOperation memoryReceiver ||
                !SymbolEqualityComparer.Default.Equals(memoryReceiver.Parameter, method.Parameters[0]) ||
                !compilation.SyntaxTrees.Contains(body.Syntax.SyntaxTree) ||
                !compilation.SyntaxTrees.Contains(memoryBody.Syntax.SyntaxTree) ||
                reads.Any(read => read.Syntax.SyntaxTree != memoryBody.Syntax.SyntaxTree || read.Syntax.Span.Length <= 0) ||
                reads[0].Syntax.Span.End > reads[1].Syntax.Span.Start ||
                string.IsNullOrWhiteSpace(rootPath) || string.IsNullOrWhiteSpace(memoryPath))
                throw new InvalidDataException("Immediate-read semantic evidence is incomplete or unordered.");
            evidence = new(compilation, method, call.TargetMethod, memoryReceiver.Parameter, firstBacking,
                ImmutableArray.Create(reads[0], reads[1]), rootPath, rootPin.ToLowerInvariant(),
                memoryPath, memoryPin.ToLowerInvariant(), identity.MemoryId);
        }
        return (boundary, evidence);
    }

    private static string Normalize(string path) => path.Replace('\\', '/');
    private static bool IsSha256(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);
}
