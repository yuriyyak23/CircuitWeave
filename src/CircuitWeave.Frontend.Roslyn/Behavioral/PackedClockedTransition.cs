using System.Security.Cryptography;
using System.Text;
using CircuitWeave.Bindings;
using CircuitWeave.Contracts;
using CircuitWeave.Frontend;
using CircuitWeave.HWIR;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace CircuitWeave.Frontend.Roslyn;

public sealed partial class BoundedRoslynHardwareFrontend
{
    /// <summary>
    /// Builds a validated clocked design directly from explicit packed-state source and its
    /// typed SSA graph. No companion scalar equations are required.
    /// </summary>
    public HwValidationResult ExtractPackedClockedTransition(PackedStateSelectionV1 selection,
        IReadOnlyDictionary<string, string> outputPorts, string semanticId,
        HwSequentialClockIntent clock, HwToolchainIdentity toolchain, string repository, string commit,
        out IReadOnlyList<ClockedStateWriteV1> writes, CancellationToken cancellationToken = default)
    {
        writes = [];
        static HwValidationResult Refuse(string reason, string? path = null, int? start = null, int? length = null) =>
            new(false, null, [new("HWI0304", HwDiagnosticSeverity.Error, reason, path, start, length)]);
        cancellationToken.ThrowIfCancellationRequested();
        try
        {
            if (selection is null || outputPorts is null || clock is null || toolchain is null ||
                string.IsNullOrWhiteSpace(repository) || string.IsNullOrWhiteSpace(commit) ||
                string.IsNullOrWhiteSpace(semanticId))
                return Refuse("Packed transition requires explicit source, output, clock, toolchain and repository identities.");
            if (clock is not { Edge: HwClockEdge.Rising, StallPort: null,
                    Reset: { Kind: HwResetKind.Synchronous, Polarity: HwResetPolarity.ActiveHigh, Value: { } resetBits },
                    EnablePort: { Length: > 0 } enable } ||
                clock.ModuleId.Length is < 1 or > 128 || clock.ClockPort.Length is < 1 or > 128 ||
                resetBits.Length is < 1 or > 64 || resetBits.Any(b => b is not ('0' or '1')))
                return Refuse("Packed transition requires rising clock, active-high synchronous reset, reset bits and enable.");
            var projection = AnalyzePackedState(selection, cancellationToken);
            if (!projection.Accepted || projection.StateSsa is not { } ssa || projection.Method is not { } method)
                return Refuse(projection.Refusal ?? "The packed state source did not produce typed SSA.");
            if (!method.IsStatic || !method.ReturnsVoid || method.IsGenericMethod || method.IsAsync ||
                method.IsAbstract || method.IsVirtual || method.IsOverride || method.DeclaringSyntaxReferences.Length != 1 ||
                method.Parameters[selection.StateOrdinal].RefKind != RefKind.Ref ||
                method.Parameters.Any(p => p.GetAttributes().Any(a =>
                    a.AttributeClass?.Name is "HwIgnoreAttribute" or "HardwareIgnoreAttribute")))
                return Refuse("Only a static ordinary ref-state method without exclusions can define a packed transition.",
                    selection.SourcePath);
            if (selection.Fields.Count is < 1 or > 64 ||
                outputPorts.Count != selection.Fields.Count ||
                !outputPorts.Keys.ToHashSet(StringComparer.Ordinal).SetEquals(selection.Fields.Select(f => f.FieldName)) ||
                outputPorts.Values.Any(string.IsNullOrWhiteSpace) ||
                outputPorts.Values.Distinct(StringComparer.Ordinal).Count() != outputPorts.Count)
                return Refuse("Every declared packed state field needs exactly one unique output port.");
            if (toolchain.SdkVersion.Length == 0 || toolchain.LanguageVersion.Length == 0 ||
                toolchain.BackendId.Length == 0 || string.IsNullOrWhiteSpace(toolchain.HardwareLanguageProfile))
                return Refuse("A complete compiler and hardware profile identity is required.");
            if (selection.Fields.Any(f => f.Width != resetBits.Length))
                return Refuse("Shared reset bits must match each registered packed field width.", selection.SourcePath);

            var occupied = new HashSet<string>(StringComparer.Ordinal)
                { clock.ClockPort, clock.Reset.Signal, enable };
            if (outputPorts.Values.Any(name => !occupied.Add(name)))
                return Refuse("Clock, reset, enable and output port names must be distinct.");
            var methodDataParameters = method.Parameters.Where(p => p.Ordinal != selection.StateOrdinal).ToArray();
            if (methodDataParameters.Any(p => p.RefKind != RefKind.None ||
                    RoslynBehavioralScalarBuilder.ScalarType(p.Type) is null))
                return Refuse("Ordinary method parameters must be built-in scalar values.", selection.SourcePath);
            var inputPorts = new string[methodDataParameters.Length + selection.Fields.Count];
            for (int i = 0; i < methodDataParameters.Length; i++)
            {
                string name = methodDataParameters[i].Name;
                if (!occupied.Add(name)) return Refuse("A method input collides with a control or output port.");
                inputPorts[i] = name;
            }
            for (int i = 0; i < selection.Fields.Count; i++)
            {
                string name = "state_" + selection.Fields[i].FieldName;
                while (!occupied.Add(name)) name += "_";
                inputPorts[methodDataParameters.Length + i] = name;
            }
            if (ssa.InitialValues.Count != selection.Fields.Count ||
                ssa.ExitValues.Count != selection.Fields.Count ||
                !ssa.InitialValues.Keys.Select(f => f.Name).ToHashSet(StringComparer.Ordinal)
                    .SetEquals(selection.Fields.Select(f => f.FieldName)) ||
                !ssa.ExitValues.Keys.Select(f => f.Name).ToHashSet(StringComparer.Ordinal)
                    .SetEquals(selection.Fields.Select(f => f.FieldName)))
                return Refuse("The executable SSA graph must define one initial and final value per packed field.");

            var ordinalMap = new Dictionary<int, int>();
            for (int i = 0, compact = 0; i < method.Parameters.Length; i++)
                if (i != selection.StateOrdinal) ordinalMap.Add(i, compact++);
            for (int i = 0; i < selection.Fields.Count; i++)
                ordinalMap.Add(method.Parameters.Length + i, methodDataParameters.Length + i);
            var instructions = new List<Behavioral.BehavioralInstruction>(ssa.ExecutableInstructions.Length);
            var initialIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (field, id) in ssa.InitialValues)
                if (string.IsNullOrWhiteSpace(id) || !initialIds.Add(id) ||
                    RoslynBehavioralScalarBuilder.ScalarType(field.Type) is null)
                    return Refuse("State input SSA values are invalid.");
            foreach (var instruction in ssa.ExecutableInstructions)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (instruction.Opcode == Behavioral.BehavioralOpcode.Argument)
                {
                    if (instruction.ArgumentOrdinal is not int ordinal || !ordinalMap.TryGetValue(ordinal, out int mapped))
                        return Refuse("Behavioral input ordinal does not identify a data or state input.");
                    instruction = instruction with { ArgumentOrdinal = mapped };
                }
                instructions.Add(instruction);
            }
            var types = new List<Behavioral.BehavioralScalarType>();
            foreach (var p in methodDataParameters)
                types.Add(RoslynBehavioralScalarBuilder.ScalarType(p.Type)!);
            foreach (var slice in selection.Fields)
            {
                var field = ssa.InitialValues.Keys.Single(f => f.Name == slice.FieldName);
                var type = RoslynBehavioralScalarBuilder.ScalarType(field.Type);
                if (type is null || type.Width != slice.Width)
                    return Refuse("Packed field SSA type does not match the explicit slice width.");
                types.Add(type);
            }
            var results = new List<Behavioral.BehavioralFunctionResult>();
            var selectors = new List<Behavioral.BehavioralFunctionResultSelector>();
            string[] returnValues = new string[selection.Fields.Count];
            for (int i = 0; i < selection.Fields.Count; i++)
            {
                string fieldName = selection.Fields[i].FieldName;
                var field = ssa.ExitValues.Keys.Single(f => f.Name == fieldName);
                returnValues[i] = ssa.ExitValues[field];
                if (string.IsNullOrWhiteSpace(returnValues[i]) ||
                    RoslynBehavioralScalarBuilder.ScalarType(field.Type) is not { } resultType ||
                    resultType.Width != selection.Fields[i].Width)
                    return Refuse("Packed field exit SSA value has the wrong type or width.");
                results.Add(new(i, fieldName, resultType));
                selectors.Add(new(i, null, returnValues[i]));
            }
            if (instructions.Count is < 1 or > 16_384)
                return Refuse("Packed executable graph exceeds its instruction bound.");
            var operations = new Dictionary<string, Behavioral.BehavioralHwirOperationMeaning>(StringComparer.Ordinal);
            foreach (var instruction in instructions)
            {
                if (!Behavioral.BehavioralScalarOperationRules.TryGetProperties(instruction.Opcode, out var properties) ||
                    properties is not { Effects: Behavioral.BehavioralScalarEffectKind.None,
                        Faults: Behavioral.BehavioralScalarFaultSemantics.None, HasImplementedHwirMaterialization: true } ||
                    properties.OperandCount != instruction.Operands.Count)
                    return Refuse("Packed transition contains an unsupported executable operation: " + instruction.Opcode);
                if (instruction.Opcode is not (Behavioral.BehavioralOpcode.Argument or
                    Behavioral.BehavioralOpcode.Constant or Behavioral.BehavioralOpcode.Copy or
                    Behavioral.BehavioralOpcode.UnaryPlus))
                    operations.Add(instruction.Result, new(HwOverflowMode.Wrap, HwFaultSemantics.None));
            }
            SyntaxNode declaration = method.DeclaringSyntaxReferences[0].GetSyntax(cancellationToken);
            if (declaration is not MethodDeclarationSyntax methodSyntax)
                return Refuse("Packed-state method must use an ordinary C# method declaration.");
            var sourceIdentityDigest = selection.SourceSha256.ToLowerInvariant();
            Microsoft.CodeAnalysis.Text.LinePosition line =
                declaration.GetLocation().GetLineSpan().StartLinePosition;
            HwSourceOrigin origin = new(repository, commit, selection.SourcePath, method.ContainingAssembly.Name,
                method.ContainingType.ToDisplayString(SymbolDisplayFormat.CSharpErrorMessageFormat), method.Name,
                sourceIdentityDigest, HwSourceRole.Primary, line.Line + 1, line.Character + 1,
                declaration.SpanStart, declaration.Span.Length);
            HwSourceOrigin ResolveOrigin(Behavioral.BehavioralOrigin location)
            {
                string path = location.Path.Replace('\\', '/');
                var sourceHash = inputs.SourcePins().FirstOrDefault(p =>
                    string.Equals(p.Key.Replace('\\', '/'), path, StringComparison.Ordinal)).Value;
                string digest = sourceHash is { Length: 64 } ? sourceHash.ToLowerInvariant() : sourceIdentityDigest;
                SyntaxTree tree = method.ContainingAssembly.DeclaringSyntaxReferences().Select(r => r.SyntaxTree)
                    .FirstOrDefault(t => t.FilePath.Replace('\\', '/') == path) ??
                    method.DeclaringSyntaxReferences[0].SyntaxTree;
                int safeStart = Math.Clamp(location.Start, 0, tree.Length);
                int safeLength = Math.Clamp(location.Length, 0, tree.Length - safeStart);
                var owner = tree.GetRoot(cancellationToken).FindNode(new(safeStart, safeLength), getInnermostNodeForTie: true);
                var ownerMethod = tree.GetRoot(cancellationToken).DescendantNodes()
                    .OfType<MethodDeclarationSyntax>().Where(n => n.Span.Contains(owner.Span))
                    .Select(n => tree.GetCompilationUnitRoot(cancellationToken) is not null
                        ? null : null).FirstOrDefault();
                var position = tree.GetLineSpan(new(safeStart, safeLength), cancellationToken).StartLinePosition;
                return origin with { Path = path, Line = position.Line + 1, Column = position.Character + 1,
                    SpanStart = safeStart, SpanLength = safeLength, IdentityDigest = digest };
            }
            var boundary = new Behavioral.BehavioralFunctionBoundary(
                selection.MethodDocumentationId, sourceIdentityDigest,
                types.Select((type, ordinal) => new Behavioral.BehavioralFunctionParameter(ordinal, type)).ToArray(),
                results, selectors,
                new Behavioral.BehavioralFunctionBody("packed_entry",
                    [new("packed_entry", instructions, Behavioral.BehavioralTerminatorKind.Return,
                        null, null, null, returnValues)], [], Behavioral.BehavioralFunctionEffectStatus.ProvenPure));
            HwToolchainIdentity scalarToolchain = toolchain with { HardwareLanguageProfile = "hwp-scalar-v1" };
            var outputBindings = results.Select((result, ordinal) =>
                new Behavioral.BehavioralHwirOutputBinding(ordinal, result.Name, outputPorts[result.Name],
                    "packed_driver_" + result.Name, ToHwirType(result.Type), false)).ToArray();
            var materialized = Behavioral.BehavioralFunctionHwirMaterializer.Materialize(boundary,
                new(clock.ModuleId, clock.ModuleId, semanticId, inputPorts, outputBindings, new(0, 1),
                    HwOverflowMode.Wrap, HwFaultSemantics.None, operations, origin, scalarToolchain, [],
                    ResolveOrigin: ResolveOrigin));
            if (materialized.Design is not { Modules: [var combinational] })
                return Refuse("Packed BIR materialization refused: " + materialized.Refusal);
            var nodes = combinational.Nodes.Where(n => n is not HwOutputDriveNode).ToList();
            var stateTypes = new Dictionary<string, HwBitVectorType>(StringComparer.Ordinal);
            foreach (var output in outputBindings)
            {
                var field = ssa.ExitValues.Keys.Single(f => f.Name == output.ResultName);
                var type = BoundedRoslynHardwareFrontend.ScalarType(field.Type);
                stateTypes.Add(output.ResultName, type);
                string outputName = output.PortName;
                var driver = combinational.Nodes.OfType<HwOutputDriveNode>().Single(d => d.Port == outputName);
                string registerId = "packed_register_" + output.ResultName;
                string driveId = "packed_output_" + output.ResultName;
                nodes.Add(new HwRegisterNode(registerId, type, clock.ClockPort, driver.Value,
                    enable, clock.Reset, driver.Origin, HwRegisterEnablePolicy.ResetDominatesHold));
                nodes.Add(new HwOutputDriveNode(driveId, outputName, registerId, driver.Origin));
            }
            var ports = new List<HwPortContract>
            {
                new(clock.ClockPort, HwPortDirection.Input, new(1), HwSignalKind.Clock),
                new(clock.Reset.Signal, HwPortDirection.Input, new(1), HwSignalKind.Reset),
                new(enable, HwPortDirection.Input, new(1))
            };
            for (int i = 0; i < inputPorts.Length; i++)
            {
                if (ports.Any(p => p.Name == inputPorts[i])) return Refuse("Packed input port collides with a control port.");
                ports.Add(new(inputPorts[i], HwPortDirection.Input, ToHwirType(types[i])));
            }
            foreach (var output in outputBindings)
                ports.Add(new(output.PortName, HwPortDirection.Output, output.Type));
            var contract = new HwHardwareContract(semanticId, HwModuleKind.Clocked, ports,
                new(1, 1, clock.ClockPort), clock.Reset);
            var module = new HwModule(clock.ModuleId, clock.ModuleId, ports, nodes, [], contract,
                origin, ClockDomains: [new(clock.ClockPort, clock.Edge, clock.Reset.Signal)]);
            var candidate = new HwDesign("hwir/v0.1", module.Id, [module],
                toolchain with { HardwareLanguageProfile = "hwp-clocked-sync-enable-v1" }, []);
            var reads = new List<ClockedStateReadV1>();
            foreach (var effect in ssa.Effects.Where(e => e.ReadValue is not null))
            {
                var read = effect.ReadValue!;
                reads.Add(new(effect.Field.Name, read.Version, read.Id, read.Type.ToDisplayString(),
                    effect.Field.ContainingType.DeclaringSyntaxReferences.FirstOrDefault()?.SyntaxTree.FilePath ?? selection.SourcePath,
                    read.Source.Syntax.SpanStart, read.Source.Syntax.Span.Length));
            }
            writes = Array.AsReadOnly(outputBindings.Select(output =>
            {
                var field = ssa.ExitValues.Keys.Single(f => f.Name == output.ResultName);
                string exit = ssa.ExitValues[field];
                return new ClockedStateWriteV1(selection.MethodDocumentationId, sourceIdentityDigest,
                    output.ResultName, ssa.ExitVersions[field], field.Type.ToDisplayString(),
                    Array.AsReadOnly(reads.Where(r => r.State == output.ResultName).ToArray()),
                    Array.AsReadOnly(new[] { new ClockedStateInputV1(null, exit) }), exit);
            }).ToArray());
            return new FailClosedHardwareIrValidator().Validate(candidate, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException or
            KeyNotFoundException or FormatException or OverflowException)
        {
            return Refuse(ex.Message);
        }
    }

    private static HwBitVectorType ToHwirType(Behavioral.BehavioralScalarType type) =>
        new(type.Width, type.IsSigned ? HwSignedness.Signed : HwSignedness.Unsigned);
}
