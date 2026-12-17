using CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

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
