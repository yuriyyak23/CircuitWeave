using System.Collections.Immutable;
using System.Security.Cryptography;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.Frontend.Roslyn.Behavioral;

[assembly: System.Runtime.CompilerServices.TypeForwardedTo(typeof(CircuitWeave.Frontend.Roslyn.BehavioralScheduleProjectionResult))]

namespace CircuitWeave.Frontend.Roslyn;

/// <summary>Production entry that projects an admitted pure straight-line BIR function to a schedule problem.</summary>
public sealed partial class BoundedRoslynHardwareFrontend
{
    public BehavioralScheduleProjectionResult ProjectStraightLineSchedule(
        HardwareSourceRequest request,
        HardwareBindingEntry binding,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(binding);
        cancellationToken.ThrowIfCancellationRequested();

        HardwareFrontendResult extraction = ExtractCore(request, binding,
            allowPrototypeProvenanceGap: false, cancellationToken, out BehavioralFunctionBoundary? boundary);
        if (extraction.Admission.Verdict != CircuitWeave.Contracts.HwAdmissionVerdict.Admitted ||
            extraction.CandidateDesign is null)
            return BehavioralScheduleProjectionResult.Reject("Pinned frontend admission refused scheduling input: " +
                string.Join(" | ", extraction.Admission.Diagnostics.Select(d => d.Code + ": " + d.Message)));
        if (boundary is null)
            return BehavioralScheduleProjectionResult.Reject("BIR was unavailable. The legacy scalar lowering route has no scheduling projection.");
        // The fixed-II schedule consumes only value dependencies. Do not let state or
        // memory effects disappear when they are projected into that scalar graph.
        // Existing admitted pure builders mark this boundary ProvenPure; an absent or
        // unknown effect classification is not sufficient for this path.
        if (boundary.Body.EffectStatus != BehavioralFunctionEffectStatus.ProvenPure ||
            HasStateOrMemoryEffects(boundary))
            return BehavioralScheduleProjectionResult.Reject(
                "Fixed-pipeline scheduling requires a ProvenPure boundary with no state or memory effects.");
        if (boundary.Body.Blocks.Count != 1 || boundary.Body.Blocks[0].Id != boundary.Body.EntryBlock ||
            boundary.Body.BlockArguments.Count != 0 ||
            boundary.Body.Blocks[0].TerminatorKind != BehavioralTerminatorKind.Return ||
            boundary.Body.Blocks[0].ReturnValues.Count != 1 ||
            boundary.Selectors.Count != 1 ||
            boundary.Body.Blocks[0].ReturnValues[0] != boundary.Selectors[0].Value)
            return BehavioralScheduleProjectionResult.Reject("Only a one-block, one-result, straight-line BIR function is accepted for scheduling.");
        string? typedBodyDigest = extraction.Admission.TypedBodyDigest;
        string? symbolDigest = extraction.Admission.Symbol?.SymbolDigest;
        if (!IsSha256(boundary.SemanticTextSha256) || !IsSha256(typedBodyDigest) ||
            !IsSha256(symbolDigest) || string.IsNullOrWhiteSpace(boundary.ExactSymbol))
            return BehavioralScheduleProjectionResult.Reject("Schedule operation identity is not bound to the exact admitted body and symbol.");

        // The text pin identifies the root source file. Bind the actual expanded SSA as well,
        // including aliases, constant bits, helper spans and the exact return selector.
        string behavioralDigest = ComputeStraightLineDigest(boundary);
        string prefix = BehavioralScheduleProjectionV1.OperationPrefix(symbolDigest!, typedBodyDigest!,
            behavioralDigest);
        HashSet<string> inputValues = new HashSet<string>(StringComparer.Ordinal);
        Dictionary<string, int> inputArgumentOrdinals = new Dictionary<string, int>(StringComparer.Ordinal);
        var inputArgumentTypes = ImmutableDictionary.CreateBuilder<string, HwBitVectorType>(StringComparer.Ordinal);
        var inputLiterals = ImmutableDictionary.CreateBuilder<string, BehavioralScheduleLiteral>(StringComparer.Ordinal);
        Dictionary<string, string> valueAliases = new Dictionary<string, string>(StringComparer.Ordinal);
        Dictionary<string, BehavioralScalarType> valueTypes = new Dictionary<string, BehavioralScalarType>(StringComparer.Ordinal);
        List<BehavioralScheduleOperationV1> operationNodes = new List<BehavioralScheduleOperationV1>();
        HashSet<string> knownValues = new HashSet<string>(StringComparer.Ordinal);
        HashSet<int> argumentOrdinals = new HashSet<int>();
        IReadOnlyList<BehavioralInstruction> instructions = boundary.Body.Blocks[0].Instructions;
        if (instructions.Count > 512)
            return BehavioralScheduleProjectionResult.Reject("BIR instruction count exceeds the bounded scheduling projection.");

        string ResolveAlias(string value)
        {
            HashSet<string> visited = new HashSet<string>(StringComparer.Ordinal);
            while (valueAliases.TryGetValue(value, out string? next))
            {
                if (!visited.Add(value))
                    throw new InvalidDataException("BIR value aliases contain a cycle.");
                value = next;
            }
            return value;
        }

        int scheduledOrdinal = 0;
        foreach (BehavioralInstruction instruction in instructions)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(instruction.Result) || instruction.Type is null ||
                knownValues.Contains(instruction.Result))
                return BehavioralScheduleProjectionResult.Reject("BIR operation result/type is missing or duplicated.");
            valueTypes.Add(instruction.Result, instruction.Type);

