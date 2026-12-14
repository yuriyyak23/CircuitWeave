# CW-INT-06 · local recheck r9 · 2026-12-14

[Previous r8](STATUS-recheck-2026-12-14-r8.md) remains historical. This update records local diagnostics. No policy, signing, production admission or hosted CI change is inferred.

## Inputs

Initial Core c1c232cd1c896da9a58abb5de6436a24d9ccd4e1, HB dbf77b90ede7f6d749946865d7abf314cc2bc9aa and Studio b782acda82c23d69aee692152b20397c485bd2cb (scoped docs, samples and UIv2 status) were clean. Core HEAD advanced externally to ce8f2026c270c90947e9cc8e7bd999f8046518cf during the checks, recording the effect and workflow edits. HB adapter fixture changes are local over dbf77b9. The external emulator directory has no Git HEAD. Frozen diagnostics use their own pins. SDK 11.0.101, rollForward disabled. Resolved Microsoft.CodeAnalysis.dll SHA-256 6ed5b792ea1ec804ee820bb57b5491ec4b54f45f05f05c21cbe418dd31539e6a, Microsoft.CodeAnalysis.CSharp.dll 15983b454b1e44608fc22c0d63db7798840548a9c4aef025cde97a23810ca0eb.

## Functionality · U4/S1 → U5/S3 and SIMP-02/10

From Core, each exit was 0. First build reported 561 warnings in the dependency graph. TempEnv/effect-r9/run.log SHA-256 6efb0b09bea7e9fb00842354776a44f9bab36f6b517c3c515645ecea583586bf.

~~~powershell
$p = 'tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype'
dotnet restore $p
dotnet build $p -c Release --no-restore
dotnet run --project $p -c Release --no-build --no-restore
~~~

The scalar builder validates a synthetic helper M:Fixture.Next(System.UInt16), semantic text SHA-256 2182646f694b4dbef9e83eb1c7a572d813861f0a1dd64a9badafe28d9e240ed2. The sole compatible row is zero-extend u16 to i32, add one, truncate unchecked. Its maximum intermediate is 65536. The diagnostic interpreter resolves this row to IncrementU16Unchecked. No timing is inferred. The enclosing state machine is hand-built. Its 12 counter cases check clear priority, hold, increment, wrap, helper ordering, version-1 readback and path/result. The carry-shaped 72-case boundary grid is independent of Actual ADC. Predicate inversion now checks both original and mutated paths, results and carry. Stale versions, mismatched operand, body or symbol, absent binding, unknown and throwing calls refuse before evaluation. No exceptional partial-write semantics are admitted. Existing pure scalar, tuple and CFG checks ran in the same executable. They do not prove general common-body equivalence.

From HardwareBridge, the existing independent contract executable directly compiles the adapter and request writer without the Companion project. No new capture host was created.

~~~powershell
$p = 'Tests/CoreHlsRequestV2.ContractTests.csproj'
$a = Join-Path $PWD 'TempEnv/reuse9'
dotnet restore $p --locked-mode --artifacts-path $a
dotnet build $p -c Release --no-restore --artifacts-path $a
dotnet run --project $p -c Release --no-build --no-restore --artifacts-path $a
~~~

Adapter test source SHA-256 907a2dfbd4a328e0a10965be774ba4ed55cda04091af5c06477ba5dd848da7e7. Executable DLL b2727a62a8d8c74a783eabfb963440e1b63f70696378b969fd94d004630cd466. The same synthetic capture is rehashed per adaptation. Request IDs below are hashes of emitted request bytes, not run IDs.

