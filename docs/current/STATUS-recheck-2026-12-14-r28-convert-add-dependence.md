# Core R52 — typed Convert/Add dependencies in Roslyn scalar SSA

Date: 2026-12-14 (Europe/Moscow)

## Revision and scope

Core HEAD during verification: `f491318ae4e653c4f4caa2180cb46db071fab8c0` (commit `342`); SDK `11.0.101`, `rollForward=disable`. The R52 test entry point and fixture were committed in this revision; this verification additionally tests the local source-binding mutation checks in `RoslynScalarConvertAddDependenceChecks.cs`. No public schema, production admission, canonical HWIR, RTL or scheduler-selection path changed.

Exact method: `ConvertFixture.Fold(byte u, sbyte s)`, documentation ID `M:ConvertFixture.Fold(System.Byte,System.SByte)`. Its `MethodDeclarationSyntax.ToFullString()` SHA-256 is `5272783d0fb9191fcb87c390538e5075265ad174a8c5b04a3ca5645180cd70cc`. Existing Roslyn scalar SSA emits two `Argument` inputs, byte zero-extend to Int32, sbyte sign-extend to Int32, Int32 Add and unchecked Int32-to-UInt16 truncate. The test asserts the exact argument ordinals, operand binding/order, types, conversion kinds and four-operation source profile. It derives three SSA `Value` edges: each input Convert to Add, then Add to Truncate. The operation compatibility table independently covers 9 same-type numeric Add rows and 81 numeric Convert pairs across scalar BIR, multi-result and one-block CFG; that table does not itself establish source binding or value semantics.

The compiled fixture matched an independent signed-extension/low-16-bit oracle for all 65,536 byte/sbyte pairs. Checked Convert and checked Add are refused by the current scalar builder. Changing a conversion input or reversing source Add operands changes the exact source pin and is refused by the pinned profile. Helper calls are refused. A digest-bound `ScheduleCertificate` verifies feasibility for explicit fixture latency/delay and a 500 ps clock profile; those timing inputs are not inferred from source. A removed edge with the old certificate digest refuses as stale. Completeness is separately checked by exact equality between the derived edge manifest and its independently declared three-edge list.

## Verification

- `dotnet --version` — `11.0.101`.
- `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -v:q` — exit 0; 1,525 warnings, 0 errors. The warning set is primarily existing public XML-documentation warnings in referenced Core projects. Log `TempEnv/f491-r52-final-build.log`, 1,187,443 B, SHA-256 `172B1000B9F94AA9D299725727C5AA9580D4BA19734E42358668390A1AB4F6B1`.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-build --no-restore -- --typed-dependence-only` — exit 0; R50–R52 focused dependence checks passed. Log `TempEnv/f491-r52-targeted.log`, 1,272 B, SHA-256 `33FEA0785C30B81427ECB25BB6AF81FE1C771205697F093F22E1CE8F45D4FD5B`.
- `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-build --no-restore` — exit 0 (independently observed after the final source edit); full behavioral, memory, CFG, BIR/HWIR/MLIR suites passed, including the 65,536 R52 oracle inputs and mutation refusals. Log `TempEnv/f491-r52-runner-replay-1.log`, 16,533 B, SHA-256 `4BAC8137F9C1706E8A9011E534AE4A704B172990A820663E22CBA28696E069BF`.
- `git diff --check` — passed; only working-copy LF→CRLF notices were reported.

## Status and boundaries

R52 is `DiagnosticOnly/FeasibilityOnly`; scheduler selection and production admission `NotRun`; CFG/memory scheduling, HWIR and RTL `NotRun`. This fixture broadens one exact pure straight-line conversion/add shape; it does not establish a general scalar source grammar, production overflow/fault semantics or temporal behavior. Next widen only with held-out source shapes and exact typed-operation compatibility/refusal checks. Keep CFG and memory scheduling excluded until their dependencies and contracts are established; timing continues to come from explicit profiles.

## Concurrent stabilization, HardwareBridge and qualification rechecks

Recovery Row 4's documented no-RID locked restore commands were replayed on Core `b6040c7` in a clean detached worktree and on current Core `f491318`; all six restores exited `0`, 20 tracked lock pins were unchanged in both worktrees, and two smoke-project lockfiles remain absent. Row 4 remains `Partial` pending owner-approved RID policy and all nine lock graphs. Exact evidence is in [R29](STATUS-recheck-2026-12-14-r29-recovery-row4-no-rid.md).

HardwareBridge current HEAD is `b1de8d263fe04317cff838e123f5f05a30863595`, SDK `11.0.101`, roll-forward disabled. Six raw read-only MSBuild graph evaluations exited `0`; they identify graph separation candidates but do not establish an independent production capture host. The locked NodeBuildEvidenceV2 reader/identity gate then passed restore/build/runner `0/0/0`, 41 reader refusals and 12 synthetic identity refusals. See the [HardwareBridge R19 graph receipt](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS-recheck-2026-12-14-r19-universal-capture-graph-evaluation.md) and [R20 reader receipt](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS-recheck-2026-12-14-r20-nodebuild-evidence-reader.md). ADR-0028 remains Proposed/Pending; production writer/host `NotRun`, production Csc consumption `NotEstablished`, M0-Q `Blocked`, M6-Q/M8-Q `NotRun`, qualification `NotEstablished`. Exact path resolution and bytes through real child exit still require owner approval and independent verification.
