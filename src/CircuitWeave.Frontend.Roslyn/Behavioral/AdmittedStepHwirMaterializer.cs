using CircuitWeave.HWIR;

namespace CircuitWeave.Frontend.Roslyn.Behavioral;

internal static class AdmittedStepHwirMaterializer
{
    internal static BehavioralFunctionHwirMaterializationResult Materialize(
        BoundedRoslynHardwareFrontend.AdmittedStepStage stage,
        BehavioralFunctionHwirMaterializationOptions options,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(stage);
        ArgumentNullException.ThrowIfNull(options);
        token.ThrowIfCancellationRequested();

        if (stage.Projection.Effects.Length != 4 || stage.Retirement.Reads.Length != 3 ||
            stage.Retirement.NextMemory.Length != 65_536 ||
            stage.Projection.ImageSha256 != stage.ImageSha256 ||
            stage.Projection.Effects[0].OperationId != "step.fetch-opcode" ||
            stage.Projection.Effects[1].OperationId != "sta.read-low" ||
            stage.Projection.Effects[2].OperationId != "sta.read-high" ||
            stage.Projection.Effects[3].OperationId != "sta.write-accumulator")
            return BehavioralFunctionHwirMaterializationResult.Refuse(
                "Admitted Step memory effects or immutable retirement do not match the bounded STA contract.");

        if (stage.CanonicalBirSha256.Length != 64 || stage.SourceSha256.Length != 64 ||
            options.ModuleId.Length == 0 || options.ModuleName.Length == 0 ||
            options.SemanticId.Length == 0 || options.Toolchain is null || options.SourceOrigin is null)
            return BehavioralFunctionHwirMaterializationResult.Refuse(
                "Admitted Step materialization requires pinned artifact and target identity inputs.");

        return BehavioralFunctionHwirMaterializer.Materialize(stage.Boundary, options);
    }
}
