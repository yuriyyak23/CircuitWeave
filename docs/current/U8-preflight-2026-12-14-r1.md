# U8 readiness and custody preflight — 2026-12-14 · r1

**Classification:** `PreQualificationOnly`. This is a read-only custody/readiness snapshot of current diagnostic evidence. It does not assert M0-Q, M6-Q, or M8-Q acceptance, qualification, admission, signing, or deployment.

## Snapshot identity

| Repository | HEAD | Worktree | SDK |
|---|---|---:|---|
| Core `C:\Users\Yuriy\Desktop\CircuitWeave-main` | `b6040c78300279ca1a3e96d56e6e572499612f63` | 22 dirty paths | `11.0.101`; `global.json` pins `11.0.101`, `rollForward=disable` |
| HardwareBridge `C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge` | `46c816984de3161f35cf8a5cfd95f104c7706d25` | 7 dirty paths | `11.0.101`; `global.json` pins `11.0.101`, `rollForward=disable` |

Both `dotnet --version` probes returned `11.0.101`. Dirty paths were left untouched. Core worktree includes the current R43–R47 diagnostic source/tests and receipts; HardwareBridge worktree includes current R15/R17 probe/verifier artifacts and R16/R18 graph reports. No Golden files or WinUI project were inspected.

## Core R43–R47 evidence

Current receipts and runner logs are available and their receipt/log pins match the recorded bytes. R43–R47 all remain bounded diagnostic evidence: state/memory admission is not established, actual ADC remains `NotEstablished`, canonical HWIR/RTL remain `NotRun`, and Source→RTL remains `Unmapped`.

| Slice | Receipt (current file length / SHA-256) | Exact retained runner evidence | Current source byte availability |
|---|---|---|---|
| R43 source-derived memory-window range | [receipt](STATUS-recheck-2026-12-14-r19-source-window.md) · 4,561 B / `F1F58FB517B7D1822912BF20B9717510810D03CEC2D4944BE44C32C2C822D86E` | [runner log](../../TempEnv/current-head-r43-runner.log) · 15,764 B / `808C60AF2F02216FA1B74BB11FD11B1662A35348B71428DE3F701F7C3D48DF91`; restore/build/run `0/0/0` | Projection and transition checks match R43 source pins: projection 8,605 B / `212527A8FEC4A66E7D23FE336002BEA23C8BCAD962CABA013D97FA605FD129DA`; checks 108,917 B / `84DC056CD90460D3EDA48B98F9D33BA94AF4BE9E9B6006A20BD73CF9B6E46561`. |
| R44 shared typed state-operation binding | [receipt](STATUS-recheck-2026-12-14-r20-state-operation-binding.md) · 3,738 B / `4521EACE1DAF39F29CDC51160D4A1A1EA2CD61AF3DB5B9A51B2F0E74B15C9A45` | [runner log](../../TempEnv/current-head-r44-runner.log) · 15,837 B / `7976132AF4CEEF54293206A1992649A1A9DFF8DE1F73CECB2C95A6765797A1F8`; restore/build/run `0/0/0` | `BehavioralEffectMultiTargetJoinCfgChecks.cs` matches its 21,944 B pin / `8A64777979A2848689CDC3FB6570AEA8F0D5594769FD5CBB3D4D7DD508FA862A`. The exact R44 `BehavioralEffectTransitionPrototype.cs` (69,729 B / `A305C03C9092A8B1573BD4E2E90FF14C5BE5A25965CE9C0D8BBF4AA98286BE89`) and `BehavioralEffectOperationCompatibilityChecks.cs` (6,815 B / `62B31C8EA1EC3FC05F79DFF630D94844AEFC5B8BF5176D0B18CFE349124A4353`) are superseded in the shared worktree by R45 versions; those historical exact bytes are not separately archived here. |
| R45 typed Convert/Add state path | [receipt](STATUS-recheck-2026-12-14-r21-convert-add-state.md) · 4,201 B / `C868084FB5335D79D73F7430B6C341D2787CDC39EC2DA3A67584A183C9479F56` | [runner log](../../TempEnv/current-head-r45-runner.log) · 16,253 B / `1CA1C4936FE0BE963922DA6CDC025D3F25E7EFCA2A2093407114E399635AF119`; restore/build/run `0/0/0` | R45 prototype 74,021 B / `6745E94198AC8A62C48425AA96BC39627735F71E8B00F3C848279E5E379B9EB7` and operation catalog 8,174 B / `2E9CFDCD79C041AE3E05736937D3B7EAD599ADFB71EC4EFD27351276C1DDA751` remain exact. R45 `BehavioralEffectNumericStateTransitionChecks.cs` (15,893 B / `FEBDF0A539006D32A2ADC090E59D98F1047C2E51A23887026CED77180ED3DC7F`) and `Program.cs` (232,628 B / `4752FD779110EF5951315302C9224D3E8CAAA809067E29C53BFF66130815509F`) were superseded by later R46/R47 changes; those historical exact bytes are not separately archived here. |
| R46 Roslyn-derived numeric ref-state transition | [receipt](STATUS-recheck-2026-12-14-r22-roslyn-ref-state-projection.md) · 3,197 B / `318C4E9F6B0FBD69300A4A28F7F1A8E8738762DAF83E9BC81FDB662AA0845256` | [runner log](../../TempEnv/current-head-r46-runner.log) · 14,768 B / `0356B62C2990D52F8A05F50AB9A80F02EA96A35758F3296DF993A6CC3EF3454C`; build/run `0/0` | Projection 16,390 B / `E9716E447A87060D2335BDB981A8ACD3E93D745652E92E22596B504CFC44308D`; numeric transition checks 16,107 B / `CE40936E63764AD949125521200A07C087E61F5DD76EA0EBED943FCF83688CA6`; both match recorded R46 pins. |
| R47 Roslyn-derived numeric state CFG join | [receipt](STATUS-recheck-2026-12-14-r23-roslyn-numeric-state-join.md) · 3,756 B / `683BFAA0C509A0AB41CF0790B46C2961677D0793056914238DCE1ED29ED27178` | [runner log](../../TempEnv/current-head-r47-runner.log) · 15,134 B / `DCE46C986D76C8BD78F35DC88BA478FE2AE4DF15C72663B7DD73E6927E8DD3E9`; build/run `0/0` | Join projection 23,829 B / `FFCB3BDB093C64367E5C7A41EC2AC8BBE9FD7BA345700B2687B0134794528C18`; join checks 17,828 B / `64DE0913CCDA24863A4A405164B4D687789B31A6D174EF3775B65331B3A22982`; both match current R47 pins. |

