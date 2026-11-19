# CW-INT-10 post-merge hardening: frozen input inventory and evidence demotion

**Owner:** CircuitWeave Core / Verification S2+S6. **Backlog:** CW-INT-10,
[11 master plan](../roadmap/circuitweave/11_Compiler_Pipeline_Automation_Master_Plan.md),
[12 execution packages](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md).
**Base reviewed:** `master@26724fc70a1cb7c403aa50d8e0f41383202a22ac`
after [CW-INT-10 PR #17](https://github.com/yuriyyak23/CircuitWeave/pull/17),
merged 2026-11-19 15:32 UTC. This is a **small fix, not completion**.

## Reproduced code-level gap

In the merged independent ladder, a simulator could yield an apparently valid
`Passed` stage result, mutate the source/RTL/lock/frozen input after it ran,
then leave the `RtlSimulation`, `GoldenVectors` or formal/equivalence
stage as `Passed` even when `SourceIdentity` was subsequently `Blocked`.
The overall mandatory ladder was blocked, but downstream consumers of individual
stage receipts could mistakenly reuse stale proof.

Additionally `ExpectedVectorPayloadSha256` was validated only against its
caller-provided `material.Vectors`. An attacker changing **both** the vector list
and its digest could supply a self-consistent shortened/reordered set.
`OriginalInputPins`/`FrozenInputPins` could similarly be shortened to omit
required source/HWIR/RTL/PE/PDB/manifest files.

## Implemented fail-closed behavior

- Before any oracle or simulator execution, the existing runner now
  re-derives all 22 exact allowlisted `AddWord` vectors (edge + SplitMix64,
  `cw.verification.addword-vectors/v1`) and compares their serialized bytes
  AND SHA-256 with the frozen input. Caller-updated digest alone cannot bypass.
  Mismatches are `HWV1012 Blocked`.
- Require complete `cw-int10-frozen/rtl` snapshot structure:
  source, oracle source, lock, HWIR, PE/PDB, vector set, manifest, resolution,
  target, RTL manifest, every declared RTL input. Require pins within the
  capture root; original inputs may not be aliases into the frozen root.
  Invalid inventory is `HWV1013 Blocked`.
- Before execution, rehash both original files and frozen snapshots. Recheck
  manifest/resolution/target DTO projections. Cancellation propagates.
- Preserve a separate copy of each successful native/fixture tool's returned
  output artifact list and digest. At the end of all verification stages,
  rehash those output artifacts too. A later formal/trace adapter cannot mutate
  a previously passing simulator report without revoking its receipt.
- After every tool/trace stage, rehash source, lock, HWIR, RTL, oracle source,
  all frozen/original files, current vector order and captured DTOs.
  If any replay mismatch is observed, all previously `Passed` **or**
  `Failed` dependent stage dispositions are demoted to `Blocked`
  (`HWV1014`). Stages that were already `Blocked` or `NotRun` remain
  unchanged. The original root-cause code `HWV0618`/`HWV1012` is retained
  on the specific invalidated input stage.
- Pinned file and UTF-8 lock reads reject symbolic links in **any path ancestor**
  as well as the leaf. This preflight does not solve TOCTOU at the OS layer;
  trusted OS-level isolation through CW-INT-14 remains necessary.
- Changes are confined to the existing `IndependentVerificationRunner` and
  `ImmutableVerificationEvidence`; no new executor, verification authority,
  source resolver, binding promotion or EDA registry. Older non-frozen P06
  material remains supported.

## Regression matrix (tests are fixtures, not a native proof)

| Case | Expected |
| --- | --- |
| Legacy P06 simulator mutates original source after returning valid pairs | SourceIdentity HWV0618; RtlSimulation and other prior PASS -> HWV1014 Blocked |
| Frozen session simulator with 22 correct pairs mutates producer source | All prior Passed/Failed -> Blocked; no accepted result |
| Shortened vectors plus forged matching `ExpectedVectorPayloadSha256` | HWV1012 before oracle/simulator |
| Missing HWIR pin in frozen listing | HWV1013 before oracle/simulator |
| Original pins alias frozen paths | HWV1013 before oracle/simulator |
| Source file exists beneath a symlinked ancestor | Blocked despite matching SHA |
| Tool output changed by a later trace comparator | RTL simulation HWV0618; other formerly Passed stages HWV1014 Blocked |
| Standard frozen positive fixture | SourceIdentity / canonical snapshot still readable; real Golden attestation remains Blocked on fake PE/PDB |
| Native simulator, formal SBY/EQY, stateful/CPU, FPGA/ASIC | NotRun/Blocked without independent evidence |

Test command (SDK pinned by `global.json` to `11.0.100-rc.2.26504.105`):

```bash
dotnet restore tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj
dotnet build tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj --no-build --no-restore -c Release
```

**QA status at authoring:** host has no `dotnet`/`csc` executable, so
build/restore/test are **NotRun** rather than reported as PASS.
GitHub Actions job status is assessed separately after opening the PR;
only actual runner steps, logs and terminal exit codes qualify.
Golden C# is never changed by this fix; fixture source is restored by tests,
and raw Golden SHA agreement is an independent gate, not inferred from HEAD.

## Compatibility and remaining blockers

`cw.verification.evidence/v2` and public DI signatures remain unchanged.
`cw.verification.addword-vectors/v1` now strictly requires canonical vector
selection and a complete captured pin inventory. This is deliberately
fail-closed behavior, not a new interchangeable format.

The source PE/PDB/runtime must still be independently qualified by P02 and
the approved Golden host; the current scalar reference calculation is not
independent RTL simulation or a universal CPU oracle. Downstream CW-INT-11
(native RTL sim/formal), CW-INT-12 (evidence promotion), CW-INT-13 (stateful
CPU), CW-INT-14 (OS isolation), CW-INT-15/16 (physical) are not promoted
by this fix. Bridge `Observed` remains only software observation.
