using CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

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
