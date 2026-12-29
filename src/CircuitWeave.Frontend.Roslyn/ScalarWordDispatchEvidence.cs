using System.Security.Cryptography;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Operations;
using Microsoft.CodeAnalysis.Text;

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Observed switch arms only; neither a complete Compute implementation nor hardware verification.</summary>
public sealed record ScalarWordDispatchArm(string EnumMember, ushort Opcode, string TargetMethod, int Line, int? MethodLine = null, int? MethodColumn = null);
public sealed record ScalarWordDispatchEvidence(string AluSha256, string EnumSha256,
    IReadOnlyList<ScalarWordDispatchArm> Arms, string OpcodeConversion, int? ComputeLine = null, int? ComputeColumn = null);

/// <summary>Resolve selected Compute switch arms against the captured enum declaration using Roslyn.</summary>
public static class ScalarWordDispatchReader
{
    public static ScalarWordDispatchEvidence Read(byte[] aluBytes, byte[] enumBytes, string expectedAluSha256, string expectedEnumSha256, bool includeDirect = false, bool includeShifts = false, bool includeExtensions = false, bool includeNarrow = false, bool includeAddress = false, bool includeLogic = false, bool includeImmediate = false, bool includeWordDivRem = false, bool includeCarryless = false, bool includeHighMultiply = false, bool includeWideDivRem = false, bool includeSignedRemainder = false)
    {
        ArgumentNullException.ThrowIfNull(aluBytes); ArgumentNullException.ThrowIfNull(enumBytes);
        static string Hash(byte[] b) => Convert.ToHexString(SHA256.HashData(b)).ToLowerInvariant();
        if (aluBytes.Length > 8_000_000 || enumBytes.Length > 8_000_000 || Hash(aluBytes) != expectedAluSha256 || Hash(enumBytes) != expectedEnumSha256)
            throw new InvalidDataException("Captured ALU or opcode source bytes differ.");
        UTF8Encoding utf8 = new UTF8Encoding(false, true);
        SyntaxTree aluTree = CSharpSyntaxTree.ParseText(utf8.GetString(aluBytes), new CSharpParseOptions(LanguageVersion.Preview), path: "ScalarAluOps.cs");
        SyntaxTree enumTree = CSharpSyntaxTree.ParseText(utf8.GetString(enumBytes), new CSharpParseOptions(LanguageVersion.Preview), path: "GeneratedIsaOpcodeValues.g.cs");
        EnumDeclarationSyntax enumDecl = enumTree.GetRoot().DescendantNodes().OfType<EnumDeclarationSyntax>().Single(e => e.Identifier.ValueText == "InstructionsEnum");
        string[] enclosing = enumDecl.Ancestors().OfType<TypeDeclarationSyntax>().Select(x => x.Identifier.ValueText).ToArray();
        if (!enclosing.SequenceEqual(["CPU_Core", "Processor"], StringComparer.Ordinal) ||
            enumDecl.Ancestors().OfType<NamespaceDeclarationSyntax>().SingleOrDefault()?.Name.ToString() != "YAKSys_Hybrid_CPU" ||
            enumDecl.BaseList?.Types.SingleOrDefault()?.Type.ToString() != "ushort")
            throw new InvalidDataException("Opcode enum underlying type changed.");
        // The original enum AST is copied into a minimal symbol-resolution context;
        // no source bytes in the model are modified and unrelated CPU members remain unresolved.
        string enumSource = "namespace YAKSys_Hybrid_CPU { public partial struct Processor { public partial class CPU_Core { " + enumDecl.ToFullString() + " } } }";
        SyntaxTree enumProjection = CSharpSyntaxTree.ParseText(enumSource, new CSharpParseOptions(LanguageVersion.Preview));
        CSharpCompilation compilation = CSharpCompilation.Create("CircuitWeave.DispatchObservation", [aluTree, enumProjection],
            [MetadataReference.CreateFromFile(typeof(object).Assembly.Location)], new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        INamedTypeSymbol type = compilation.GetTypeByMetadataName("YAKSys_Hybrid_CPU.Core.ScalarAluOps") ?? throw new InvalidDataException("Scalar ALU type absent.");
        IMethodSymbol compute = type.GetMembers("Compute").OfType<IMethodSymbol>().Single();
        MethodDeclarationSyntax declaration = (MethodDeclarationSyntax)compute.DeclaringSyntaxReferences.Single().GetSyntax();
        SwitchStatementSyntax[] switches = declaration.DescendantNodes().OfType<SwitchStatementSyntax>().Where(s =>
            s.Expression is CastExpressionSyntax cast && cast.Expression is IdentifierNameSyntax id && id.Identifier.ValueText == "opCode").ToArray();
        if (switches.Length != 1 || !compute.IsStatic || compute.ReturnType.SpecialType != SpecialType.System_UInt64 ||
            compute.Parameters.Length != 5 || compute.Parameters[0].Type.SpecialType != SpecialType.System_UInt32 ||
            compute.Parameters[1].Type.SpecialType != SpecialType.System_UInt64 || compute.Parameters[2].Type.SpecialType != SpecialType.System_UInt64)
            throw new InvalidDataException("Compute opcode switch shape changed.");
        SemanticModel model = compilation.GetSemanticModel(aluTree);
        if (model.GetOperation(switches[0].Expression) is not IConversionOperation conversion || conversion.IsChecked || conversion.Conversion.IsLifted || !conversion.Conversion.Exists || conversion.OperatorMethod is not null)
            throw new InvalidDataException("Compute opcode cast is not an unchecked primitive conversion.");
        INamedTypeSymbol? enumSymbol = model.GetTypeInfo(((CastExpressionSyntax)switches[0].Expression).Type).Type as INamedTypeSymbol;
        if (enumSymbol?.ToDisplayString() != "YAKSys_Hybrid_CPU.Processor.CPU_Core.InstructionsEnum" ||
            enumSymbol.EnumUnderlyingType?.SpecialType != SpecialType.System_UInt16)
            throw new InvalidDataException("Compute no longer selects the captured ushort opcode enum.");
        Dictionary<string, string> expected = new Dictionary<string, string>(StringComparer.Ordinal) { ["ADDW"] = "AddWord", ["SUBW"] = "SubWord", ["MULW"] = "MultiplyWord" };
        if (includeDirect)
            foreach ((string? name, string? op) in new[] { ("ADD", "add"), ("SUB", "sub"), ("MUL", "mul"), ("AND", "and"), ("OR", "or"), ("XOR", "xor") })
                expected.Add(name, "direct:" + op);
        if (includeShifts)
        {
            if (!includeDirect) throw new InvalidDataException("Shift dispatch requires the extended scalar mode.");
            // The shift HWIR implements this helper as fixed 32-to-64 sign extension.
            // Its body is checked independently of the separately compiled AddWord path,
            // which can legitimately lower a different helper implementation.
            IMethodSymbol helper = type.GetMembers("SignExtendWord").OfType<IMethodSymbol>().Single();
            MethodDeclarationSyntax helperSyntax = (MethodDeclarationSyntax)helper.DeclaringSyntaxReferences.Single().GetSyntax();
            if (!helper.IsStatic || helper.ReturnType.SpecialType != SpecialType.System_UInt64 ||
                helper.Parameters.Length != 1 || helper.Parameters[0].Type.SpecialType != SpecialType.System_UInt32 ||
                helperSyntax.Body is not null || helperSyntax.ExpressionBody?.Expression.NormalizeWhitespace().ToFullString() !=
                    SyntaxFactory.ParseExpression("unchecked((ulong)(long)(int)word)").NormalizeWhitespace().ToFullString() ||
                helper.Parameters[0].Name != "word")
                throw new InvalidDataException("SignExtendWord no longer implements the selected sign-extension contract.");
            foreach ((string? name, string? method, string? body) in new[] {
                ("SLLW", "ShiftLeftWord", "{ uint shifted = unchecked((uint)op1 << (int)(op2 & WordShiftAmountMask)); return SignExtendWord(shifted); }"),
                ("SRLW", "ShiftRightLogicalWord", "{ uint shifted = (uint)op1 >> (int)(op2 & WordShiftAmountMask); return SignExtendWord(shifted); }"),
                ("SRAW", "ShiftRightArithmeticWord", "{ int shifted = (int)(uint)op1 >> (int)(op2 & WordShiftAmountMask); return unchecked((ulong)(long)shifted); }") })
            {
                IMethodSymbol methodSymbol = type.GetMembers(method).OfType<IMethodSymbol>().Single();
                MethodDeclarationSyntax methodSyntax = (MethodDeclarationSyntax)methodSymbol.DeclaringSyntaxReferences.Single().GetSyntax();
                if (!methodSymbol.IsStatic || methodSymbol.ReturnType.SpecialType != SpecialType.System_UInt64 ||
                    methodSymbol.Parameters.Length != 2 || methodSymbol.Parameters.Any(p => p.Type.SpecialType != SpecialType.System_UInt64) ||
                    methodSyntax.Body?.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseStatement(body).NormalizeWhitespace().ToFullString())
                    throw new InvalidDataException("Selected word shift method shape or signature changed: " + method);
                IdentifierNameSyntax mask = methodSyntax.Body.DescendantNodes().OfType<IdentifierNameSyntax>().Single(n => n.Identifier.ValueText == "WordShiftAmountMask");
                if (model.GetSymbolInfo(mask).Symbol is not IFieldSymbol { IsConst: true, ConstantValue: 31 } maskField ||
                    !SymbolEqualityComparer.Default.Equals(maskField.ContainingType, type))
                    throw new InvalidDataException("Word shift mask no longer resolves to the expected constant.");
                if (method != "ShiftRightArithmeticWord")
                {
                    InvocationExpressionSyntax call = methodSyntax.Body.DescendantNodes().OfType<InvocationExpressionSyntax>().Single();
                    if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol target || target.Name != "SignExtendWord" ||
                        !SymbolEqualityComparer.Default.Equals(target.ContainingType, type))
                        throw new InvalidDataException("Word shift sign extension target changed.");
                }
                expected.Add(name, method);
            }
            if (includeImmediate)
            {
            foreach ((string? method, string? expression) in new[] {
                ("BitSet64", "op1 | (1UL << (int)(op2 & ShiftAmountMask))"),
                ("BitClear64", "op1 & ~(1UL << (int)(op2 & ShiftAmountMask))"),
                ("BitInvert64", "op1 ^ (1UL << (int)(op2 & ShiftAmountMask))"),
                ("BitExtract64", "(op1 >> (int)(op2 & ShiftAmountMask)) & 1UL") })
            {
                    IMethodSymbol bitMethod = type.GetMembers(method).OfType<IMethodSymbol>().Single();
                    MethodDeclarationSyntax bitSyntax = (MethodDeclarationSyntax)bitMethod.DeclaringSyntaxReferences.Single().GetSyntax();
                if (!bitMethod.IsStatic || bitMethod.ReturnType.SpecialType != SpecialType.System_UInt64 || bitMethod.Parameters.Length != 2 ||
                    bitMethod.Parameters[0].Name != "op1" || bitMethod.Parameters[1].Name != "op2" ||
                    bitMethod.Parameters.Any(p => p.Type.SpecialType != SpecialType.System_UInt64) || bitSyntax.Body is not null ||
                    bitSyntax.ExpressionBody?.Expression.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseExpression(expression).NormalizeWhitespace().ToFullString())
                    throw new InvalidDataException("Bit operation source changed: " + method);
                    IdentifierNameSyntax bitMask = bitSyntax.DescendantNodes().OfType<IdentifierNameSyntax>().Single(n => n.Identifier.ValueText == "ShiftAmountMask");
                if (model.GetSymbolInfo(bitMask).Symbol is not IFieldSymbol { IsConst: true, ConstantValue: 63 } bitMaskField || !SymbolEqualityComparer.Default.Equals(bitMaskField.ContainingType, type))
                    throw new InvalidDataException("Bit operation shift mask changed.");
            }
            foreach ((string? opcode, string? method) in new[] { ("BSET", "BitSet64"), ("BSETI", "BitSet64"), ("BCLR", "BitClear64"), ("BCLRI", "BitClear64"), ("BINV", "BitInvert64"), ("BINVI", "BitInvert64"), ("BEXT", "BitExtract64"), ("BEXTI", "BitExtract64") }) expected.Add(opcode, method);
            foreach ((string? opcode, string? method, string? expression) in new[] {
                ("MIN", "MinSigned64", "unchecked((long)op1) <= unchecked((long)op2) ? op1 : op2"),
                ("MAX", "MaxSigned64", "unchecked((long)op1) >= unchecked((long)op2) ? op1 : op2"),
                ("MINU", "MinUnsigned64", "op1 <= op2 ? op1 : op2"),
                ("MAXU", "MaxUnsigned64", "op1 >= op2 ? op1 : op2") })
            {
                    IMethodSymbol compareMethod = type.GetMembers(method).OfType<IMethodSymbol>().Single();
                    MethodDeclarationSyntax compareSyntax = (MethodDeclarationSyntax)compareMethod.DeclaringSyntaxReferences.Single().GetSyntax();
                if (!compareMethod.IsStatic || compareMethod.ReturnType.SpecialType != SpecialType.System_UInt64 || compareMethod.Parameters.Length != 2 ||
                    compareMethod.Parameters[0].Name != "op1" || compareMethod.Parameters[1].Name != "op2" ||
                    compareMethod.Parameters.Any(p => p.Type.SpecialType != SpecialType.System_UInt64) || compareSyntax.Body is not null ||
                    compareSyntax.ExpressionBody?.Expression.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseExpression(expression).NormalizeWhitespace().ToFullString())
                    throw new InvalidDataException("Comparison operation source changed: " + method);
                expected.Add(opcode, method);
            }
            }
        }
        if (includeExtensions)
        {
            if (!includeShifts) throw new InvalidDataException("Word extension dispatch requires shift mode.");
            foreach ((string? name, string? method, string? expression) in new[] {
                ("SEXT_W", "SignExtendWordFromScalar", "SignExtendWord(unchecked((uint)op1))"),
                ("ZEXT_W", "ZeroExtendWordFromScalar", "unchecked((uint)op1)") })
            {
                IMethodSymbol symbol = type.GetMembers(method).OfType<IMethodSymbol>().Single();
                MethodDeclarationSyntax syntax = (MethodDeclarationSyntax)symbol.DeclaringSyntaxReferences.Single().GetSyntax();
                if (!symbol.IsStatic || symbol.ReturnType.SpecialType != SpecialType.System_UInt64 ||
                    symbol.Parameters.Length != 1 || symbol.Parameters[0].Name != "op1" ||
                    symbol.Parameters[0].Type.SpecialType != SpecialType.System_UInt64 || syntax.Body is not null ||
                    syntax.ExpressionBody?.Expression.NormalizeWhitespace().ToFullString() !=
                        SyntaxFactory.ParseExpression(expression).NormalizeWhitespace().ToFullString())
                    throw new InvalidDataException("Selected word extension method changed: " + method);
                if (name == "SEXT_W")
                {
                    InvocationExpressionSyntax call = syntax.ExpressionBody!.Expression.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Single();
                    if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol target || target.Name != "SignExtendWord" ||
                        !SymbolEqualityComparer.Default.Equals(target.ContainingType, type))
                        throw new InvalidDataException("Word extension helper target changed.");
                }
                expected.Add(name, method);
            }
        }
        if (includeNarrow)
        {
            if (!includeExtensions) throw new InvalidDataException("Narrow extensions require word extension mode.");
            foreach ((string? name, string? method, string? expression) in new[] {
                ("SEXT_B", "SignExtendByteFromScalar", "unchecked((ulong)(long)(sbyte)(byte)op1)"),
                ("SEXT_H", "SignExtendHalfFromScalar", "unchecked((ulong)(long)(short)(ushort)op1)"),
                ("ZEXT_H", "ZeroExtendHalfFromScalar", "unchecked((ushort)op1)") })
            {
                IMethodSymbol symbol = type.GetMembers(method).OfType<IMethodSymbol>().Single();
                MethodDeclarationSyntax syntax = (MethodDeclarationSyntax)symbol.DeclaringSyntaxReferences.Single().GetSyntax();
                if (!symbol.IsStatic || symbol.ReturnType.SpecialType != SpecialType.System_UInt64 || symbol.Parameters.Length != 1 ||
                    symbol.Parameters[0].Name != "op1" || symbol.Parameters[0].Type.SpecialType != SpecialType.System_UInt64 || syntax.Body is not null ||
                    syntax.ExpressionBody?.Expression.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseExpression(expression).NormalizeWhitespace().ToFullString())
                    throw new InvalidDataException("Selected narrow extension method changed: " + method);
                expected.Add(name, method);
            }
        }
        if (includeAddress)
        {
            if (!includeNarrow) throw new InvalidDataException("Address operations require narrow extension mode.");
            foreach ((string? name, string? method, string? expression) in new[] {
                ("SH1ADD", "ShiftLeftOneAdd", "unchecked((op1 << 1) + op2)"),
                ("SH2ADD", "ShiftLeftTwoAdd", "unchecked((op1 << 2) + op2)"),
                ("SH3ADD", "ShiftLeftThreeAdd", "unchecked((op1 << 3) + op2)"),
                ("ADD_UW", "AddUnsignedWord", "unchecked(ZeroExtendWordFromScalar(op1) + op2)"),
                ("SH1ADD_UW", "ShiftLeftOneAddUnsignedWord", "unchecked((ZeroExtendWordFromScalar(op1) << 1) + op2)"),
                ("SH2ADD_UW", "ShiftLeftTwoAddUnsignedWord", "unchecked((ZeroExtendWordFromScalar(op1) << 2) + op2)"),
                ("SH3ADD_UW", "ShiftLeftThreeAddUnsignedWord", "unchecked((ZeroExtendWordFromScalar(op1) << 3) + op2)") })
            {
                IMethodSymbol symbol = type.GetMembers(method).OfType<IMethodSymbol>().Single();
                MethodDeclarationSyntax syntax = (MethodDeclarationSyntax)symbol.DeclaringSyntaxReferences.Single().GetSyntax();
                if (!symbol.IsStatic || symbol.ReturnType.SpecialType != SpecialType.System_UInt64 || symbol.Parameters.Length != 2 ||
                    symbol.Parameters[0].Name != "op1" || symbol.Parameters[1].Name != "op2" ||
                    symbol.Parameters.Any(p => p.Type.SpecialType != SpecialType.System_UInt64) || syntax.Body is not null ||
                    syntax.ExpressionBody?.Expression.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseExpression(expression).NormalizeWhitespace().ToFullString())
                    throw new InvalidDataException("Selected address arithmetic method changed: " + method);
                if (name.EndsWith("_UW", StringComparison.Ordinal))
                {
                    InvocationExpressionSyntax call = syntax.ExpressionBody!.Expression.DescendantNodesAndSelf().OfType<InvocationExpressionSyntax>().Single();
                    if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol helper || helper.Name != "ZeroExtendWordFromScalar" ||
                        !SymbolEqualityComparer.Default.Equals(helper.ContainingType, type)) throw new InvalidDataException("Address extension helper changed.");
                }
                expected.Add(name, method);
            }
        }
        if (includeLogic)
        {
            if (!includeAddress) throw new InvalidDataException("Logic operations require address mode.");
            foreach ((string? name, string? method, string? expression) in new[] {
                ("CZERO_EQZ", "ConditionalZeroIfEqualZero", "op2 == 0 ? 0UL : op1"),
                ("CZERO_NEZ", "ConditionalZeroIfNotEqualZero", "op2 != 0 ? 0UL : op1"),
                ("ANDN", "AndNot64", "op1 & ~op2"), ("ORN", "OrNot64", "op1 | ~op2"), ("XNOR", "Xnor64", "~(op1 ^ op2)") })
            {
                IMethodSymbol symbol = type.GetMembers(method).OfType<IMethodSymbol>().Single();
                MethodDeclarationSyntax syntax = (MethodDeclarationSyntax)symbol.DeclaringSyntaxReferences.Single().GetSyntax();
                if (!symbol.IsStatic || symbol.ReturnType.SpecialType != SpecialType.System_UInt64 || symbol.Parameters.Length != 2 ||
                    symbol.Parameters[0].Name != "op1" || symbol.Parameters[1].Name != "op2" ||
                    symbol.Parameters.Any(p => p.Type.SpecialType != SpecialType.System_UInt64) || syntax.Body is not null ||
                    syntax.ExpressionBody?.Expression.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseExpression(expression).NormalizeWhitespace().ToFullString())
                    throw new InvalidDataException("Selected logic method changed: " + method);
                expected.Add(name, method);
            }
        }
        if (includeImmediate)
        {
            if (!includeLogic) throw new InvalidDataException("Immediate shift requires logic mode.");
            IMethodSymbol symbol = type.GetMembers("ShiftLeftUnsignedWordImmediate").OfType<IMethodSymbol>().Single();
            MethodDeclarationSyntax syntax = (MethodDeclarationSyntax)symbol.DeclaringSyntaxReferences.Single().GetSyntax();
            if (!symbol.IsStatic || symbol.ReturnType.SpecialType != SpecialType.System_UInt64 || symbol.Parameters.Length != 2 ||
                symbol.Parameters[0].Name != "op1" || symbol.Parameters[1].Name != "immediate" ||
                symbol.Parameters.Any(p => p.Type.SpecialType != SpecialType.System_UInt64) || syntax.Body is not null ||
                syntax.ExpressionBody?.Expression.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseExpression("unchecked(ZeroExtendWordFromScalar(op1) << (int)(immediate & ShiftAmountMask))").NormalizeWhitespace().ToFullString())
                throw new InvalidDataException("Immediate word shift method changed.");
            InvocationExpressionSyntax helper = syntax.DescendantNodes().OfType<InvocationExpressionSyntax>().Single();
            if (model.GetSymbolInfo(helper).Symbol is not IMethodSymbol target || target.Name != "ZeroExtendWordFromScalar" || !SymbolEqualityComparer.Default.Equals(target.ContainingType, type))
                throw new InvalidDataException("Immediate word shift extension target changed.");
            IdentifierNameSyntax mask = syntax.DescendantNodes().OfType<IdentifierNameSyntax>().Single(n => n.Identifier.ValueText == "ShiftAmountMask");
            if (model.GetSymbolInfo(mask).Symbol is not IFieldSymbol { IsConst: true, ConstantValue: 63 } maskField || !SymbolEqualityComparer.Default.Equals(maskField.ContainingType, type))
                throw new InvalidDataException("Immediate word shift mask changed.");
            expected.Add("SLLI_UW", "ShiftLeftUnsignedWordImmediate");
            // These five RV64 base integer operations are inline Compute arms.  Keep
            // them bound to the captured opcode symbols and exact expression trees;
            // they do not have source helper methods to attribute as origins.
            foreach ((string opcode, string targetMethodName) in new[] {
                ("SLL", "ShiftLeft64Immediate"), ("SRL", "ShiftRightLogical64Immediate"),
                ("SRA", "ShiftRightArithmetic64"), ("SLT", "CompareLessSigned64"),
                ("SLTU", "CompareLessUnsigned64") })
                expected.Add(opcode, targetMethodName);
            foreach ((string opcode, string targetMethodName) in new[] {
                ("ROL", "RotateLeft64"), ("ROR", "RotateRight64"),
                ("ROLI", "RotateLeft64"), ("RORI", "RotateRight64") })
                expected.Add(opcode, targetMethodName);
            foreach ((string opcode, string targetInline) in new[] {
                ("ADDI", "base:ADDI"), ("ANDI", "base:ANDI"), ("ORI", "base:ORI"),
                ("XORI", "base:XORI"), ("SLTI", "base:SLTI"), ("SLTIU", "base:SLTIU"),
                ("SLLI", "base:SLLI"), ("SRLI", "base:SRLI"), ("SRAI", "base:SRAI"),
                ("LUI", "base:LUI"), ("AUIPC", "base:AUIPC") })
                expected.Add(opcode, targetInline);
            foreach ((string methodName, string expectedBody) in new[] {
                ("RotateLeft64", "{ int amount = (int)(op2 & ShiftAmountMask); return amount == 0 ? op1 : unchecked((op1 << amount) | (op1 >> (64 - amount))); }"),
                ("RotateRight64", "{ int amount = (int)(op2 & ShiftAmountMask); return amount == 0 ? op1 : unchecked((op1 >> amount) | (op1 << (64 - amount))); }") })
            {
                IMethodSymbol rotateMethod = type.GetMembers(methodName).OfType<IMethodSymbol>().Single();
                MethodDeclarationSyntax rotateSyntax = (MethodDeclarationSyntax)rotateMethod.DeclaringSyntaxReferences.Single().GetSyntax();
                if (!rotateMethod.IsStatic || rotateMethod.ReturnType.SpecialType != SpecialType.System_UInt64 ||
                    rotateMethod.Parameters.Length != 2 || rotateMethod.Parameters[0].Name != "op1" || rotateMethod.Parameters[1].Name != "op2" ||
                    rotateMethod.Parameters.Any(p => p.Type.SpecialType != SpecialType.System_UInt64) ||
                    rotateSyntax.Body?.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseStatement(expectedBody).NormalizeWhitespace().ToFullString())
                    throw new InvalidDataException("Selected rotate helper source changed: " + methodName);
                IdentifierNameSyntax[] masks = rotateSyntax.Body!.DescendantNodes().OfType<IdentifierNameSyntax>()
                    .Where(n => n.Identifier.ValueText == "ShiftAmountMask").ToArray();
                if (masks.Length != 1 || model.GetSymbolInfo(masks[0]).Symbol is not IFieldSymbol { IsConst: true, ConstantValue: 63 } rotateMask ||
                    !SymbolEqualityComparer.Default.Equals(rotateMask.ContainingType, type))
                    throw new InvalidDataException("Rotate helper no longer uses the source-owned 64-bit mask.");
            }
            if (compute.Parameters[3].Name != "immediate" || compute.Parameters[3].Type.SpecialType != SpecialType.System_UInt64 ||
                declaration.Body?.Statements.OfType<LocalDeclarationStatementSyntax>().SingleOrDefault(s => s.Declaration.Variables.Any(v => v.Identifier.ValueText == "signedImmediate")) is not { } local ||
                declaration.Body.Statements.Count != 2 || declaration.Body.Statements[0] != local || declaration.Body.Statements[1] != switches[0] ||
                local.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseStatement("long signedImmediate = unchecked((long)immediate);").NormalizeWhitespace().ToFullString() ||
                model.GetDeclaredSymbol(local.Declaration.Variables.Single()) is not ILocalSymbol immediateLocal || immediateLocal.Type.SpecialType != SpecialType.System_Int64 ||
                !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(local.DescendantNodes().OfType<IdentifierNameSyntax>().Single(n => n.Identifier.ValueText == "immediate")).Symbol, compute.Parameters[3]))
                throw new InvalidDataException("Compute signed immediate conversion changed.");
            foreach ((string? name, string? method, string? body) in new[] {
                ("SLLIW", "ShiftLeftWordImmediate", "{ uint shifted = unchecked((uint)op1 << (int)((ulong)signedImmediate & WordShiftAmountMask)); return SignExtendWord(shifted); }"),
                ("SRLIW", "ShiftRightLogicalWordImmediate", "{ uint shifted = (uint)op1 >> (int)((ulong)signedImmediate & WordShiftAmountMask); return SignExtendWord(shifted); }"),
                ("SRAIW", "ShiftRightArithmeticWordImmediate", "{ int shifted = (int)(uint)op1 >> (int)((ulong)signedImmediate & WordShiftAmountMask); return unchecked((ulong)(long)shifted); }") })
            {
                IMethodSymbol methodSymbol = type.GetMembers(method).OfType<IMethodSymbol>().Single();
                MethodDeclarationSyntax methodSyntax = (MethodDeclarationSyntax)methodSymbol.DeclaringSyntaxReferences.Single().GetSyntax();
                if (!methodSymbol.IsStatic || methodSymbol.ReturnType.SpecialType != SpecialType.System_UInt64 || methodSymbol.Parameters.Length != 2 ||
                    methodSymbol.Parameters[0].Name != "op1" || methodSymbol.Parameters[0].Type.SpecialType != SpecialType.System_UInt64 ||
                    methodSymbol.Parameters[1].Name != "signedImmediate" || methodSymbol.Parameters[1].Type.SpecialType != SpecialType.System_Int64 ||
                    methodSyntax.Body?.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseStatement(body).NormalizeWhitespace().ToFullString())
                    throw new InvalidDataException("Immediate word shift method changed: " + method);
                IdentifierNameSyntax wordMask = methodSyntax.Body.DescendantNodes().OfType<IdentifierNameSyntax>().Single(n => n.Identifier.ValueText == "WordShiftAmountMask");
                if (model.GetSymbolInfo(wordMask).Symbol is not IFieldSymbol { IsConst: true, ConstantValue: 31 } wordMaskField || !SymbolEqualityComparer.Default.Equals(wordMaskField.ContainingType, type))
                    throw new InvalidDataException("Immediate word shift mask changed.");
                if (name != "SRAIW")
                {
                    InvocationExpressionSyntax call = methodSyntax.Body.DescendantNodes().OfType<InvocationExpressionSyntax>().Single();
                    if (model.GetSymbolInfo(call).Symbol is not IMethodSymbol wordHelper || wordHelper.Name != "SignExtendWord" || !SymbolEqualityComparer.Default.Equals(wordHelper.ContainingType, type))
                        throw new InvalidDataException("Immediate word sign-extension helper changed.");
                }
                expected.Add(name, method);
            }
            IMethodSymbol addImmediate = type.GetMembers("AddWordImmediate").OfType<IMethodSymbol>().Single();
            MethodDeclarationSyntax addImmediateSyntax = (MethodDeclarationSyntax)addImmediate.DeclaringSyntaxReferences.Single().GetSyntax();
            const string addImmediateBody = "{ uint sum = unchecked((uint)op1 + (uint)signedImmediate); return SignExtendWord(sum); }";
            if (!addImmediate.IsStatic || addImmediate.ReturnType.SpecialType != SpecialType.System_UInt64 ||
                addImmediate.Parameters.Length != 2 || addImmediate.Parameters[0].Name != "op1" ||
                addImmediate.Parameters[0].Type.SpecialType != SpecialType.System_UInt64 ||
                addImmediate.Parameters[1].Name != "signedImmediate" || addImmediate.Parameters[1].Type.SpecialType != SpecialType.System_Int64 ||
                addImmediateSyntax.Body?.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseStatement(addImmediateBody).NormalizeWhitespace().ToFullString())
                throw new InvalidDataException("ADDIW helper no longer implements its source-owned unchecked 32-bit add and sign extension.");
            InvocationExpressionSyntax addExtendCall = addImmediateSyntax.Body!.DescendantNodes().OfType<InvocationExpressionSyntax>().Single();
            if (model.GetSymbolInfo(addExtendCall).Symbol is not IMethodSymbol addExtendMethod || addExtendMethod.Name != "SignExtendWord" ||
                !SymbolEqualityComparer.Default.Equals(addExtendMethod.ContainingType, type))
                throw new InvalidDataException("ADDIW helper no longer sign-extends its wrapped word result.");
            expected.Add("ADDIW", "AddWordImmediate");
            foreach ((string opcode, string methodName) in new[] {
                ("CLZ", "CountLeadingZeros64"), ("CTZ", "CountTrailingZeros64"), ("CPOP", "CountPopulation64") })
            {
                IMethodSymbol countMethod = type.GetMembers(methodName).OfType<IMethodSymbol>().Single();
                MethodDeclarationSyntax countSyntax = (MethodDeclarationSyntax)countMethod.DeclaringSyntaxReferences.Single().GetSyntax();
                string expectedBody = methodName switch
                {
                    "CountLeadingZeros64" => "(ulong)System.Numerics.BitOperations.LeadingZeroCount(op1)",
                    "CountTrailingZeros64" => "op1 == 0 ? 64UL : (ulong)System.Numerics.BitOperations.TrailingZeroCount(op1)",
                    _ => "(ulong)System.Numerics.BitOperations.PopCount(op1)"
                };
                bool bodyMatches = countSyntax.ExpressionBody?.Expression.NormalizeWhitespace().ToFullString() == SyntaxFactory.ParseExpression(expectedBody).NormalizeWhitespace().ToFullString();
                if (!countMethod.IsStatic || countMethod.ReturnType.SpecialType != SpecialType.System_UInt64 || countMethod.Parameters.Length != 1 ||
                    countMethod.Parameters[0].Name != "op1" || countMethod.Parameters[0].Type.SpecialType != SpecialType.System_UInt64 || !bodyMatches)
                    throw new InvalidDataException("Selected count helper source changed: " + methodName);
                InvocationExpressionSyntax bitCountCall = countSyntax.DescendantNodes().OfType<InvocationExpressionSyntax>().Single();
                if (model.GetSymbolInfo(bitCountCall).Symbol is not IMethodSymbol bitOperation || bitOperation.ContainingType.ToDisplayString() != "System.Numerics.BitOperations" ||
                    bitOperation.Name != (methodName switch { "CountLeadingZeros64" => "LeadingZeroCount", "CountTrailingZeros64" => "TrailingZeroCount", _ => "PopCount" }) ||
                    bitCountCall.ArgumentList.Arguments.Count != 1 || !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(bitCountCall.ArgumentList.Arguments[0].Expression).Symbol, countMethod.Parameters[0]))
                    throw new InvalidDataException("Selected count helper no longer calls the matching BitOperations API on its input.");
                if (methodName == "CountTrailingZeros64" && (countSyntax.ExpressionBody!.Expression.DescendantNodesAndSelf().OfType<BinaryExpressionSyntax>().SingleOrDefault(b => b.IsKind(SyntaxKind.EqualsExpression)) is not { } zeroCheck ||
                    zeroCheck.NormalizeWhitespace().ToFullString() != "op1 == 0"))
                    throw new InvalidDataException("CTZ zero input must produce 64 before calling BitOperations.");
                expected.Add(opcode, methodName);
            }
            const string reverseBytesBody = "((op1 & 0x0000_0000_0000_00FFUL) << 56) | ((op1 & 0x0000_0000_0000_FF00UL) << 40) | ((op1 & 0x0000_0000_00FF_0000UL) << 24) | ((op1 & 0x0000_0000_FF00_0000UL) << 8) | ((op1 & 0x0000_00FF_0000_0000UL) >> 8) | ((op1 & 0x0000_FF00_0000_0000UL) >> 24) | ((op1 & 0x00FF_0000_0000_0000UL) >> 40) | ((op1 & 0xFF00_0000_0000_0000UL) >> 56)";
            const string reverseBitsBody = "{ op1 = ((op1 & 0x5555_5555_5555_5555UL) << 1) | ((op1 >> 1) & 0x5555_5555_5555_5555UL); op1 = ((op1 & 0x3333_3333_3333_3333UL) << 2) | ((op1 >> 2) & 0x3333_3333_3333_3333UL); op1 = ((op1 & 0x0F0F_0F0F_0F0F_0F0FUL) << 4) | ((op1 >> 4) & 0x0F0F_0F0F_0F0F_0F0FUL); return op1; }";
            foreach ((string opcode, string methodName, string body, bool expressionBody) in new[] {
                ("REV8", "ReverseBytes64", reverseBytesBody, true), ("BREV8", "ReverseBitsInEachByte64", reverseBitsBody, false) })
            {
                IMethodSymbol reverseMethod = type.GetMembers(methodName).OfType<IMethodSymbol>().Single();
                MethodDeclarationSyntax reverseSyntax = (MethodDeclarationSyntax)reverseMethod.DeclaringSyntaxReferences.Single().GetSyntax();
                bool exactBody = expressionBody
                    ? reverseSyntax.ExpressionBody?.Expression.NormalizeWhitespace().ToFullString() == SyntaxFactory.ParseExpression(body).NormalizeWhitespace().ToFullString()
                    : reverseSyntax.Body?.NormalizeWhitespace().ToFullString() == SyntaxFactory.ParseStatement(body).NormalizeWhitespace().ToFullString();
                if (!reverseMethod.IsStatic || reverseMethod.ReturnType.SpecialType != SpecialType.System_UInt64 || reverseMethod.Parameters.Length != 1 ||
                    reverseMethod.Parameters[0].Name != "op1" || reverseMethod.Parameters[0].Type.SpecialType != SpecialType.System_UInt64 || !exactBody)
                    throw new InvalidDataException("Byte/bit reverse helper source changed: " + methodName);
                expected.Add(opcode, methodName);
            }
            expected.Add("52", "base:NOT");
        }
        if (includeWordDivRem)
        {
            if (!includeImmediate) throw new InvalidDataException("Word div/rem dispatch requires the complete preceding scalar modes.");
            foreach (string helper in new[] { "DivideWord", "DivideUnsignedWord", "RemainderWord", "RemainderUnsignedWord" })
            {
                IMethodSymbol method = type.GetMembers(helper).OfType<IMethodSymbol>().Single();
                MethodDeclarationSyntax syntax = (MethodDeclarationSyntax)method.DeclaringSyntaxReferences.Single().GetSyntax();
                string body = helper switch
                {
                    "DivideWord" => "{ int dividend = unchecked((int)(uint)op1); int divisor = unchecked((int)(uint)op2); if (divisor == 0) { return ulong.MaxValue; } if (dividend == int.MinValue && divisor == -1) { return SignExtendWord(unchecked((uint)int.MinValue)); } int quotient = dividend / divisor; return unchecked((ulong)(long)quotient); }",
                    "DivideUnsignedWord" => "{ uint dividend = unchecked((uint)op1); uint divisor = unchecked((uint)op2); if (divisor == 0) { return ulong.MaxValue; } uint quotient = dividend / divisor; return SignExtendWord(quotient); }",
                    "RemainderWord" => "{ int dividend = unchecked((int)(uint)op1); int divisor = unchecked((int)(uint)op2); if (divisor == 0) { return SignExtendWord(unchecked((uint)dividend)); } if (dividend == int.MinValue && divisor == -1) { return 0; } int remainder = dividend % divisor; return unchecked((ulong)(long)remainder); }",
                    _ => "{ uint dividend = unchecked((uint)op1); uint divisor = unchecked((uint)op2); if (divisor == 0) { return SignExtendWord(dividend); } uint remainder = dividend % divisor; return SignExtendWord(remainder); }"
                };
                if (!method.IsStatic || method.ReturnType.SpecialType != SpecialType.System_UInt64 || method.Parameters.Length != 2 ||
                    method.Parameters[0].Name != "op1" || method.Parameters[1].Name != "op2" || method.Parameters.Any(p => p.Type.SpecialType != SpecialType.System_UInt64) ||
                    syntax.Body?.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseStatement(body).NormalizeWhitespace().ToFullString())
                    throw new InvalidDataException("Selected word div/rem helper shape changed: " + helper);
            }
            // The helper bodies and their zero/overflow behavior are bound by source-byte digest
            // and checked by the focused oracle vectors; arm binding stays limited to these four names.
            foreach ((string opcode, string method) in new[] { ("DIVW", "DivideWord"), ("DIVUW", "DivideUnsignedWord"), ("REMW", "RemainderWord"), ("REMUW", "RemainderUnsignedWord") })
                expected.Add(opcode, method);
        }
        if (includeCarryless)
        {
            if (!includeWordDivRem) throw new InvalidDataException("Carryless dispatch requires the complete preceding scalar modes.");
            string windowBody = "{ ulong result = 0UL; for (int multiplierBit = 0; multiplierBit < 64; multiplierBit++) { if (((op2 >> multiplierBit) & 1UL) == 0) { continue; } for (int multiplicandBit = 0; multiplicandBit < 64; multiplicandBit++) { if (((op1 >> multiplicandBit) & 1UL) == 0) { continue; } int resultBit = multiplierBit + multiplicandBit - startBit; if ((uint)resultBit < 64U) { result ^= 1UL << resultBit; } } } return result; }";
            foreach ((string name, string expressionBody, string? statementBody) in new[] {
                ("CarryLessMultiplyLow64", (string?)null, "{ ulong result = 0UL; ulong multiplicand = op1; ulong multiplier = op2; for (int bit = 0; bit < 64 && multiplier != 0; bit++) { if ((multiplier & 1UL) != 0) { result ^= multiplicand; } multiplier >>= 1; multiplicand <<= 1; } return result; }"),
                ("CarryLessMultiplyHigh64", "CarryLessMultiplyWindow64(op1, op2, startBit: 64)", (string?)null),
                ("CarryLessMultiplyReverse64", "CarryLessMultiplyWindow64(op1, op2, startBit: 63)", (string?)null),
                ("CarryLessMultiplyWindow64", (string?)null, windowBody) })
            {
                IMethodSymbol helper = type.GetMembers(name).OfType<IMethodSymbol>().Single();
                MethodDeclarationSyntax syntax = (MethodDeclarationSyntax)helper.DeclaringSyntaxReferences.Single().GetSyntax();
                bool bodyMatches = statementBody is not null
                    ? syntax.Body?.NormalizeWhitespace().ToFullString() == SyntaxFactory.ParseStatement(statementBody).NormalizeWhitespace().ToFullString()
                    : syntax.ExpressionBody?.Expression.NormalizeWhitespace().ToFullString() == SyntaxFactory.ParseExpression(expressionBody!).NormalizeWhitespace().ToFullString();
                if (!helper.IsStatic || helper.ReturnType.SpecialType != SpecialType.System_UInt64 || !bodyMatches)
                    throw new InvalidDataException("Selected carryless helper source changed: " + name);
            }
            foreach ((string opcode, string method) in new[] { ("CLMUL", "CarryLessMultiplyLow64"), ("CLMULH", "CarryLessMultiplyHigh64"), ("CLMULR", "CarryLessMultiplyReverse64") })
                expected.Add(opcode, method);
        }
        if (includeHighMultiply)
        {
            if (!includeCarryless) throw new InvalidDataException("High multiply requires the complete preceding scalar modes.");
            expected.Add("MULH", "highmul:MULH");
            expected.Add("MULHU", "highmul:MULHU");
            expected.Add("MULHSU", "highmul:MULHSU");
        }
        if (includeWideDivRem)
        {
            if (!includeHighMultiply) throw new InvalidDataException("Wide div/rem requires the complete preceding scalar modes.");
            expected.Add("DIV", "wide:DIV");
            expected.Add("DIVU", "wide:DIVU");
            expected.Add("REMU", "wide:REMU");
        }
        if (includeSignedRemainder)
        {
            if (!includeWideDivRem) throw new InvalidDataException("Signed remainder requires the complete preceding scalar modes.");
            expected.Add("REM", "wide:REM");
        }
        List<ScalarWordDispatchArm> arms = new List<ScalarWordDispatchArm>();
        foreach (SwitchSectionSyntax section in switches[0].Sections)
        foreach (CaseSwitchLabelSyntax label in section.Labels.OfType<CaseSwitchLabelSyntax>())
        {
            IFieldSymbol? field = model.GetSymbolInfo(label.Value).Symbol as IFieldSymbol;
            string armName;
            ushort armOpcode;
            bool numericNotArm = false;
            if (field is not null && field.ConstantValue is ushort fieldOpcode && expected.TryGetValue(field.Name, out _))
            {
                armName = field.Name;
                armOpcode = fieldOpcode;
            }
            else if (includeImmediate && label.Value is CastExpressionSyntax rawCast &&
                rawCast.NormalizeWhitespace().ToFullString() == "(Processor.CPU_Core.InstructionsEnum)52" &&
                model.GetTypeInfo(rawCast.Type).Type?.ToDisplayString() == "YAKSys_Hybrid_CPU.Processor.CPU_Core.InstructionsEnum" &&
                rawCast.Expression is LiteralExpressionSyntax { Token.Value: 52 })
            {
                armName = "(InstructionsEnum)52";
                armOpcode = 52;
                numericNotArm = true;
                field = null;
            }
            else continue;
            string? target = field is null ? expected.GetValueOrDefault("52") : expected.GetValueOrDefault(field.Name);
            if (target is null) continue;
            if (target.StartsWith("base:", StringComparison.Ordinal) || target.StartsWith("highmul:", StringComparison.Ordinal) || target.StartsWith("wide:", StringComparison.Ordinal) ||
                target.StartsWith("ShiftLeft64Immediate", StringComparison.Ordinal) ||
                target.StartsWith("ShiftRightLogical64Immediate", StringComparison.Ordinal) ||
                target.StartsWith("ShiftRightArithmetic64", StringComparison.Ordinal) ||
                target.StartsWith("CompareLessSigned64", StringComparison.Ordinal) ||
                target.StartsWith("CompareLessUnsigned64", StringComparison.Ordinal))
            {
                string expression = target switch
                {
                    "base:ADDI" => "op1 + immediate",
                    "base:ANDI" => "op1 & immediate",
                    "base:ORI" => "op1 | immediate",
                    "base:XORI" => "op1 ^ immediate",
                    "base:SLTI" => "(long)op1 < signedImmediate ? 1UL : 0UL",
                    "base:SLTIU" => "op1 < immediate ? 1UL : 0UL",
                    "base:SLLI" => "op1 << (int)(immediate & ShiftAmountMask)",
                    "base:SRLI" => "op1 >> (int)(immediate & ShiftAmountMask)",
                    "base:SRAI" => "(ulong)((long)op1 >> (int)(immediate & ShiftAmountMask))",
                    "base:LUI" => "(ulong)(signedImmediate << 12)",
                    "base:AUIPC" => "instructionPc + (ulong)(signedImmediate << 12)",
                    "base:NOT" => "~op1",
                    "highmul:MULH" => "(ulong)(long)(((System.Int128)(long)op1 * (System.Int128)(long)op2) >> 64)",
                    "highmul:MULHU" => "(ulong)(((System.UInt128)op1 * (System.UInt128)op2) >> 64)",
                    "highmul:MULHSU" => "(ulong)(long)(((System.Int128)(long)op1 * (System.Int128)(ulong)op2) >> 64)",
                    "wide:DIV" => "op2 != 0 ? op1 / op2 : 0",
                    "wide:DIVU" => "op2 != 0 ? op1 / op2 : ulong.MaxValue",
                    "wide:REMU" => "op2 != 0 ? op1 % op2 : op1",
                    "wide:REM" => "op2 != 0 ? (ulong)((long)op1 % (long)op2) : op1",
                    "ShiftLeft64Immediate" => "op1 << (int)(immediate & ShiftAmountMask)",
                    "ShiftRightLogical64Immediate" => "op1 >> (int)(immediate & ShiftAmountMask)",
                    "ShiftRightArithmetic64" => "(ulong)((long)op1 >> (int)(op2 & ShiftAmountMask))",
                    "CompareLessSigned64" => "(long)op1 < (long)op2 ? 1UL : 0UL",
                    "CompareLessUnsigned64" => "op1 < op2 ? 1UL : 0UL",
                    _ => throw new InvalidDataException("Unexpected inline base ALU target.")
                };
                if ((numericNotArm ? field is not null : field is null || !SymbolEqualityComparer.Default.Equals(field.ContainingType, enumSymbol) || field.ConstantValue is not ushort) ||
                    (numericNotArm && armOpcode != 52) ||
                    section.Labels.Count != 1 || section.Statements is not [ReturnStatementSyntax { Expression: { } actualExpression }] ||
                    actualExpression.NormalizeWhitespace().ToFullString() != SyntaxFactory.ParseExpression(expression).NormalizeWhitespace().ToFullString())
                    throw new InvalidDataException("Selected inline base ALU Compute expression changed: " + armName);

                foreach (IdentifierNameSyntax identifier in actualExpression.DescendantNodesAndSelf().OfType<IdentifierNameSyntax>())
                {
                    ISymbol? resolved = model.GetSymbolInfo(identifier).Symbol;
                    if (identifier.Identifier.ValueText is "op1" or "op2" or "immediate" or "instructionPc")
                    {
                        int parameterIndex = identifier.Identifier.ValueText switch { "op1" => 1, "op2" => 2, "immediate" => 3, _ => 4 };
                        if (!SymbolEqualityComparer.Default.Equals(resolved, compute.Parameters[parameterIndex]))
                            throw new InvalidDataException("Inline base ALU operand no longer resolves to the expected Compute parameter.");
                    }
                    else if (identifier.Identifier.ValueText == "signedImmediate")
                    {
                        if (resolved is not ILocalSymbol { Name: "signedImmediate", Type.SpecialType: SpecialType.System_Int64 } signedLocal ||
                            !SymbolEqualityComparer.Default.Equals(signedLocal.ContainingSymbol, compute))
                            throw new InvalidDataException("Inline signed-immediate comparison no longer resolves to Compute's signed payload.");
                    }
                    else if (identifier.Identifier.ValueText == "ShiftAmountMask")
                    {
                        if (resolved is not IFieldSymbol { IsConst: true, ConstantValue: 63 } maskField ||
                            !SymbolEqualityComparer.Default.Equals(maskField.ContainingType, type))
                            throw new InvalidDataException("Inline base ALU shift mask no longer resolves to the 64-bit mask constant.");
                    }
                    else if (identifier.Identifier.ValueText is "System" or "Int128" or "UInt128" or "Int64")
                    {
                        // The three high-multiply arms are matched against their complete normalized expression
                        // below; these identifiers are the explicit framework type casts in that expression.
                    }
                    else if (identifier.Identifier.ValueText == "MaxValue" && target == "wide:DIVU" &&
                        model.GetSymbolInfo(identifier).Symbol is IFieldSymbol { IsConst: true, ConstantValue: ulong.MaxValue } maxValue &&
                        maxValue.ContainingType.SpecialType == SpecialType.System_UInt64)
                    {
                        // DIVU's explicit zero-divisor result is source-bound to ulong.MaxValue.
                    }
                    else throw new InvalidDataException("Unexpected identifier in selected inline base ALU expression.");
                }

                IOperation? operation = model.GetOperation(actualExpression);
                if (operation is null || operation.DescendantsAndSelf().OfType<IConversionOperation>().Any(conversion =>
                        conversion.Conversion.IsLifted))
                    throw new InvalidDataException("Selected inline base ALU expression contains a lifted conversion.");
                bool shapeMatches = target switch
                {
                    "base:ADDI" => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, Type.SpecialType: SpecialType.System_UInt64 },
                    "base:ANDI" => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.And, Type.SpecialType: SpecialType.System_UInt64 },
                    "base:ORI" => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.Or, Type.SpecialType: SpecialType.System_UInt64 },
                    "base:XORI" => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.ExclusiveOr, Type.SpecialType: SpecialType.System_UInt64 },
                    "base:SLTI" => operation is IConditionalOperation { Condition: IBinaryOperation { OperatorKind: BinaryOperatorKind.LessThan, Type.SpecialType: SpecialType.System_Boolean, LeftOperand: IConversionOperation { Type.SpecialType: SpecialType.System_Int64 }, RightOperand: ILocalReferenceOperation { Type.SpecialType: SpecialType.System_Int64 } }, Type.SpecialType: SpecialType.System_UInt64 },
                    "base:SLTIU" => operation is IConditionalOperation { Condition: IBinaryOperation { OperatorKind: BinaryOperatorKind.LessThan, Type.SpecialType: SpecialType.System_Boolean, LeftOperand.Type.SpecialType: SpecialType.System_UInt64, RightOperand.Type.SpecialType: SpecialType.System_UInt64 }, Type.SpecialType: SpecialType.System_UInt64 },
                    "base:SLLI" => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.LeftShift, Type.SpecialType: SpecialType.System_UInt64, RightOperand: IConversionOperation { Type.SpecialType: SpecialType.System_Int32 } },
                    "base:SRLI" => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.RightShift, Type.SpecialType: SpecialType.System_UInt64, RightOperand: IConversionOperation { Type.SpecialType: SpecialType.System_Int32 } },
                    "base:SRAI" => operation is IConversionOperation { Type.SpecialType: SpecialType.System_UInt64, Operand: IBinaryOperation { OperatorKind: BinaryOperatorKind.RightShift, Type.SpecialType: SpecialType.System_Int64, LeftOperand: IConversionOperation { Type.SpecialType: SpecialType.System_Int64 }, RightOperand: IConversionOperation { Type.SpecialType: SpecialType.System_Int32 } } },
                    "base:LUI" => operation is IConversionOperation { Type.SpecialType: SpecialType.System_UInt64, Operand: IBinaryOperation { OperatorKind: BinaryOperatorKind.LeftShift, Type.SpecialType: SpecialType.System_Int64, RightOperand.ConstantValue: { HasValue: true, Value: 12 } } },
                    "base:AUIPC" => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.Add, Type.SpecialType: SpecialType.System_UInt64, LeftOperand: IParameterReferenceOperation { Parameter.Name: "instructionPc", Type.SpecialType: SpecialType.System_UInt64 }, RightOperand: IConversionOperation { Type.SpecialType: SpecialType.System_UInt64, Operand: IBinaryOperation { OperatorKind: BinaryOperatorKind.LeftShift, Type.SpecialType: SpecialType.System_Int64, RightOperand.ConstantValue: { HasValue: true, Value: 12 } } } },
                    "base:NOT" => operation is IUnaryOperation { OperatorKind: UnaryOperatorKind.BitwiseNegation, Type.SpecialType: SpecialType.System_UInt64, Operand: IParameterReferenceOperation { Parameter.Name: "op1" } },
                    "highmul:MULH" => operation?.Type?.SpecialType == SpecialType.System_UInt64 && actualExpression.DescendantNodesAndSelf().OfType<BinaryExpressionSyntax>().Any(b => model.GetOperation(b) is IBinaryOperation { OperatorKind: BinaryOperatorKind.Multiply } p && p.Type?.ToDisplayString() == "System.Int128"),
                    "highmul:MULHU" => operation?.Type?.SpecialType == SpecialType.System_UInt64 && actualExpression.DescendantNodesAndSelf().OfType<BinaryExpressionSyntax>().Any(b => model.GetOperation(b) is IBinaryOperation { OperatorKind: BinaryOperatorKind.Multiply } p && p.Type?.ToDisplayString() == "System.UInt128"),
                    "highmul:MULHSU" => operation?.Type?.SpecialType == SpecialType.System_UInt64 && actualExpression.DescendantNodesAndSelf().OfType<BinaryExpressionSyntax>().Any(b => model.GetOperation(b) is IBinaryOperation { OperatorKind: BinaryOperatorKind.Multiply } p && p.Type?.ToDisplayString() == "System.Int128"),
                    "wide:DIV" => operation is IConditionalOperation { Type.SpecialType: SpecialType.System_UInt64 } && actualExpression.DescendantNodesAndSelf().OfType<BinaryExpressionSyntax>().Any(b => model.GetOperation(b) is IBinaryOperation { OperatorKind: BinaryOperatorKind.Divide, Type.SpecialType: SpecialType.System_UInt64 }),
                    "wide:DIVU" => operation is IConditionalOperation { Type.SpecialType: SpecialType.System_UInt64, WhenFalse: IFieldReferenceOperation { Field.Name: "MaxValue", Field.ContainingType.SpecialType: SpecialType.System_UInt64 } } && actualExpression.DescendantNodesAndSelf().OfType<BinaryExpressionSyntax>().Any(b => model.GetOperation(b) is IBinaryOperation { OperatorKind: BinaryOperatorKind.Divide, Type.SpecialType: SpecialType.System_UInt64 }),
                    "wide:REMU" => operation is IConditionalOperation { Type.SpecialType: SpecialType.System_UInt64, WhenFalse: IParameterReferenceOperation { Parameter.Name: "op1", Type.SpecialType: SpecialType.System_UInt64 } } && actualExpression.DescendantNodesAndSelf().OfType<BinaryExpressionSyntax>().Any(b => model.GetOperation(b) is IBinaryOperation { OperatorKind: BinaryOperatorKind.Remainder, Type.SpecialType: SpecialType.System_UInt64 }),
                    "wide:REM" => operation is IConditionalOperation { Type.SpecialType: SpecialType.System_UInt64, WhenFalse: IParameterReferenceOperation { Parameter.Name: "op1", Type.SpecialType: SpecialType.System_UInt64 } } && actualExpression.DescendantNodesAndSelf().OfType<BinaryExpressionSyntax>().Any(b => model.GetOperation(b) is IBinaryOperation { OperatorKind: BinaryOperatorKind.Remainder, Type.SpecialType: SpecialType.System_Int64, LeftOperand: IConversionOperation { Type.SpecialType: SpecialType.System_Int64 }, RightOperand: IConversionOperation { Type.SpecialType: SpecialType.System_Int64 } }),
                    "ShiftLeft64Immediate" => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.LeftShift, Type.SpecialType: SpecialType.System_UInt64 } shiftLeft &&
                        shiftLeft.RightOperand is IConversionOperation { Type.SpecialType: SpecialType.System_Int32 } leftAmount,
                    "ShiftRightLogical64Immediate" => operation is IBinaryOperation { OperatorKind: BinaryOperatorKind.RightShift, Type.SpecialType: SpecialType.System_UInt64 } shiftRight &&
                        shiftRight.RightOperand is IConversionOperation { Type.SpecialType: SpecialType.System_Int32 } rightAmount,
                    "ShiftRightArithmetic64" => operation is IConversionOperation { Type.SpecialType: SpecialType.System_UInt64, Operand: IBinaryOperation { OperatorKind: BinaryOperatorKind.RightShift, Type.SpecialType: SpecialType.System_Int64, LeftOperand: IConversionOperation { Type.SpecialType: SpecialType.System_Int64 }, RightOperand: IConversionOperation { Type.SpecialType: SpecialType.System_Int32 } } },
                    "CompareLessSigned64" => operation is IConditionalOperation { Condition: IBinaryOperation { OperatorKind: BinaryOperatorKind.LessThan, Type.SpecialType: SpecialType.System_Boolean, LeftOperand: IConversionOperation { Type.SpecialType: SpecialType.System_Int64 }, RightOperand: IConversionOperation { Type.SpecialType: SpecialType.System_Int64 } }, Type.SpecialType: SpecialType.System_UInt64 },
                    "CompareLessUnsigned64" => operation is IConditionalOperation { Condition: IBinaryOperation { OperatorKind: BinaryOperatorKind.LessThan, Type.SpecialType: SpecialType.System_Boolean, LeftOperand.Type.SpecialType: SpecialType.System_UInt64, RightOperand.Type.SpecialType: SpecialType.System_UInt64 }, Type.SpecialType: SpecialType.System_UInt64 },
                    _ => false
                };
                if (!shapeMatches) throw new InvalidDataException("Selected inline base ALU expression no longer has the expected Roslyn operation types: " + target);
                arms.Add(new(armName, armOpcode, target, label.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
                continue;
            }
            if (target.StartsWith("direct:", StringComparison.Ordinal))
            {
                    BinaryOperatorKind expectedKind = target[7..] switch { "add" => BinaryOperatorKind.Add, "sub" => BinaryOperatorKind.Subtract,
                    "mul" => BinaryOperatorKind.Multiply, "and" => BinaryOperatorKind.And, "or" => BinaryOperatorKind.Or,
                    "xor" => BinaryOperatorKind.ExclusiveOr, _ => throw new InvalidDataException("Unsupported direct operation.") };
                if (!SymbolEqualityComparer.Default.Equals(field.ContainingType, enumSymbol) || field.ConstantValue is not ushort directOpcode ||
                    section.Labels.Count != 1 || section.Statements is not [ReturnStatementSyntax { Expression: BinaryExpressionSyntax binary }] ||
                    model.GetOperation(binary) is not IBinaryOperation operation || operation.OperatorKind != expectedKind ||
                    operation.IsChecked || operation.OperatorMethod is not null || operation.Type?.SpecialType != SpecialType.System_UInt64 ||
                    operation.LeftOperand is not IParameterReferenceOperation left || operation.RightOperand is not IParameterReferenceOperation right ||
                    !SymbolEqualityComparer.Default.Equals(left.Parameter, compute.Parameters[1]) ||
                    !SymbolEqualityComparer.Default.Equals(right.Parameter, compute.Parameters[2]))
                    throw new InvalidDataException("Selected direct Compute case changed semantics.");
                arms.Add(new(field.Name, directOpcode, target, label.GetLocation().GetLineSpan().StartLinePosition.Line + 1));
                continue;
            }
            if (target is "ShiftLeftUnsignedWordImmediate" or "AddWordImmediate" or "ShiftLeftWordImmediate" or "ShiftRightLogicalWordImmediate" or "ShiftRightArithmeticWordImmediate")
            {
                if (!SymbolEqualityComparer.Default.Equals(field.ContainingType, enumSymbol) || field.ConstantValue is not ushort immediateOpcode ||
                    section.Labels.Count != 1 || section.Statements is not [ReturnStatementSyntax { Expression: InvocationExpressionSyntax immediateCall }] ||
                    model.GetSymbolInfo(immediateCall).Symbol is not IMethodSymbol immediateMethod || immediateMethod.Name != target ||
                    !SymbolEqualityComparer.Default.Equals(immediateMethod.ContainingType, type) || immediateCall.ArgumentList.Arguments.Count != 2 ||
                    !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(immediateCall.ArgumentList.Arguments[0].Expression).Symbol, compute.Parameters[1]) ||
                    (target == "ShiftLeftUnsignedWordImmediate"
                        ? !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(immediateCall.ArgumentList.Arguments[1].Expression).Symbol, compute.Parameters[3])
                        : model.GetSymbolInfo(immediateCall.ArgumentList.Arguments[1].Expression).Symbol is not ILocalSymbol localSymbol ||
                          localSymbol.Name != "signedImmediate" || !SymbolEqualityComparer.Default.Equals(localSymbol.ContainingSymbol, compute)))
                    throw new InvalidDataException("Immediate word shift dispatch changed.");
                    LinePosition pos = ((MethodDeclarationSyntax)immediateMethod.DeclaringSyntaxReferences.Single().GetSyntax()).Identifier.GetLocation().GetLineSpan().StartLinePosition;
                arms.Add(new(field.Name, immediateOpcode, target, label.GetLocation().GetLineSpan().StartLinePosition.Line + 1, pos.Line + 1, pos.Character + 1));
                continue;
            }
            if (target is "BitSet64" or "BitClear64" or "BitInvert64" or "BitExtract64")
            {
                    bool immediateBit = field.Name.EndsWith("I", StringComparison.Ordinal);
                if (!SymbolEqualityComparer.Default.Equals(field.ContainingType, enumSymbol) || field.ConstantValue is not ushort bitOpcode ||
                    section.Labels.Count != 1 || section.Statements is not [ReturnStatementSyntax { Expression: InvocationExpressionSyntax bitCall }] ||
                    model.GetSymbolInfo(bitCall).Symbol is not IMethodSymbol bitMethod || bitMethod.Name != target ||
                    !SymbolEqualityComparer.Default.Equals(bitMethod.ContainingType, type) || bitCall.ArgumentList.Arguments.Count != 2 ||
                    !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(bitCall.ArgumentList.Arguments[0].Expression).Symbol, compute.Parameters[1]) ||
                    !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(bitCall.ArgumentList.Arguments[1].Expression).Symbol, compute.Parameters[immediateBit ? 3 : 2]))
                    throw new InvalidDataException("Bit operation dispatch changed: " + field.Name);
                    LinePosition pos = ((MethodDeclarationSyntax)bitMethod.DeclaringSyntaxReferences.Single().GetSyntax()).Identifier.GetLocation().GetLineSpan().StartLinePosition;
                arms.Add(new(field.Name, bitOpcode, target, label.GetLocation().GetLineSpan().StartLinePosition.Line + 1, pos.Line + 1, pos.Character + 1));
                continue;
            }
            if (target is "RotateLeft64" or "RotateRight64")
            {
                bool immediateRotate = field.Name is "ROLI" or "RORI";
                int expectedSecondParameter = immediateRotate ? 3 : 2;
                if (!SymbolEqualityComparer.Default.Equals(field.ContainingType, enumSymbol) || field.ConstantValue is not ushort rotateOpcode ||
                    section.Labels.Count != 1 || section.Statements is not [ReturnStatementSyntax { Expression: InvocationExpressionSyntax rotateCall }] ||
                    model.GetSymbolInfo(rotateCall).Symbol is not IMethodSymbol rotateMethod || rotateMethod.Name != target ||
                    !SymbolEqualityComparer.Default.Equals(rotateMethod.ContainingType, type) || rotateCall.ArgumentList.Arguments.Count != 2 ||
                    !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(rotateCall.ArgumentList.Arguments[0].Expression).Symbol, compute.Parameters[1]) ||
                    !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(rotateCall.ArgumentList.Arguments[1].Expression).Symbol, compute.Parameters[expectedSecondParameter]))
                    throw new InvalidDataException("Selected rotate opcode no longer calls the expected source helper with the correct operand: " + field.Name);
                LinePosition rotatePosition = ((MethodDeclarationSyntax)rotateMethod.DeclaringSyntaxReferences.Single().GetSyntax())
                    .Identifier.GetLocation().GetLineSpan().StartLinePosition;
                arms.Add(new(field.Name, rotateOpcode, target, label.GetLocation().GetLineSpan().StartLinePosition.Line + 1,
                    rotatePosition.Line + 1, rotatePosition.Character + 1));
                continue;
            }
            if (target is "SignExtendWordFromScalar" or "ZeroExtendWordFromScalar" or "SignExtendByteFromScalar" or "SignExtendHalfFromScalar" or "ZeroExtendHalfFromScalar" or "CountLeadingZeros64" or "CountTrailingZeros64" or "CountPopulation64" or "ReverseBytes64" or "ReverseBitsInEachByte64")
            {
                if (!SymbolEqualityComparer.Default.Equals(field.ContainingType, enumSymbol) || field.ConstantValue is not ushort extensionOpcode ||
                    section.Labels.Count != 1 || section.Statements is not [ReturnStatementSyntax { Expression: InvocationExpressionSyntax unaryCall }] ||
                    model.GetSymbolInfo(unaryCall).Symbol is not IMethodSymbol unaryMethod || unaryMethod.Name != target ||
                    !SymbolEqualityComparer.Default.Equals(unaryMethod.ContainingType, type) || unaryCall.ArgumentList.Arguments.Count != 1 ||
                    model.GetSymbolInfo(unaryCall.ArgumentList.Arguments[0].Expression).Symbol is not IParameterSymbol parameter ||
                    !SymbolEqualityComparer.Default.Equals(parameter, compute.Parameters[1]))
                    throw new InvalidDataException("Selected word extension case changed.");
                    LinePosition unaryPosition = ((MethodDeclarationSyntax)unaryMethod.DeclaringSyntaxReferences.Single().GetSyntax()).Identifier.GetLocation().GetLineSpan().StartLinePosition;
                arms.Add(new(field.Name, extensionOpcode, target, label.GetLocation().GetLineSpan().StartLinePosition.Line + 1, unaryPosition.Line + 1, unaryPosition.Character + 1));
                continue;
            }
            if (!SymbolEqualityComparer.Default.Equals(field.ContainingType, enumSymbol) || field.ConstantValue is not ushort opcode ||
                section.Labels.Count != 1 || section.Statements is not [ReturnStatementSyntax { Expression: InvocationExpressionSyntax call }] ||
                model.GetSymbolInfo(call).Symbol is not IMethodSymbol method || method.Name != target ||
                !SymbolEqualityComparer.Default.Equals(method.ContainingType, type) || call.ArgumentList.Arguments.Count != 2 ||
                call.ArgumentList.Arguments[0].Expression is not IdentifierNameSyntax a || a.Identifier.ValueText != "op1" ||
                call.ArgumentList.Arguments[1].Expression is not IdentifierNameSyntax b || b.Identifier.ValueText != "op2" ||
                !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(a).Symbol, compute.Parameters[1]) ||
                !SymbolEqualityComparer.Default.Equals(model.GetSymbolInfo(b).Symbol, compute.Parameters[2]))
                throw new InvalidDataException("Selected Compute case no longer delegates directly to the expected scalar method.");
                LinePosition methodPosition = ((MethodDeclarationSyntax)method.DeclaringSyntaxReferences.Single().GetSyntax()).Identifier.GetLocation().GetLineSpan().StartLinePosition;
            arms.Add(new(field.Name, opcode, target, label.GetLocation().GetLineSpan().StartLinePosition.Line + 1, methodPosition.Line + 1, methodPosition.Character + 1));
        }
        if (arms.Count != expected.Count || arms.Select(a => a.EnumMember).Distinct(StringComparer.Ordinal).Count() != expected.Count ||
            arms.Select(a => a.Opcode).Distinct().Count() != arms.Count)
            throw new InvalidDataException("Missing, duplicate or aliased selected Compute opcode.");
        LinePosition computePosition = declaration.Identifier.GetLocation().GetLineSpan().StartLinePosition;
        return new(Hash(aluBytes), Hash(enumBytes), arms.OrderBy(a => a.Opcode).ToArray(),
            "unchecked uint32 to ushort-backed enum: low 16 bits select the case", computePosition.Line + 1, computePosition.Character + 1);
    }
}
