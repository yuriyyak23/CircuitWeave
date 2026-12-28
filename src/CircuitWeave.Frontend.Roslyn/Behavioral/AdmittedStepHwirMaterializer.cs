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
            string.IsNullOrEmpty(stage.ImageSha256) ||
            stage.Projection.Effects[0].OperationId != "step.fetch-opcode" ||
            stage.Projection.Effects[1].OperationId != "sta.read-low" ||
            stage.Projection.Effects[2].OperationId != "sta.read-high" ||
            stage.Projection.Effects[3].OperationId != "sta.write-accumulator")
            return BehavioralFunctionHwirMaterializationResult.Refuse(
                "Admitted Step memory effects or immutable retirement do not match the bounded STA contract.");

        if (stage.CanonicalBirSha256.Length != 64 || stage.SourceSha256.Length != 64 ||
            string.IsNullOrWhiteSpace(options.ModuleId) || string.IsNullOrWhiteSpace(options.ModuleName) ||
            string.IsNullOrWhiteSpace(options.SemanticId) || options.Toolchain is null || options.SourceOrigin is null)
            return BehavioralFunctionHwirMaterializationResult.Refuse(
                "Admitted Step materialization requires pinned artifact and target identity inputs.");

        // A scalar result cannot preserve the admitted memory effects and artifact pins.
        // Refuse even if a malformed boundary has empty operation collections.
        return BehavioralFunctionHwirMaterializationResult.Refuse(
            "Effectful Step HWIR materialization requires a memory and state transition capability.");
    }
}