The R43–R47 receipts are local markdown records, not an immutable signed package. Current source bytes for R43, R46 and R47 are available at their recorded pins. R44/R45 receipts and run logs remain available, but the superseded source versions identified above are `EvidenceUnavailable` as exact bytes. This limits clean replay of those earlier source revisions; it does not invalidate later R46/R47 evidence that pins their own inputs.

## HardwareBridge R15–R18 evidence

HardwareBridge status: [R15](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md), [R16](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md), [R17](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md), and [R18](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md).

| Slice | Retained evidence and byte verification | Recorded command outcomes |
|---|---|---|
| R15 disposable direct-Csc witness | The [70-file manifest](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/TempEnv/r40-csc-analyzerconfig-consumption-probe/artifacts/r40/evidence-manifest.json) and valid Csc receipt (73,759 B / `52FAC1F6062CB0FB88C5FE9801B18564CEE2AD76006F565B6453E0D572F62877`) are present. A read-only local pass over all manifest entries found 70 present, 0 missing, 0 length/SHA mismatches. Manifest 23,436 B / `433963AE98C361B91C2FAEE62D6F76BB39711ACAA4626096C366223EB5EB298B`; output `consumer.dll` 3,584 B / `50B597B071D191B08F9A52984943D1369460FD4C38CEA63A33C8B1457E68E736`; README 4,742 B / `BEF09B529580CCD0BD4CB20033BF6389EFE562C1163DF6C2371AB1459512EA62`; runner script 15,486 B / `1BD268B58B66D6247E9837A19F680D0270B8B6660DE96F50B1B60892C92D4BD2`. | Probe outer exit `0`; generator restore/build, verifier build, direct Csc, and independent output verification `0`; missing-key Csc `1`; duplicate analyzer-config rejected in local preflight. Pre/post pins covered 182 ordered compiler inputs. These are disposable witness results only. |
| R16 universal-capture graph | [Report](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/TempEnv/r41-current-universal-capture-graph/graph-report.json) · 10,887 B / `11E65D8E4FBCD58E6507FE8A599F61CBFCB53B50B405434D06FDCB0327F2503B`; present. | Graph assertion exited `0`; four evaluated entrypoint graphs; `independentUniversalCaptureHost=Absent` for that scoped graph. |
| R17 independent evidence-manifest verifier | Verifier script 5,390 B / `99FFC4695F57FADBC205A12D0B57013D2C3057456EC113350E0D9988416CE88B`; self-test 6,306 B / `95490BA3AB22EA87A295E763F0583A7EC4D7C3ED00C0FEF05AD7E7C8CF52989E`; both present. It verifies the R15 manifest package. | Verifier and disposable-copy self-test exited `0`; self-test baseline `0`, six negative cases `1`, retained package unchanged. No production reader or concurrent-replacement claim. |
| R18 fresh reader and graph replay | [Graph report](../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/TempEnv/r46-universal-capture-graph/graph-report.json) · 10,887 B / `55D58F225A2D5AFD0C27F0536C0C7D60F1E6008D227CBB4B5C5C4EDB74ACF8FD`; present. Short-path restore/build/runner logs are present: 540 B / `5B745B5A883BC86F93EDF27449D78877279CC7D3CBE49889E32E2C5D07F1EBBE`, 438 B / `818E6D37A48810D5EFC42FDD8E34DDCD24CCB33083F7FFC7BD7DB00B2C434070`, and 828 B / `31956B1D142D2599B051F718FC064BC2B45C272B9293971961B513DAA086917C`. | Locked reader restore/build/full runner `0/0/0`, 41 reader refusal mutations and 12 synthetic identity refusal cases; graph replay `0`. `independentUniversalCaptureHost=Absent`. |

