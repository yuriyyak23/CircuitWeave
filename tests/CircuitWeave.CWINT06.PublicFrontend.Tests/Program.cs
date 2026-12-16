using CircuitWeave.CWINT06.BehavioralMultiResultPrototype;

CompilationReuseChecks.Run();
RoslynMemoryAccessAnalysisChecks.Run();
ClockedTransitionEntryChecks.Run();
IfReturnBIRShapeChecks.Run();
StraightLineScheduleEntryChecks.Run();
TypedStateSnapshotCommitEntryChecks.Run();
