using CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

if (args is ["--fg-nop-call-edge-source-pins"])
{
    FgNopCallEdgeChecks.Run();
    return;
}

if (args is ["--fg-nop-reader-input-guards"])
{
    FgNopReaderGuardChecks.Run();
    return;
}

if (args is ["--fg03-step-source-edge"])
{
    Fg03StepSourceEdgeChecks.Run();
    return;
}

if (args is ["--fg04-source-syntax-pins"])
{
    Fg04SourceSyntaxPinChecks.Run();
    return;
}

if (args is ["--fg05-06-sem-current"])
{
    await Fg05_06SemCurrentChecks.Run();
    return;
}

if (args is ["--fg02-processop-canonical-sha"])
{
    await Fg05_06SemCurrentChecks.Run(stopAfterProcessOp: true);
    return;
}

if (args is ["--fg04-admission-null-pins"])
{
    await Fg05_06SemCurrentChecks.Run(stopAfterAdmissionPinNulls: true);
    return;
}

if (args is ["--fg03-oracle-bridge-refusal"])
{
    await Fg05_06SemCurrentChecks.Run(stopAfterOracleBridge: true);
    return;
}

if (args is ["--fg04-prepared-identity-stage"])
{
    await Fg05_06SemCurrentChecks.Run(stopAfterPreparedStage: true);
    return;
}

if (args is ["--fg03-wrap-self-overwrite"])
{
    await Fg05_06SemCurrentChecks.Run(stopAfterWrapSelfOverwrite: true);
    return;
}

if (args is ["--fg03-snapshot-capability"])
{
    await Fg05_06SemCurrentChecks.Run(stopAfterSnapshotCapability: true);
    return;
}

if (args is ["--fg04-source-id-collision"])
{
    await Fg05_06SemCurrentChecks.Run(stopAfterSourceIdCollision: true);
    return;
}

if (args is ["--fg05-scheduler-diagnostic"])
{
    await Fg05_06SemCurrentChecks.Run(stopAfterSchedulerDiagnostic: true);
    return;
}

if (args is ["--fg05-schedule-guard-mutations"])
{
    await Fg05_06SemCurrentChecks.Run(stopAfterScheduleGuardMutations: true);
    return;
}

if (args is ["--fg01-public-multiroot-refusal"])
{
    Fg01MultiRootRefusalChecks.Run();
    return;
}

if (args is ["--sem2-historical"])
{
    HistoricalRamBirChecks.Run();
    return;
}

if (args is ["--ram-evidence-malformed"])
{
    RamEvidenceMalformedChecks.Run();
    return;
}

if (args is ["--packed-helper-alias"])
{
    PackedHelperAliasChecks.Run();
    Console.WriteLine("Packed helper alias/effect checks PASS");
    return;
}

if (args is ["--sem1-conditional-helpers"])
{
    Sem1ConditionalHelperChecks.Run();
    return;
}

if (args is ["--ram-straight-projection"])
{
    await RamVariantPipelineChecks.CheckStraightLineProjection();
    return;
}

if (args is ["--ram-wiring"])
{
    RamWiringChecks.Run();
    Console.WriteLine("RAM wiring checks PASS");
    return;
}

if (args is ["--memory-access-analysis"])
{
    RoslynMemoryAccessAnalysisChecks.Run();
    return;
}

if (args is ["--checkpoint-invalid-json"])
{
    CheckpointInvalidJsonChecks.Run();
    return;
}

if (args is ["--ram-bir-replay"])
{
    await RamVariantPipelineChecks.Run(replayOnly: true);
    return;
}

CompilationReuseChecks.Run();
PackedHelperAliasChecks.Run();
RoslynMemoryAccessAnalysisChecks.Run();
ClockedTransitionEntryChecks.Run();
IfReturnBIRShapeChecks.Run();
StraightLineScheduleEntryChecks.Run();
TypedStateSnapshotCommitEntryChecks.Run();
RamWiringChecks.Run();
await RamVariantPipelineChecks.Run();
await StatefulRamMilestoneChecks.Run();