R15–R18 only prove the cited disposable, reader-fixture, and graph scopes. Production capture writer/host is `NotRun`; actual fresh-run binding and stable path/byte identity through real Csc child exit are not established; real production Csc consumption is `NotEstablished`; `sdkClosureComplete=false`; strict `CWHLS1017` remains in force. ADR-0028 owner decisions and independent acceptance remain prerequisites.

## Clean-host prerequisites and qualification status

The present machine is **not** a clean-host acceptance result: both worktrees are dirty, and the Core R44/R45 historical source pins noted above are unavailable as separate exact-byte artifacts. A clean-host replay should use immutable input packages with per-file path/length/SHA pins, a clean checkout at explicitly selected revisions, SDK `11.0.101` with roll-forward disabled, locked restore, and independently retained command outputs. For HardwareBridge capture it additionally needs the applicable ADR-0028 owner decisions, an approved same-run observer that binds ordered analyzer-config operands to resolved paths and bytes through Csc exit, exact Csc consumption and generated-output evidence, complete compiler/analyzer/runtime closure, and an independent strict-reader/refusal verifier. For Core M6-Q it needs a frozen source/request session, exact owned symbols and source/compiler inputs, independent transition oracle and mutations under applicable ADR decisions. M8-Q additionally needs a reviewed ordinary non-WinUI UIv2 loader route over accepted immutable publication bytes, refusal/cancel last-good retention, and separate native GUI acceptance if that gate is requested. Physical FPGA/ASIC acceptance needs its own target, constraints, tool pins, and physical evidence.

| Gate | Snapshot result | Owner / retry condition |
|---|---|---|
| M0-Q | `Blocked`; no Q acceptance. | Core Contracts/Trust + HardwareBridge Capture/Windows Host: settle applicable ADR-0028 decisions, prove production capture/fresh-run identity, exact Csc consumption and closure, then independent clean-host reader acceptance. |
| M6-Q | `NotRun`; Core R43–R47 remain `DiagnosticOnly`, production admission `NotAdmitted`, actual ADC `NotEstablished`. | Core Behavioral IR/Verification: after applicable owner decisions and a frozen source/session package, prove exact source→typed transition semantics with independent oracle/refusal evidence; do not infer timing or commit. |
| M8-Q | `NotRun`; no accepted Core Design Set publication or actual loader acceptance in this package. | Core publisher + Studio Integration: after accepted immutable publication bytes and loader contract exist, verify ordinary UIv2 acceptance, refusal/cancellation retaining last-good; keep native GUI separate. |
| Qualification overall | `NotEstablished`; acceptance `false`, admission `None`, signing `false`. | Qualification custody/independent verifier; retry only after the above scoped gates and exact evidence packages exist. |

## Read-only inventory commands and results

Run from the Core root; each command exited `0`:

```powershell
git rev-parse HEAD
git status --short
Get-Content global.json
dotnet --version
```

Repeat `git -C <HardwareBridge-root> rev-parse HEAD`, `git -C <HardwareBridge-root> status --short`, `Get-Content <HardwareBridge-root>\global.json`, and `dotnet --version` from the HardwareBridge root; all exited `0` and returned the identities above. SHA/length checks used `Get-FileHash -Algorithm SHA256` plus `Get-Item.Length`; those completed with exit `0`. The R15 manifest inventory read each listed path and compared its current length and SHA-256 without invoking the probe or changing files; result `70/70 present`, `0` mismatches. No restore/build/test/launch was performed for this snapshot.

This append-only receipt records custody/readiness facts only. It does not update historical receipts or promote any acceptance, admission, trust, deployment, or qualification state.