~~~text
Capture reuse PASS capture=d7bad25d8da1519f3f975cb6f98382a1fd7a957cbab7f66b154a0730419d920f snapshotWire=80380aab7139b6029604c33bffb6a9be60f45c7ddc4902fd59931b95d8c841ed companionSnapshot=95dbfea02c5667f2681985ce42d2dda8ed58b0789875a9d04635cd908d130f7b requests=565e01219c53bb2b6f3d253914f8b35c1963391bc74201ca4aad8c0ea25a359a,c5cb18c37eb8bbc8863a6e77f54cded141769dc861175d96cd65ef0f72057de3,eef28b68ee4d972934120fbf325efe5a598daa7ef7bc13b25421f38d96aeffd5,d4965c48d39dcab0c20d03cbd93c3f174fc03fc9730286179d97a61f2645eb3a DiagnosticOnly freshRun=NotEstablished
~~~

Restore/build/run exited 0/0/0, zero build warnings. Run log SHA-256 6c65f1e2c47dcf4109873460cbdfaae0edad6b847ffcb411066f8dc8e327dde5. In order, the four requests select Add, GetLow, Add with changed module intent, and Add with changed target. Identical replay reproduces the first request. Even appending valid JSON whitespace refuses under the original capture pin. CandidateOnly/NotAdmitted. This proves reuse at the adapter boundary only. HB Capture and Core Project/Evidence still need an independent host graph, immutable storage and fresh run binding with actual Csc inputs under ADR-0028.

## Stabilization · CW-INT-06 and UIv2

The [workflow](../../.github/workflows/cw-int-06-bounded-roslyn.yml) ROM job previously searched for obsolete strings. The initial local output check exited 1. Updated checks require the JSON statuses and both mutation results. Local ROM restore/build/run 0/0/0, 256 comparisons, zero mismatches. Mutable ParityTable remains NotEligible under ADR-0021. The frozen ADC job used the same project properties and private fixture copy as the workflow under TempEnv/actualadc-diagnostic. Restore/build/positive 0/0/0, mutated Ops.cs exit 1 with snapshot pin mismatch. Positive log SHA-256 14c5e91e2b3473251b42379820e38ed92a9984a5221c9adb59de53cb4ce5c84d, mutation log a11bb88ba9973bac78fe1d5c3c27878a06afedf390b8ba49d1e99de19f771c94. Of 917504 vectors, 131072 cover ADC_M separately. [Semantic scope and pins](../roadmap/unified-refactoring/08_SEMANTIC_SLICES.md). No captured compiler equivalence or ordered transition proof.

[Studio audit](../roadmap/unified-refactoring/04_STUDIO.md) exited 2 under pwsh, no repair. No publisher/loader code changed. Retention was source-reviewed only. For Actual ADC the ordinary publication, loader, cancellation/rejection replay, native GUI, canonical HWIR and safe pinned RTL are NotRun. Source→RTL remains Unmapped. Core Semantic and Verification owners must resolve ADR-0030, exact helper and parity closure and totality, then obtain a separately approved timing profile and independent transition oracle. ADR-0020 still bounds admission. No CWHLS1017/CWHLS2010 change.

## Qualification · U8

~~~powershell
python tools/qualification/VerifyEvidenceIndex.py --index-path artifacts/csharp-hls/qualification-preflight/20261214-post-r6-recheck-r7/evidence-index.json --core-root . --allowed-root . --allowed-root 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main' --allowed-root 'C:\Program Files\dotnet'
python tools/qualification/VerifyEvidenceIndex.py --self-test
~~~

Both exited 0. Index a6720de982efe69fb8e02d9af0bca12e03460ff2eeaaffbbf0696848fd557a36, 4226 bytes, 4/4 pins matched. Two symlink cases skipped. M0-Q Blocked, M6-Q/M8-Q NotRun, overall NotEstablished. [Recovery](REGRESSION_RECOVERY_2026-12-14.md) remains 1/9. Four Golden inputs are absent. ProcessIsolation and Prototype raw HB logs remain EvidenceUnavailable. Artifact custodians and Verification/Trust must provide exact bytes, independent pins, approved custody and clean-host acceptance. FPGA and ASIC require separate target constraints and physical evidence.