            switch (instruction.Opcode)
            {
                case BehavioralOpcode.Argument:
                    if (instruction.Operands.Count != 0 || instruction.ArgumentOrdinal is not { } argumentOrdinal ||
                        argumentOrdinal < 0 || argumentOrdinal >= boundary.Parameters.Count ||
                        boundary.Parameters[argumentOrdinal].Type != instruction.Type ||
                        !argumentOrdinals.Add(argumentOrdinal))
                        return BehavioralScheduleProjectionResult.Reject("BIR argument does not match the ordered parameter boundary.");
                    inputValues.Add(instruction.Result);
                    inputArgumentOrdinals.Add(instruction.Result, argumentOrdinal);
                    inputArgumentTypes.Add(instruction.Result, BehavioralFunctionHwirMaterializer.ToHwirType(instruction.Type));
                    break;

                case BehavioralOpcode.Constant:
                    if (instruction.Operands.Count != 0 || instruction.ConstantBits is null)
                        return BehavioralScheduleProjectionResult.Reject("Malformed BIR constants are refused.");
                    inputValues.Add(instruction.Result);
                    inputLiterals.Add(instruction.Result, BehavioralFunctionHwirMaterializer.CreateLiteral(instruction));
                    break;

                case BehavioralOpcode.Copy:
                case BehavioralOpcode.UnaryPlus:
                    if (instruction.Operands.Count != 1 || !knownValues.Contains(instruction.Operands[0]))
                        return BehavioralScheduleProjectionResult.Reject("Malformed BIR alias operation is refused.");
                    valueAliases.Add(instruction.Result, ResolveAlias(instruction.Operands[0]));
                    break;

                default:
                    if (instruction.Operands.Any(operand => !knownValues.Contains(operand)))
                        return BehavioralScheduleProjectionResult.Reject("BIR operation operand is undefined or does not dominate its use.");
                    string signature = BehavioralScheduleOperationSignature.Create(instruction,
                        valueTypes);
                    string operationId = prefix +
                        scheduledOrdinal.ToString("D4", System.Globalization.CultureInfo.InvariantCulture);
                    string[] operands = instruction.Operands.Select(ResolveAlias).ToArray();
                    operationNodes.Add(new BehavioralScheduleOperationV1(operationId, signature, instruction.Result,
                        Array.AsReadOnly(operands))
                    {
                        ResultType = BehavioralFunctionHwirMaterializer.ToHwirType(instruction.Type),
                        RomImage = instruction.Opcode == BehavioralOpcode.RomRead
                            ? BehavioralFunctionHwirMaterializer.CreateRomImage(instruction)
                            : null
                    });
                    scheduledOrdinal++;
                    break;
            }
            knownValues.Add(instruction.Result);
        }

        ImmutableArray<BehavioralScalarDefUseEdge> typedValueEdges;
        try
        {
            // Admission/validation has already established typed BIR. Independently derive its SSA
            // producer/consumer edges and cross-check the edges implied by the projected operands.
            typedValueEdges = BehavioralScalarDefUseProjector.Project(instructions);
        }
        catch (InvalidDataException ex)
        {
            return BehavioralScheduleProjectionResult.Reject(
                "Validated BIR def-use projection refused: " + ex.Message);
        }

        Dictionary<string, BehavioralScheduleOperationV1> operationsByValue = operationNodes
            .ToDictionary(operation => operation.ResultValueId, StringComparer.Ordinal);
        List<(string Producer, string Consumer)> projectedEdges = typedValueEdges
            .Select(edge => (operationsByValue[edge.ProducerValue].OperationId,
                operationsByValue[edge.ConsumerValue].OperationId)).ToList();
        List<(string Producer, string Consumer)> operandEdges = [];
        HashSet<(string Producer, string Consumer)> uniqueOperandEdges = [];
        foreach (BehavioralScheduleOperationV1 consumer in operationNodes)
            foreach (string operand in consumer.OperandValueIds)
                if (operationsByValue.TryGetValue(operand, out BehavioralScheduleOperationV1? producer) &&
                    uniqueOperandEdges.Add((producer.OperationId, consumer.OperationId)))
                    operandEdges.Add((producer.OperationId, consumer.OperationId));
        if (!projectedEdges.SequenceEqual(operandEdges))
            return BehavioralScheduleProjectionResult.Reject(
                "Typed BIR def-use edges disagree with the schedule operation operand projection.");

        string resultValue = boundary.Body.Blocks[0].ReturnValues[0];
        if (!knownValues.Contains(resultValue))
            return BehavioralScheduleProjectionResult.Reject("BIR return value is undefined.");
        resultValue = ResolveAlias(resultValue);

        BehavioralScheduleProjectionV1 projection = new BehavioralScheduleProjectionV1(boundary.ExactSymbol, symbolDigest!,
            typedBodyDigest!, Array.AsReadOnly(inputValues.Order(StringComparer.Ordinal).ToArray()),
            Array.AsReadOnly(operationNodes.ToArray()), resultValue)
        {
            BehavioralDigest = behavioralDigest,
            InputArgumentOrdinals = inputArgumentOrdinals.ToImmutableDictionary(StringComparer.Ordinal),
            InputArgumentTypes = inputArgumentTypes.ToImmutable(),
            ReturnTypes = [BehavioralFunctionHwirMaterializer.ToHwirType(valueTypes[resultValue])],
            InputLiterals = inputLiterals.ToImmutable()
        };
        return new(projection, null) { Candidate = extraction.CandidateDesign };
    }

    private static bool HasStateOrMemoryEffects(BehavioralFunctionBoundary boundary) =>
        boundary.StateCommits.Count != 0 || boundary.StateTargets.Count != 0 ||
        boundary.MemoryTargets.Count != 0 || boundary.MemoryAliasProofs.Count != 0 ||
        boundary.MemoryPhis.Count != 0 || boundary.MemoryOperations.Count != 0 ||
        boundary.MemoryBlockVersions.Count != 0 || boundary.MemoryVersionIdentities.Count != 0 ||
        boundary.Body.Blocks.Any(block => block.Instructions.Any(instruction => instruction.EffectOrder is not null));

    private static string ComputeStraightLineDigest(BehavioralFunctionBoundary function)
    {
        BehavioralFunctionBodyBlock block = function.Body.Blocks[0];
        byte[] bytes = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(new
        {
            Domain = "cw-straight-line-bir/v1", function.ExactSymbol, function.SemanticTextSha256,
            function.Parameters, function.Results, function.Selectors, function.Body.EffectStatus,
            block.Id, block.TerminatorKind, block.ReturnValues,
            Instructions = block.Instructions.Select(i => new
            {
                i.Result, Opcode = i.Opcode.ToString(), i.Operands, i.Type, i.ArgumentOrdinal,
                Conversion = i.ConversionKind?.ToString(),
                Bits = i.ConstantBits?.ToString(System.Globalization.CultureInfo.InvariantCulture), i.Origin
            })
        });
        if (block.Instructions.All(i => i.RomWords.IsDefaultOrEmpty))
            return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(bytes));
        byte[] images = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(block.Instructions
            .Where(i => i.Opcode == BehavioralOpcode.RomRead).Select(i => new
            {
                i.Result, Words = i.RomWords.Select(word =>
                    word.ToString(System.Globalization.CultureInfo.InvariantCulture))
            }));
        using IncrementalHash hash = System.Security.Cryptography.IncrementalHash.CreateHash(
            System.Security.Cryptography.HashAlgorithmName.SHA256);
        hash.AppendData("cw-straight-line-bir-rom/v1\n"u8);
        hash.AppendData(System.Security.Cryptography.SHA256.HashData(bytes));
        hash.AppendData(images);
        return Convert.ToHexStringLower(hash.GetHashAndReset());
    }

    private static bool IsSha256(string? value) => value is { Length: 64 } &&
        value.All(Uri.IsHexDigit);
}

/// <summary>Canonical typed operation signature used to key explicit scheduling profiles.</summary>
public static class BehavioralScheduleOperationSignature
{
    public static string Create(string opcode, string resultClrType,
        IReadOnlyList<string> operandClrTypes, string? conversionKind = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(opcode);
        ArgumentException.ThrowIfNullOrWhiteSpace(resultClrType);
        ArgumentNullException.ThrowIfNull(operandClrTypes);
        if (operandClrTypes.Any(type => string.IsNullOrWhiteSpace(type)))
            throw new ArgumentException("Operand CLR types must be named.", nameof(operandClrTypes));
        string operation = conversionKind is null ? opcode : opcode + "." + conversionKind;
        return operation + ":" + resultClrType + "(" + string.Join(",", operandClrTypes) + ")";
    }

    internal static string Create(BehavioralInstruction instruction,
        IReadOnlyDictionary<string, BehavioralScalarType> valueTypes)
    {
        string[] operandTypes = instruction.Operands.Select(operand => valueTypes[operand].ClrType).ToArray();
        string? variant = instruction.Opcode == BehavioralOpcode.RomRead
            ? instruction.RomWords.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
            : instruction.ConversionKind?.ToString();
        return Create(instruction.Opcode.ToString(), instruction.Type.ClrType, operandTypes, variant);
    }
}
