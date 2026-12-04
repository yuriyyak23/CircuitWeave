# CW-INT-01…16 — исполнения, зависимости и тесты

Current status: [STATUS](../../current/STATUS.md) and [COMPATIBILITY](../../current/COMPATIBILITY.md). This document retains its dated baseline, target dependencies and historical receipts; it does not establish current qualification or supersede approved contracts.

Runtime constraint: CircuitWeave application, semantic HLS API/CLI, orchestration and publication are .NET/C# first for Windows. Analyzer-bearing project captures require the pinned Linux/WSL generator route: Core freezes/validates requests and a delegated cgroup-v2 + bubblewrap host executes generators. This is an explicit bounded product helper boundary, not a migration-only path; Python is confined to locked route wrappers, Java is not an application runtime. Reproducible runtime installation remains a release gate. See the master plan's Runtime orientation note.

The current CIRCT/native hardware tool path still has Linux-specific dependencies. Keep it behind a Windows-launched isolated helper (such as WSL) or replace it with a supported Windows backend before claiming Windows hardware acceptance; Linux remains a tool wrapper, never the CircuitWeave application host.

**Status:** this file is the package specification and dated plan, not the live completion register. Some package work and the C# HLS producer path are implemented; use [current STATUS](../../current/STATUS.md) and the [HLS progress/gaps report](../../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md) for current evidence. The remaining CW-INT package gates below still apply. See [master plan](11_Compiler_Pipeline_Automation_Master_Plan.md).
**Repositories:** code owners named in each section; HardwareBridge changes are tracked in the companion repository PR; no change to Golden C# files.

### Current producer handoff checkpoint · 2026-12-04

Core HEAD `09ef94d87436d503dc8267ae0bc52eddf8a18b93` was published from an isolated snapshot SHA-256 `52804594b323610d42d0e90c5d170b63db0785f7c87ca45222107ec2d65d5ea4` as producer image SHA-256 `f2e1223e5f67a3565c728986a694ca2b54110ecf6adf39c54434aa77106fdfd2`. A side-by-side Studio route passed bundle, installation, route-profile and host-profile gates; it completed replay of retained capture v7 → request v13, atomic publication and the ordinary non-WinUI Studio loader. Route lock SHA-256 `c9c919eceef6d520ca899ce8d697cb513176b11086206b4eca79fcf011eb24b0`; installed identity `A62A97447DEB299656BF79669BE5D4E1AD1E3F8BEBDB861270A488D818F44EEF`; live loader log SHA-256 `8283cdff29d807383c694b6ddf13485c91f97d53f0910abb083a89b4a2d2d460`. A separate exact-source RTL check passed all 65,536 UInt16 vectors and detected a width mutant at `0x0080`; this does not promote producer-time verification, Source→RTL lineage, or target qualification. Capture inventory remains `incomplete-unqualified`, generator observation `StructuralOnly / NotEstablished`, publication `CandidateOnly`, Source→HWIR `Partial`, Source→RTL `Unmapped`, and target qualification `NotEstablished`. This is a retained-capture replay, not a fresh HardwareBridge capture, and this route is side-by-side rather than the selected active profile. M0 remains blocked by universal HardwareBridge `CWHLS3001`; exact owner handoff and pins are in [current status](../../current/STATUS.md) and [owner handoff](../../../artifacts/csharp-hls/m0-hardwarebridge-capture-refusal-20261203/owner-handoff-current.v1.json). Full M6 identity, install and gate evidence is in the [current runtime receipt](../../../artifacts/csharp-hls/capture-runtime-republication-20261203/republish-receipt.json).

### Historical producer handoff checkpoint · 2026-12-03

M6/M8 now has a rebuilt Core v5 producer image and Studio route using the corrected distinction between raw canonical-HWIR artifact SHA and domain-separated validator digest. Core Release CLI build and CWINT05 Release passed; Studio's installed route/profile gates, exact 8080 capture route, atomic v5 publication and non-WinUI loader passed. This run remains `CandidateOnly`, Source→HWIR `Partial` (6 rows), Source→RTL `Unmapped`, atomic receipt `rtlVerification=NotRun` at publication; separate Icarus recheck `PASS`, target qualification `NotEstablished`, and reproducible distribution `NotEstablished`. M0 remains blocked at universal HardwareBridge `CWHLS3001`; recapture requires the approved import/effects contract and Core-bound exact pins. Machine-local runtime and full SHA lineage: [handoff summary](../../artifacts/csharp-hls/m6v5-domain-fix-20261203/handoff-summary.json) and [runtime record](../../csharp-hls-runtime-bundle.md#v5-sha-domain-fix-handoff--2026-12-03). This dated status supplements the package specification below.

### Bounded C# unsigned-right-shift slice · 2026-12-03

The bounded frontend admits built-in C# `>>>` only for exact signed `Int32` / `Int64` operands with `Int32` shift counts. Implicit numeric promotions from `sbyte`, `byte`, `short`, `ushort` or `char`, unsigned operands, and overloaded `>>>` operators remain refused. Lowering uses the existing canonical HWIR `lshr32_mask5` / `lshr64_mask6` opcodes; C# count masking uses the low 5/6 bits, including negative counts. A clean CWINT06 Release rebuild completed with 1,903 warnings and 0 errors (log [here](../../../TempEnv/cwint06-unsigned-right-shift-build-20261203.log), SHA-256 `e03108151a0505e85ec1f7a6212a11cf4e21819c00f836a89a3971e0e93cfc12`). The full bounded-frontend run passed 134,748 vectors; its arithmetic-shift mutant was detected and overload refusal passed (log [here](../../../TempEnv/cwint06-unsigned-right-shift-run-20261203.log), SHA-256 `26ca1404a71113d82d717bc3e7c1fb255ec91c124ced4b229b690458cfaef09d`). This reuses the current HWIR version; no canonical schema change or captured 8080 method admission is claimed. RTL and target qualification remain `NotRun` / `NotEstablished`.

[Локальная матрица исполнения](../../../artifacts/processor-20261114/integration-20261121/integration-matrix.json) дополняет исторический backlog текущими ограниченными результатами и условиями приёмки. Production handoff и Processor остаются открыты.

### Current general C# HLS producer route — 2026-11-29

This producer route is a separate Core-owned bounded pipeline; it does not imply completion of the legacy CW-INT-03..16 Golden/Processor qualification gates below.

- **Implemented and live-accepted:** versioned semantic request factory from exact capture bytes/SHA and typed context; supported SDK project capture with graph/TFM/defines/references/compile-item mode; child-first generator-route v2 with one frozen request, isolated observation, attachment and attestation per analyzer-bearing node; capture schemas through v11 and request schemas through v17; validated canonical HWIR, pinned firtool candidate RTL and atomic Studio publication. The retained 8080 publication is specifically capture v7 → request v13 → atomic receipt v5 / publication evidence v3, opened by the ordinary Studio loader. Exact HardwareBridge root capture and a two-node `ProjectReference` fixture passed producer → `StudioWorkspaceLoader` on their recorded historical versions. The December 1 route handoff v10 itself is historical: its live attempt refused `CWHLS3003` before generator execution; later v15 and current side-by-side routes passed, without a new HardwareBridge evaluation capture. See the [v10 reassessment](../../csharp-hls-runtime-bundle.md#v10-runtime-handoff-reassessment--2026-12-04) and [current retained route evidence](../../csharp-hls-runtime-bundle.md#retained-route-input-evidence-refresh--2026-12-03).
- **Fail-closed rule:** analyzer inputs without generated bytes or a signed zero-output observation refuse with `CWHLS1017`. `StructuralOnly / NotEstablished`, candidate RTL and `Unmapped` links must not be promoted without independent proof.
- **Isolation envelope:** each generator is bounded by the host contract (up to 8 CPU cores, 8 GiB memory, 64 processes and 30 minutes); host service/parent limits are 8 cores, 12 GiB, zero swap and 128 tasks. Studio's outer route coordinator has a separate 16 GiB cap for materializing the exact SDK/project graph. The outer cap does not replace per-generator cgroup attestation.
- **Still open:** native UIv2 project-button acceptance; reproducible/distributable component acquisition, installer and machine-profile generation; broader roots/language support; independent RTL verification and CPU/stateful qualification. Full evidence and artifact identities: [HLS progress/gaps report](../../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md).

### Current implementation check — 2026-12-02

- Core Release CLI build on HEAD `c4c4b096` succeeded with 0 errors and 3,865 XML-doc warnings. Exact 8080 capture `CWHLS3000` SHA-256 `fb8da335c72210c852ba77c6a7d9d3e5aceb7a7facc46bb3f4688452c7bd171d` (9 sources/176 references, 2 SDK analyzers/14 dependencies). v11 sandbox request `CWHLS3002` binds current host pins SHA `2c9249d47c362e338bffb9b45c4163a4892bd6398087a3eaa9f621e8ea82410b`; request document SHA `a0abc727f25b6d779cfd538de19f91998de9cb70fa22416204e72c7444b2bdfe`, digest `377d038777a68433b81b89eff9d67743330edd83403a152b1854ba2f00d23797`, input snapshot SHA `fe6e6c509ada8e9c9da235cb293b00225893518b08cd55e7143d61dd4badc449`. Fresh signed observer returned zero generated sources for both analyzers (`CWHLS3005`); `attach-generated` verified and linked it to the exact capture (attached capture SHA `cfdd3e1ea567d6c3c3622be55f5627ee95b47d2315e3b442ee94c9850310b389`). Receipt: [`generator observation`](../../../artifacts/csharp-hls/m0-8080-capture-20261202/generator-observation-v11-20261202/receipt.json). Evidence stays `StructuralOnly / NotEstablished`. A candidate typed `Utils.GetLow(int)` request now binds attached capture SHA `cfdd3e1ea567d6c3c3622be55f5627ee95b47d2315e3b442ee94c9850310b389` and request SHA `37f1617d9ceca2f7dd8749183d696aa867eade9b5348232e89653240c2d01e5e`; seven C# blobs match upstream commit `fee1c8b05cc67a148871bb7a6b705ea18ee53c39`, while local csproj differs. The request produced canonical HWIR SHA `a852ac61966c634458771b950ec641f814903a277b4c42344d4c86faf1b21e6a` in atomic v4 publication `CandidateOnly`; zero-latency intent remains assumed, source identity is not cryptographically established, RTL is `NotRun`, The non-WinUI `StudioWorkspaceLoader` opened the manifest (7 sources, inventory true, 2 HWIR artifacts, 11/11 artifact pins); log SHA-256 `b57cc819bd31d1baa7f28ce3526130343d2664b6da5074470b3728f6a1666b73` is under Studio `TempEnv/studio-loader-harness`. A fresh universal HardwareBridge capture still refuses `CWHLS3001`; props SHA `6663c9a5…605048` and targets SHA `0d8d8fa9…bd533` mismatch approved pins. Import review remains `Unreviewed / NotAdmitted`; resolve owner-approved import/effects contract before recapture. Studio v11 runtime/profile gates pass; sandbox outer host gate lacked firtool pins and is not an environment verdict. CWINT05 Release suite passed after canonical package-folder normalization; its positive PackageReference fixture, graph-root boundary cases and new cross-host Windows-root assertions completed. Log: `TempEnv/cwint05-followup-20261202/cwint05.log` (1,551,274 bytes, SHA-256 `b6c8e98d315e44ab20ac49708935c19e2515ea971d4802f8b0c14aba8c977d79`).
- Targeted `CircuitWeave.CWINT06.BoundedRoslyn` Release build used `dotnet build tests/CircuitWeave.CWINT06.BoundedRoslyn/CircuitWeave.CWINT06.BoundedRoslyn.csproj -c Release --artifacts-path TempEnv/octet-slice/build --nologo` and succeeded with 0 errors and 1,904 XML documentation warnings. The built executable command was `dotnet TempEnv/octet-slice/build/bin/CircuitWeave.CWINT06.BoundedRoslyn/release/CircuitWeave.CWINT06.BoundedRoslyn.dll`. The suite now reports 69,056 vectors, including the 8080 byte-packing fixture with all 65,536 octet combinations with an independently compiled differently named method, refused checked conversion, and passed mutation/refusal checks. The run reported 67,264 total vectors, `JoinOctets` canonical HWIR SHA-256 `7d91bcea47cc53133dec6dfd795c8fbee0ebfee0e42fab6a5d6d5e050bb4ed54`, and `RTL=NotRun`. Log: `artifacts/csharp-hls/octet-slice/run.log`, 4,180 bytes, SHA-256 `839bdd8fc9b52c2a93f59fa8c5ca155191efb60a65741d59aa0584c56d6a2494`. The baseline run before that fixture passed the Golden-shaped IL differential over 1,728 vectors with TEMP/TMP under `TempEnv/architecture-check` and separate build outputs under `TempEnv/architecture-check/dotnet-artifacts`.
- CWINT06 `GetLow(int) → byte` fixture separately asserts `and → trunc(signed32→8) → bitcast(unsigned8)` and matches 1,792 values against independently compiled `ProjectLowByte(int)`, covering every low-byte residue across seven high-word sign classes; checked narrowing refusal passes with `HWR0404`; a structurally valid mask mutant is detected. Candidate HWIR SHA `acfc75288ff11151d3acf1d4557e999912eae9b830e8f7d9b922743bd51a0fe4`; Release log `TempEnv/cwint06-getlow-20261202/run.log`, 4,275 bytes, SHA-256 `288e93f542c6d8c8798eb8670ceaa85e8ffdaf58816a5620b9a867380d995875`. This is a separate frontend fixture; captured 8080 context and RTL equivalence remain unestablished.
- Exact root `emu8080.Core.Utils.GetLow(ushort)` now has an end-to-end candidate route on the retained exact capture: request SHA `3c0a906cf51243fda813c2af699e856c784b6892c09647251afc601068e46d21`, producer receipt SHA `26769bd66164d03d57ad5e098584532404993513b49711d6f72d96f0eb50ec18`, canonical HWIR SHA `3cd44af837163cac8a217c7ec80907baa34ae23169743caf2d3876ec0d5f23be`, candidate RTL SHA `6038c7802eedbb0c6a231aae9e3aa48bf846fb5c9866cd29bd293b97fcd40e4f`. Studio non-WinUI loader admitted the copied publication; atomic receipt remains `CandidateOnly`, source→RTL `Unmapped`, and target qualification `NotEstablished`. Test-only ushort route passed 65,536 independent values and HWR0404 checked-narrowing refusal; independent Icarus RTL check passed 65,536 values and detected a width mutant at `0x0080`. Build log SHA-256 `83b8eae3e738522db9f3d180cd205f84a7586e490253cc798d2abc22ad720888`; run log SHA-256 `b7f1e751e15a6763015b4fecb76464660bafdcc3ed8e45b4787ac43fe1990b83`. Full pins and exact paths: `artifacts/csharp-hls/m0-8080-capture-20261202/getlow-u16-live-handoff-receipt-v1.json`.
- A separate check of the v9 published `hls-smoke-add` unsigned 32-bit direct-wrap RTL fixture passed 263 Icarus vectors and detected an XOR mutant at vector 3. Receipt: `artifacts/csharp-hls/rtl-verifier-v4/finalhandoff9-live-rtl-check.json`, 1,936 bytes, SHA-256 `13d8a26ee14cc64d990b4f97e2d7db36bdc75ecb3251e1f5ed6c926a79f9ec2f`. This result is independent of the 8080 frontend fixture, leaves source mapping `Unmapped`, and does not establish target qualification.
- For v10, profile generation succeeded after an initial `CWHLS4005` path-validation refusal. Profile SHA-256 is `4f0a1eef4ccf971ac06cdc3a52921041166aa2add8f608a509b97947d63e18da`; Studio's installed-runtime content and route-profile gates passed for 7,423 files / 998,613,600 bytes, runtime identity `80F454D3718692508060BCBA08F5A74B5F5FA130740B3BC6C8E13DAF6BAED590`. The separate candidate host-profile gate passed for request SHA `03571c0f405cf7a93119266a0c24fd1715b9d23bf38c10cf521d2c2c68e0055a`, verifying the Core lock, WSL runtime, 118-file firtool closure, cgroup-v2 and bubblewrap profile. The active product route remains v9. A distinct v10 live route attempt against the exact 8080 capture was refused `CWHLS3003` before generator execution because its locked Core CLI lacks the cross-platform Windows graph-root fix; rebuild/re-pin is required. Fresh host budget attestation and generator observation remain `NotRun`. Logs: `CircuitWeave-Studio-main/artifacts/csharp-hls-finalhandoff10/runtime-gate.log`, `route-profile-gate.log`, and `host-profile-gate.log`.
- Core then reacquired the 35 exact Ubuntu 26.04 packages against v10's signed acquisition inputs; the package tree matched its locked receipt (SHA-256 `0a4a7e553b60e1430ef78f3a4ca1a6852caa27779f6f96c4fdcd227ca72604e1`, 6,213 files / 2,804,573,794 bytes). Route v11 was composed and installed in Studio `TempEnv`: lock SHA-256 `5342755d58d26b253838e29c5af95dac0c0c512e89fbb0c88796efe726aaed78`, 7,405 files / 997,823,580 bytes, installed identity `C3E89024EC0D28BD9FE2F8F534E945881895CD702245223FF77CB212BA295ECF`. Studio non-WinUI runtime and route-profile gates passed; host pins SHA-256 `2c9249d47c362e338bffb9b45c4163a4892bd6398087a3eaa9f621e8ea82410b`, route profile v3 SHA-256 `a932839b6c6898fdd2269df5e5de263bc10a9fec548f12f14a3f34b13b8941f5`. Read-only host preflight passed. The attempted outer producer-host gate refused the `CWHLS3002` sandbox request because it lacks pinned firtool path/SHA; no valid final semantic producer request exists. Fresh budget attestation, generator execution and 8080 publication/loader remain `NotRun`; route v11 is `CandidateOnly`, and the active product profile remains v9. See [v11 handoff receipt](../../artifacts/csharp-hls/m0-8080-capture-20261202/generator-route-v11-handoff-receipt.json). Do not treat v10 gates as v11 gates.
- The exact bounded language and refusal matrix, existing HWIR model boundaries and architecture questions requiring ADR are recorded in the [language and architecture matrix](../../implementation/CW_HLS_language_and_architecture_matrix_2026-12-01.md). These facts do not promote general C# support or 8080 method admission.

Windows local SDK selection is pinned to stable .NET SDK `11.0.100` with prerelease selection disabled. The current Core solution and pinned-toolchain AppContainer version probe passed locally under this pin; hosted parity remains pending. Earlier RC2 receipts retain their original tool identity and scope.

Windows AppContainer probe from 2026-11-25 is candidate-only evidence: the C# host passed local altered-lease and overlapping ACL-root refusal, outside TEMP read/write and network denial, timeout and caller-cancellation cleanup checks, and compiled one synthetic source with staged SDK Roslyn `csc.exe`. The probe is included in the Windows workflow for future hosted runs; the host has not run the pinned Golden Csc workload. It does not close CW-INT-03, CW-INT-10, trust handoff, or Windows replay acceptance; see backlog key `windowsAppContainerHostProbe20261125`.

The pinned Golden Release profile has a rechecked primary Csc command and frozen input rows; its captured `csc.exe` hash equals the locally staged SDK compiler hash. A local C# manifest pins and stages the 1,140-file .NET/Roslyn/analyzer closure with matching source/destination hashes. Staged `csc.dll -version` and a synthetic C# compile both exited 0 inside capability-free AppContainer; the 3,072-byte PE hash was independently rechecked. Signed toolchain provenance is not established; captured Golden argv, analyzer workload, input consumption and output comparison remain unqualified. See `windowsDotnetCscToolchainCandidate20261125` and `pinnedGoldenCscToolchainAudit20261125`.

Follow-up 2026-11-25: a bounded external TEMP junction preserved a synthetic Csc PE's absolute CodeView PDB path inside capability-free AppContainer, then removed the alias and restored ACL snapshots. Outside-TEMP read/write and loopback denial passed with an active listener. Exact-file grants now reject a hardlinked outside sentinel and prevent adjacent-file writes. Independent focused host run exited 0; log `artifacts/processor-20261114/windows-appcontainer-alias-timeout-20261125-independent.log`, SHA-256 `97659CDCBFCC677E12F067D89C871662ACFF9EADEE566E01909BDCC8154080FA`; direct-input manifest SHA-256 `DB116A489690375E81CD2CF04EE05C131EB8C05B2FAC6C58B2D18277D9E079A`. This is synthetic mechanism evidence only. Golden replay, same-user concurrent path replacement resistance, hosted parity, trust and hardware acceptance remain open.

The current primary replay plan test also passed as a synthetic C# layout check. It preserves actual observed argv ordinal ranges and refuses missing/stale/altered rebases, output-profile pins, and Golden binding mutations. The actual current preflight remains `Blocked`: the exact captured CWD path exists, the broad compiler-output junction collides with three relative source inputs, available V3/V4 artifacts bind older Core/Capture pins, and current-pin profile producers are absent. See backlog `capturedPrimaryAppContainerPreflight20261125` and receipt `artifacts/processor-20261114/captured-primary-appcontainer-preflight-20261125.json` (SHA-256 `F1457A2BED352830BCE4D481D62F19B9E506D5B2A4343AAFCBF18A77B7A7F2EC`). This plan test does not launch a compiler.

The captured PE/PDB path identities are absolute under the original TEMP working directory. A synthetic junction-working-directory experiment reproduced the supplied alias in CodeView, but it ran outside AppContainer. Exact-file ACL support passed a staged synthetic Csc PE overwrite in a read-only tree and restored the original file ACL, but security review identified a hardlink path and missing neighbor-write denial check; treat the grant as provisional until those negatives pass. PDB/refout remain untested. Next prerequisite is a safe, reversible external CWD alias validated under AppContainer; do not add `/pathmap` and call that the captured original argv.

The Windows PowerShell entry point `eng/circuitweave.ps1 --help` launched from `%TEMP%` and exited 0 with stable .NET SDK 11.0.100; that invocation compiled with 684 warnings and no errors. This is a CLI startup/help check only; its output still says RTL/formal verification is `NotRun` and elaboration/RTL commands are planned rather than implemented. Log: `artifacts/processor-20261114/windows-csharp-entrypoint-20261125-stable-sdk.log`.
## Topological dependency map

```mermaid
flowchart TD
  P01[01 CI] --> P02[02 Portable bridge] --> P03[03 Ingestion] --> P04[04 Binding verification] --> P05[05 Composition]
  P03 --> P06[06 Frontend]; P04 --> P06; P05 --> P06
  P06 --> P07[07 Passes]; P06 --> P08[08 CIRCT]; P05 --> P08
  P01 --> P14[14 Isolation]; P05 --> P14; P14 --> P08
  P05 --> P09[09 Candidate publication]; P08 --> P09
  P03 --> P10[10 Oracle]; P04 --> P10; P05 --> P10
  P08 --> P11[11 Native verification]; P10 --> P11; P14 --> P11
  P09 --> P12[12 Evidence]; P10 --> P12; P11 --> P12; P04 --> P12
  P06 --> P13[13 Stateful CPU]; P08 --> P13; P10 --> P13; P11 --> P13
  P08 --> P15[15 FPGA]; P12 --> P15; P14 --> P15
  P13 --> P16[16 ASIC]; P14 --> P16; P15 --> P16
```

## Package specification standard

Required for every implementation PR: linked ticket ID, implementation scope and exact file diff, schema and migration strategy, source/lock/target/tool pins, positive + negative + mutation + independent evidence tests, runtime resource profile, clean-host result, and a documented `Blocked/NotRun` on unavailable tools. A package may be split into several smaller PRs; do not skip acceptance or create 16 feature-branch stubs. Some dependencies can be developed in parallel in draft but cannot be accepted without predecessor receipts.

## CW-INT-01 — Build, branches and CI baseline
**Priority:** P0. **Depends on:** none. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- .github/workflows/net11-scaffold.yml
- .github/workflows/ext-cw15-e2e.yml
- .github/workflows/cw-p14-cli.yml
- eng/build.ps1
- eng/build.sh

**Implementation steps:**
- Сверить все triggers с default master, убрать historical main/feature-only mandatory checks; отделить managed harness jobs от native qualification jobs; официальный clean-root restore/build, различение required/conditional/NotRun.
- Добавить versioned CI capability inventory; пререквизиты SDK 11, cross-repo pins, доступность toolchains, nonzero/empty job steps, гвард source no-write.

**Acceptance:**
- Clean checkout master действительно запускает обязательные jobs; typed blocked native is not green release qualification; branch-only workflows не оставляют master без проверки.

**Refusal/mutation tests:**
- Неверная ветка, missing SDK, bad bridge path, skipped native, zero-step CI, changed Golden bytes, bad runner logs.

**Output / exit gate:** R0 clean-baseline receipt и новая матрица CI status; CI not considered proof. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

**Implementation handoff (2026-11-19, partial / awaiting hosted qualification):** [CW-INT-01 Core R0 instructions](../../implementation/CW_INT_01_CI_Baseline.md) document the `circuitweave.ci.r0-receipt/v1` managed receipt, master triggers, Golden no-write guard, failure/NotRun matrix and native EXT15 No-Go. CLI full-solution portability still depends on CW-INT-02 and HB-INT-01; do not mark CW-INT-01 end-to-end complete until real hosted SDK/command receipts and separate Golden identity are reviewed.

## CW-INT-02 — Portable HardwareBridge dependency and boundaries
**Priority:** P0. **Depends on:** CW-INT-01. **Implementation owner:** CircuitWeave consumer + opt-in HardwareBridge producer.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Cli/CircuitWeave.Cli.csproj
- src/CircuitWeave.Cli/CandidateCliWorkflow.cs
- Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/HardwareBridge.Hwir.csproj (other repo)

**Implementation steps:**
- Устранить обязательные ProjectReference с путями 'HybridCPU Compilers'/'CircuitWeave-main' из обычного Core CLI/bridge build; отделить source-only interchange от HWIR-specific tests; внедрить pinned external input/opt-in adapter вместо copy/paste source.
- Обеспечить отсутствие циклического build graph и неизменность Golden проектных файлов; совместимость старых P14 command fixtures через explicit test host.

**Acceptance:**
- Оба проекта собираются из разных путей на чистой машине; Core может стартовать без второго репозитория и выдаёт typed missing-bridge; pinned integration действительно импортирует bytes.

**Refusal/mutation tests:**
- Wrong repo SHA, checkout moved, no bridge available, malformed package, reversed dependency, unowned file writes.

**Output / exit gate:** Portable ingest boundary и detached bridge fixture. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-03 — Read-only bridge ingestion and large closure transport
**Priority:** P0. **Depends on:** CW-INT-02. **Implementation owner:** CircuitWeave consumer + opt-in HardwareBridge producer.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Frontend.Roslyn/ (new isolated bridge reader)
- src/CircuitWeave.Cli/CandidateCliWorkflow.cs
- src/CircuitWeave.Frontend.Abstractions/HardwareFrontend.cs

**Implementation steps:**
- Прочитать hybridcpu.hardwarebridge.sidecar/v1 как unqualified software facts: strict schema, 16MiB bound, expected live source digest, PE/PDB/refs, roots, body/metadata roles; различить BridgeSnapshotDigest от Companion SourceInputDigest.
- Для 1k+ файлов ввести versioned bounded index/chunks с per-chunk hashes + root closure; без подмены Bridge v1 и без new compiler in HardwareBridge.

**Acceptance:**
- Входной artifact имеет проверенные реальные bytes и current root; metadata-only не становится body owner; большой Processor capture проходит потоково и не требует огромного единичного JSON.

**Refusal/mutation tests:**
- Duplicate property/roots, stale payload hash, missing chunk, truncated source, changed reference, unowned body, oversize, malicious path.

**Output / exit gate:** Captured immutable input index + typed diagnostic import. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-04 — Independent source verifier, bindings and multi-lock
**Priority:** P0. **Depends on:** CW-INT-03. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Bindings/Resolution/BindingContracts.cs
- src/CircuitWeave.Bindings/Resolvers.cs
- src/CircuitWeave.Bindings/HardwareBindingLockCodec.cs
- src/CircuitWeave.Orchestration/HardwareCompilationCoordinator.cs

**Implementation steps:**
- Реализовать защищённый IIndependentBindingSourceVerifier, который re-derives Roslyn owned body and compiler source/assembly closure; провести verifier через existing resolver and lock; target/clock/port/memory intent выносить во внешний manifest.
- Ввести проверяемый multi-binding resolution/lock path без ослабления прежнего singleton admission, контроль всех graph edges, version/profile migration и независимую semantic contract проверку.

**Acceptance:**
- Production resolver возвращает admitted только при полном source+assembly+target+policy identity; 2+ bindings в согласованном замке без локальной подмены Verify.

**Refusal/mutation tests:**
- Manifest has extra binding, forged source hash, stale lock, duplicate overload, wrong SDK, unknown HW role, changed target.

**Output / exit gate:** Authoritative current binding closure и multi-binding lock. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-05 — Single production composition root and build sessions
**Priority:** P0. **Depends on:** CW-INT-04. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Orchestration/BuildSession.cs
- src/CircuitWeave.Orchestration/HardwareCompilationCoordinator.cs
- src/CircuitWeave.Cli/Program.cs
- src/CircuitWeave.Cli/CandidateCliWorkflow.cs

**Implementation steps:**
- Единый DI composition root связывает существующие IHardwareBindingResolver, IHardwareFrontend, IHardwareIrValidator, IHardwareBackend, IHardwareVerificationLadder, evidence gate, IManagedWorkScheduler и IHardwareBuildSessionFactory.
- Owned session creation/recheck, frozen ordered stage/artifact receipts и guarded policy profiles; no second workflow runtime; сохранить historical scalar fixtures и case-independent diagnostics.

**Acceptance:**
- CLI создаёт session и реально вызывает Core Coordinator для candidate; absence independent verifier/tool означает typed Blocked; immutable existing workspace and no fake accepted output.

**Refusal/mutation tests:**
- Missing backend, malformed policy, wrong session root, symlink workspace, cancel, timeout, stage enum ordering regression.

**Output / exit gate:** Single injectable Core-owned composition root and session receipt. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-06 — General bounded C# semantic frontend and HWIR
**Priority:** P0. **Depends on:** CW-INT-03, CW-INT-04, CW-INT-05. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Frontend.Roslyn/RoslynAdmission.cs
- src/CircuitWeave.Frontend.Roslyn/RoslynOwnedBodyClosureAnalyzer.cs
- src/CircuitWeave.HWIR/BoundedHwirSemanticValidator.cs
- src/CircuitWeave.HWIR/Modules.cs

**Implementation steps:**
- Вынести hardcoded AddWord exact root в compatibility adapter; general exact-symbol IOperation/CFG dispatch допускает только versioned supported constructs: scalar arithmetic/bit patterns/branches after proof; расширить signedness, side effects, provenance.
- Выделить чистые typed lowering rules Core-owned; unsupported heap/async/EH/native/uncertain loops отказ. Bridge-specific projections пока остаются regression fixtures.

**Acceptance:**
- Два разных source-owned Golden метода проходят один frontend без отдельных классов-имен; semantic HWIR equals independent Golden oracle on positive/edge vectors.

**Refusal/mutation tests:**
- Bad sign extension, checked overflow, recursion, unowned helper, constant-folding bug, unsupported side effect, ambiguous root.

**Output / exit gate:** Supported-profile capability matrix + deterministic canonical HWIR. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-07 — Deterministic pass integration and equivalence obligation
**Priority:** P1. **Depends on:** CW-INT-06. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Orchestration/PassExecution/DeterministicHardwarePassExecutor.cs
- src/CircuitWeave.Orchestration/PassExecution/External/ExternalOptimizationCandidateExecutor.cs
- src/CircuitWeave.Orchestration/HardwareCompilationCoordinator.cs

**Implementation steps:**
- Добавить optional pre-emission hook Existing Executor с actual module snapshots; revalidate outputs, record per-pass before/after digests and cache; semantics-changing passes remain unproven until independent check.
- Убрать опасность overwrite in-place; journal merged into existing stage receipt; script/optimizer policy only via existing bridge.

**Acceptance:**
- Serial/parallel determinism, cache replay, failed pass rollback, changed semantic pass must not become verified.

**Refusal/mutation tests:**
- Nondeterministic pass, mutable shared module, stale cache, wrong child digest, optimizer wrong RTL, cancellation after partial result.

**Output / exit gate:** Versioned pass execution journal + revalidated design. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-08 — Native CIRCT backend emission through existing SPI
**Priority:** P0. **Depends on:** CW-INT-05, CW-INT-06, CW-INT-14. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Backend.Circt/CirctBackend.cs
- src/CircuitWeave.Backend.Circt/CirctScalarCandidateEmitter.cs
- src/CircuitWeave.Backend.Circt/HierarchicalCirctMlirLowerer.cs
- src/CircuitWeave.Orchestration/HardwareCompilationCoordinator.cs

**Implementation steps:**
- Реализовать approved IHardwareBackend.EmitAsync (фактический EmitAsync) через существующий candidate emitter и ToolBridge для admitted profiles; freeze RTL files within owned session, SHA digests, exact flags, failed-tool diagnostics.
- Развести EmissionSucceeded vs independently AcceptedHardware на новой версии DTO, без изменения текущего доказательного gate; разработать multi-module hw/comb/seq lowering постепенно.

**Acceptance:**
- CLI/Coordinator производит фактический pinned .sv, синтаксический lint, повторный byte-identical run; до verifier status remains candidate.

**Refusal/mutation tests:**
- Wrong binary hash, unsupported state/memory, malformed .sv, post-run tampering, missing tool, stdout truncation.

**Output / exit gate:** Owned candidate RTL file set + real CIRCT run receipt. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-09 — Candidate artifact lifecycle and publisher integration
**Priority:** P0. **Depends on:** CW-INT-05, CW-INT-08. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Orchestration/External/Acceptance/Ext15CandidatePublicationPreflight.cs
- src/CircuitWeave.Visualization.Publishing/StudioCompilationPublicationService.cs
- src/CircuitWeave.Visualization.Publishing/StudioSnapshotPublisher.cs

**Implementation steps:**
- Публиковать только revalidated HWIR+candidate RTL из ResearchCandidateAsync и даже после дальнейшей verification failure; пройти Ext15 candidate preflight, CAS publication via existing StudioSnapshotPublisher.
- Сохранить отдельные statuses stage result/verification; copy raw proof/physical as supplementary untrusted facts; no fake Accepted or synthetic preview digest.

**Acceptance:**
- Real candidate publishes one immutable bundle on success; refusal does not update stable manifest; signed source/target/circt hashes linked.

**Refusal/mutation tests:**
- Stale HWIR, mutated RTL same name, fake proof PASS, duplicate supplement, output crash during staging, mutable file.

**Output / exit gate:** Candidate-only build history and live project pointer. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-10 — Independent verification inputs and Golden oracle attestation
**Priority:** P0. **Depends on:** CW-INT-03, CW-INT-04, CW-INT-05. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Verification/IndependentLadder/VerificationInputs.cs
- src/CircuitWeave.Verification/VerificationContracts.cs
- src/CircuitWeave.Verification/IndependentLadder/IndependentVerificationRunner.cs

**Implementation steps:**
- Реальные frozen VerificationMaterial provider и independently qualified oracle for supported Golden scalar method; external source/assembly attestation links to current binding and chosen inputs.
- Golden runtime sandbox/replay policy для stateful source, separate environment. Bridge Observed delegate не принимается автоматически как independently trusted.

**Acceptance:**
- Golden oracle and exact input vectors read from immutable session; provenance gate verifies source/assembly+symbol; mismatch blocks.

**Refusal/mutation tests:**
- Different oracle assembly, in-process arbitrary delegate, changed vector list, stale PDB, invalid source digest, timeout.

**Output / exit gate:** Qualified oracle materials and scope-specific attestation. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-11 — Real native RTL simulation and formal/equivalence adapters
**Priority:** P0. **Depends on:** CW-INT-08, CW-INT-10, CW-INT-14. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Verification/External/Simulation/IcarusVectorSimulationProvider.cs
- src/CircuitWeave.Verification/External/Sby/SbyFormalProofProvider.cs
- src/CircuitWeave.Verification/External/Eqy/EqyRtlEquivalenceProvider.cs
- src/CircuitWeave.Verification/IndependentLadder/PinnedProcessVerificationAdapter.cs

**Implementation steps:**
- Соединить existing Icarus/Verilator transport, SBY and EQY raw adapters с approved native tool host, record actual source/RTL/target/stimulus paths, output hashes, witness/property scope.
- Поставить independent attestation verifier, проверяющий сами результаты в заявленном scope; temporal proofs отдельны от scalar proof.

**Acceptance:**
- Golden↔RTL native simulation + wrong-sign/latency/width mutation detected; qualified formal witness validates independently, unknown/timeout remain blocked.

**Refusal/mutation tests:**
- Missing proof file, text PASS forgery, no actual solver, changed RTL after check, expected mismatch, censored trace.

**Output / exit gate:** Native simulator/formal receipts with independent scope. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-12 — Evidence authority, immutable replay and acceptance
**Priority:** P0. **Depends on:** CW-INT-04, CW-INT-09, CW-INT-10, CW-INT-11. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Bindings/Resolution/BindingContracts.cs
- src/CircuitWeave.Bindings/Resolution/BindingEvidenceRules.cs
- src/CircuitWeave.Verification/IndependentLadder/IndependentVerificationRunner.cs
- src/CircuitWeave.Orchestration/HardwareCompilationCoordinator.cs

**Implementation steps:**
- Реальные IBindingEvidenceArtifactReader, IIndependentBindingEvidenceVerifier и stage attestation authority, accepted policy by scalar/stateful scope; prevent self-certification.
- Стабильный evidence DAG, one binding→many proofs, re-read current source+target+tool before promotion and before publication.

**Acceptance:**
- Only fully independently checked required stages promote; read-only new workspace replay compares tool/artifact digests; forced mutation demotes.

**Refusal/mutation tests:**
- Forged receipt, changed lock, optional NotRun promoted, mismatched target, replaced executable, replay data missing.

**Output / exit gate:** Scoped Accepted RTL with evidence package (not CPU universal Verified). All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-13 — Stateful hardware and HybridCPU CPU composition
**Priority:** P0/P1. **Depends on:** CW-INT-04, CW-INT-06, CW-INT-08, CW-INT-10, CW-INT-11. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.HWIR/Nodes.cs
- src/CircuitWeave.HWIR/Modules.cs
- src/CircuitWeave.HybridCPU/HybridCpuComponents.cs
- docs/roadmap/circuitweave/07_HybridCPU_Porting_Matrix.md

**Implementation steps:**
- Versioned clock/reset/enable, next-state, RAM ports/latency/collision, ready-valid, SMT/lane, pipeline/retire/replay, traps; modular elaboration and source-bound qualified stateful lowering.
- Rank4 4-way scheduler, HardPinned lane6 и memory arbitration остаются Blocked до авторитетного контракта; modules compose gradually to CPU top.

**Acceptance:**
- First counter/reset and RAM slice show independent multicycle Golden↔RTL traces; sub-systems registered in one hierarchy; CPU accepted only after full proofs.

**Refusal/mutation tests:**
- Wrong clock edge, reset polarity, stale count, rank4 guess, memory alias, stall/replay duplication, retire ordering.

**Output / exit gate:** Stateful profile + verified subsystem composition; entire CPU No-Go until end. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-14 — Approved external EDA execution and isolation
**Priority:** P0. **Depends on:** CW-INT-01, CW-INT-05. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.ToolBridge/PinnedProcessToolBridge.cs
- src/CircuitWeave.ToolBridge/External/ExternalToolActionPlanner.cs
- src/CircuitWeave.Orchestration/External/IsolatedFlows/OfflineEdamFlowPlanner.cs

**Implementation steps:**
- Существующий ToolBridge retains process identity/argv/audit; attach reviewed OS-specific isolation driver for Windows and Linux: CPU/RSS/descendants/wall-clock/output/file race, immutable mounts/roots and no network.
- Replace unconditional CW-EXT01-ISOLATION refusal only when runtime can attest required budgets; no plain arbitrary shell/Python/PATH; safe rollback and child-tree termination.

**Acceptance:**
- Approved local native fixture executes inside bounded host and reports actual isolation; hostile fixture cannot escape budgets, touch Golden or create untracked outputs.

**Refusal/mutation tests:**
- CPU/RSS runaway, child spawn, symlink TOCTOU, network egress, PATH injection, DLL preload, cancellation, locked output.

**Output / exit gate:** Reviewable isolated native execution capability via one existing ToolBridge. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-15 — Automated FPGA synthesis/P&R/STA vertical slice
**Priority:** P1. **Depends on:** CW-INT-08, CW-INT-12, CW-INT-14. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Orchestration/External/TargetFlows/ExternalTargetDescriptorAdapter.cs
- src/CircuitWeave.Orchestration/External/TargetImplementationContracts.cs
- src/CircuitWeave.Orchestration/External/TargetFlows/ExternalTargetReportImporter.cs

**Implementation steps:**
- Один approved iCE40 HX8K CT256 flow: accepted RTL+exact filelist+pins → Yosys synth → mapped netlist equivalence → nextpnr P&R → timing analysis, budgets and tool audit.
- Raw reports remain ReportOnly until independent target observation qualifier validates source/target/constraints/input report provenance; no auto-programming.

**Acceptance:**
- Actual FPGA native run and frozen netlist/PCF/timing receipts tied to accepted RTL; no fabricated WNS; rerun same input and compare outputs/declared nondeterminism.

**Refusal/mutation tests:**
- Wrong part, unconstrained clock, mismatched pin, changed P&R result, source candidate not accepted, incomplete report.

**Output / exit gate:** Reproducible target-specific FPGA implementation receipt. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## CW-INT-16 — ASIC target flow and signoff separation
**Priority:** P1/P2. **Depends on:** CW-INT-13, CW-INT-14, CW-INT-15. **Implementation owner:** CircuitWeave.

**Change points (review target, not exact mandatory diff):**
- src/CircuitWeave.Orchestration/External/TargetFlows/ExternalTargetDescriptorAdapter.cs
- src/CircuitWeave.Orchestration/External/TargetImplementationContracts.cs
- docs/implementation/EXT12_Targets.md

**Implementation steps:**
- Separate approved Sky130HD OpenROAD/OpenSTA/PDK flow: library/corner/license pins, synth, floorplan, placement, CTS, routing, extraction, STA and required DRC/LVS checks.
- Physical signoff remains independent third-party/target-specific gate; report import cannot infer ASIC verified from WNS or success code.

**Acceptance:**
- Real routed database and per-corner constraints/STA/DRC/LVS output independently checked; negative library/corner/DRC failures block signoff.

**Refusal/mutation tests:**
- Wrong PDK cell, missing parasitics, unconstrained endpoint, LVS mismatch, stale tech LEF, tool exit-only PASS.

**Output / exit gate:** Qualified ASIC target report bundle; no automatic tapeout. All missing prerequisites remain `Blocked` or `NotRun`, not `Passed`. 

## Cross-project acceptance mapping

| Milestone | Packages | Observable result |
|---|---|---|
| M0 — clean baseline | 01–05 | independent CI + versioned source import + real Coordinator composition |
| M1 — bounded scalar candidate | 06,08,09,14 | exact C# Golden → validated HWIR → native CIRCT RTL → candidate snapshot |
| M2 — independently accepted scalar RTL | 10–12 | native oracle/sim/formal + verified receipts + P02 approval |
| M3 — stateful slice | 13 | Golden multicycle counter/memory/scheduler → actual RTL and bounded evidence |
| M4 — physical FPGA | 15 | accepted RTL → Yosys/nextpnr/timing + target receipt |
| M5 — ASIC | 16 | PDK-pinned full physical flow and independent signoff scope |

**No-GO:** completed packages on paper, executed protocol fixtures or published candidate artifacts do not qualify full Processor or physical signoff.

Локальный срез `AndNot64` добавил lowering scalar `not` с проверкой ширины и SSA collision; 8 292 сравнения actual Golden PE и RTL и mutation detection зафиксированы в [receipt](../../artifacts/processor-20261114/integration-20261121/and-not-generic/receipt.json). Это не закрывает CW-INT-06/10/13: source admission, полный domain и stateful контракт отсутствуют.

CW-R3 локально перенёс финальную live-проверку в guarded publication: при drift после staging итоговый candidate receipt не публикуется. Проверка не является атомарным snapshot, а тест drift вызывает publisher напрямую. [Результат](../../artifacts/processor-20261114/guarded-receipt-20261122/receipt.json).

Идемпотентный повтор guarded receipt и отказ изменённого receipt проверены локально ([результат](../../artifacts/processor-20261114/guarded-retry-audit-20261122/receipt.json)); атомарный snapshot внешних входов остаётся открытым.

Core byte-preflight versioned inventory локально проверил 1 352 staging-копии captured Golden bytes и десять отказов ([receipt](../../artifacts/processor-20261114/full-csc-inventory-20261122/receipt.json)). Manifest получен из capture, не извне одобрен; response не разобран, completeness, execution, ownership и независимый re-emit остаются NotEstablished.

Отдельный SDK Roslyn harness сопоставил сохранённый Golden RSP (1 323 args) и упорядоченные группы captured paths; девять отрицательных проверок в [receipt](../../artifacts/processor-20261114/rsp-inventory-20261122/receipt.json). Штатный Core использует иные Roslyn binaries и отклоняет C# 15 с CS1617. Mapping не утверждён извне; исполнение, полная семантика argv, ownership и независимый re-emit не доказаны.

Изолированный Core-owned SDK response tool локально прошёл Golden и десять отказов ([receipt](../../artifacts/processor-20261114/csc-response-tool-20261122/receipt.json)); он не подключён к основному CLI. Регистрозависимое сравнение отклоняет подмену mapping; одобрение pins, execution и re-emit остаются открыты.

Локальный Core CLI candidate-only response preflight вызвал отдельный SDK tool на Golden capture; [receipt](../../artifacts/processor-20261114/csc-response-cli-integration-20261122/receipt.json). В тесте CLI runtimeconfig временно переключён на RC2; stable runtime, output paths, input completeness, ownership и trusted handoff не квалифицированы.

Обновление response audit: пути PE/PDB и generated directory сопоставлены с локальным capture-derived mapping; 50 индексированных generated paths находятся внутри каталога. `/refout`, полнота/фактическая эмиссия и происхождение generated bytes не установлены. [Receipt](../../artifacts/processor-20261114/csc-response-tool-20261122/receipt.json). Предыдущее OutputPaths=NotCompared относится к старой версии.

Локальный V2 inventory проверил связь parsed `/refout` с capture-derived path и SHA staged reference assembly ([receipt](../../artifacts/processor-20261114/csc-response-tool-20261122/v2-refout-receipt.json)); execution и provenance не установлены. Текущая проверка generated каталога нашла 50 matching файлов без лишних ([evidence](../../artifacts/processor-20261114/integration-20261121/generated-availability-20261122.json)), не атомарный snapshot.

Свежий изолированный Csc replay: 1 299 captured inputs проверены в клоне, refout и 50 generated outputs совпали, PE/PDB имеют другие SHA; причина не изолирована. [Receipt](../../artifacts/processor-20261114/integration-20261121/golden-release/isolated-replay-20261122.json). Первоначальные file reads и generator side effects не трассированы; trusted handoff остаётся открытым.

Повторный изолированный helper replay проверил 1 296 уникальных inputs, в том числе 191 внешний; refout и 50 generated совпали, PE/PDB отличаются. [Qualification](../../artifacts/processor-20261114/integration-20261121/golden-release/isolated-helper-replay-qualification-20261122.json), [структурное сравнение](../../artifacts/processor-20261114/integration-20261121/golden-release/PE_PDB_STRUCTURAL_DIFF_20261122.md). Все 30 561 IL hashes совпали, но metadata/MVID/PDB и пути различаются; причинный эксперимент не выполнен.

Локальный generated snapshot checker проверил 50 файлов против pinned inventory без утверждения execution/provenance ([результат](../../artifacts/processor-20261114/generated-output-set-20261122d/final-check.json)). Контроль при одинаковом cwd и изменении трёх output paths дал различия PE/PDB при совпадающих refout/generated ([receipt](../../artifacts/processor-20261114/integration-20261121/golden-release/output-path-control-20261122/receipt.json)); отдельное влияние cwd не установлено.

При фиксированном cwd отдельное изменение `/out` изменило PE, `/refout` не изменило измеренные outputs, `/generatedfilesout` изменило PE/PDB; 50 generated outputs совпали. [Контроль](../../artifacts/processor-20261114/integration-20261121/golden-release/output-switch-isolation-20261122/output-switch-isolation.json). Причина полного расхождения captured PE/PDB остаётся открытой.

Core candidate composition сопоставил response/inventory и 50 generated файлов по ordinal, hash и origin-relative path ([evidence](../../artifacts/processor-20261114/generated-output-preflight-golden-v1/positive.log)); pins локальные, execution/ownership/admission не установлены. Controlled replay изолировал эффекты трёх output switches ([report](../../artifacts/processor-20261114/integration-20261121/golden-release/output-switch-isolation-20261122/output-switch-isolation.json)); captured PE/PDB parity остаётся открытой.

Контроль только `/pathmap` изменил PE/PDB при совпадающих refout и generated outputs; captured PE/PDB parity не достигнута ([report](../../artifacts/processor-20261114/integration-20261121/golden-release/PATHMAP_ONLY_CONTROL_20261122.md)). Это ограниченный локальный replay, не trusted handoff.

Локальный machine-bound Core replay verifier перепроверил доступные declared bytes и output set ([результат](../../artifacts/processor-20261114/csc-replay-verifier-20261122/positive.json)); исходные file reads, provenance и атомарность не установлены, production portability не заявлена.

Replay verifier отклоняет выход generated path в соседний каталог с общим префиксом ([regression](../../artifacts/processor-20261114/csc-replay-verifier-audit-20261122-agent/audit.json)); provenance и execution остаются NotEstablished.

Семь constructed mask наблюдений pinned Golden PE winner helper совпали с существующим RTL-кандидатом; мутация обнаружена ([receipt](../../artifacts/processor-20261114/pagefault-winner-runtime-20261122/rtl-crosscheck/receipt.json)). Это не cycle или full Processor verification.

Локальный candidate join связывает claims preflight и replay по 50 generated rows ([result](../../artifacts/processor-20261114/csc-full-closure-candidate-20261122/positive.json)), не перечитывая underlying bytes и не устанавливая execution, completeness или admission.

Candidate join сверяет captured response SHA replay с единственной response role inventory; перепинованная подмена отклонена ([checks](../../artifacts/processor-20261114/csc-full-closure-candidate-20261122/independent-negative-cases.json)). Trust, execution и admission не установлены.

Локальный byte-level join перепроверил текущие generated/response/replay outputs ([evidence](../../artifacts/processor-20261114/csc-full-closure-candidate-20261122/evidence.json)); trust, provenance и atomic snapshot не установлены. Pinned winner PE vs existing RTL: 197 376 constructed vectors, finite triple scope ([receipt](../../artifacts/processor-20261114/pagefault-winner-expanded-20261122/receipt.json)).

Коррекция byte-level join: старая версия перечисляла sealed generated paths без rehash их contents; исправленная версия проверяет bytes в трёх деревьях, altered sealed copy отвергнута ([tests](../../artifacts/processor-20261114/csc-full-closure-candidate-20261122/negative-cases.json)). Это не доказывает execution/provenance.

### 2026-11-22 — exhaustive winner mask projection and closure boundary

A direct oracle from Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9` PE (`dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0`, MethodDef `0x06006c03`, IL SHA-256 `f469deec6497613b9a9f97d34d0850a9195f6031e19af57b53204dede3f85908`) matched the existing candidate RTL (`c802ae6989a0eee6bed23b581e3b8f25413459bbdbc8268f542a19bc8123269f`) on all 16,777,216 WB/MEM/EX mask triples. The test fixes lane occupancy to the respective mask and lane indices to 0–7; its inputs are synthetic. The WB-priority mutant produced a fatal mismatch at `81/00/00`; the shell did not reliably record its exit code. Commands, tool hashes and scope: `artifacts/processor-20261114/pagefault-winner-expanded-20261122/full-domain-rtl-receipt.json` in Core. This expands, rather than replaces, the historical 197,376-vector evidence. It does not qualify other RTL inputs, actual production execution, trusted handoff, Processor timing/state, or release verification.

The current full-closure candidate independently rehashes current sealed/raw/replay bytes, but does not authenticate the receipt issuer, prove historical execution, or admit the capture. Positive and ten negative cases are recorded in `artifacts/processor-20261114/csc-full-closure-candidate-20261122/`. Both results remain candidate-only; integration remains incomplete.

### 2026-11-22 — bounded independent Csc profile cardinality

The Core `RoslynCscProfileV2` bounded row limits now permit up to 2,048 source paths, 2,048 references and 4,096 ordered arguments, with the pre-existing aggregate byte budgets and fail-closed option/generator rules intact. `dotnet run --project tests/CircuitWeave.CWINT04.RoslynSource/CircuitWeave.CWINT04.RoslynSource.csproj --configuration Release` passed 187 checks on SDK `11.0.100`; its synthetic 129-source/129-reference fixture independently re-emitted exact PE/PDB bytes for two roots, passed P02 resolution/locking and refused reordered references. [Receipt and log](../../../artifacts/processor-20261114/core-csc-profile-capacity-20261122/receipt.json), SHA-256 `5417b3b2b390118c006da0658467c9d5d0cbee1d3b8085daebe0fc896363ec70`. Golden's analyzers, generators and generated-source roles remain unsupported, and this does not establish Golden provenance/trust or hardware verification.

`CircuitWeave.CWR3.QualifiedCandidate` then passed its synthetic composition regression after the count-envelope change: candidate sidecar/profile flowed through the fixture and its altered pins/options/bytes were refused. Candidate RTL stopped at `CWO0807`; independent verification and promotion remained `NotRun`. [Receipt](../../../artifacts/processor-20261114/core-cwr3-composition-regression-20261122/receipt.json), SHA-256 `bce8ad66e9e014aeaae19eecc332acd468d46d8fb72993f92fdf82a2add1f6f4`. No native RTL or trusted handoff is claimed.

### 2026-11-22 — CW-INT-03 local fixture recheck

The current dirty Core bytes passed `CircuitWeave.CWINT03.BridgeImport` on SDK `11.0.100`: 61 assertions, canonical V1 fixture, V2 positive/negative cases, and a read-only 1,200-file temp source tree. Windows symlink creation was `NotRun` due privilege dependence. [Receipt and log](../../../artifacts/processor-20261114/core-cwint03-fixture-regression-20261122/receipt.json), SHA-256 `3d3e134af0b15b25b033d56a574626a66a794d27d7211a8bdce1a0643409dd95`. The synthetic reader result remains unqualified for cross-repository trusted admission, source semantics or hardware.

### 2026-11-22 — capture root separation and repeat replay

The candidate full-closure join previously accepted the same directory for capture and replay and counted its bytes twice. It now rejects equal or lexically nested sealed, raw and replay roots, including a drive root; linked path components are rejected separately. The final targeted build and positive/14 negative cases are in Core `artifacts/processor-20261114/csc-full-closure-roots-20261122-final/negative-cases.json`. Root separation does not establish physical independence, execution, provenance, atomicity or admission.

An isolated replay followed by the same Csc invocation at the same cwd, response and output paths produced matching PE, PDB, refout and all 50 generated files; `artifacts/processor-20261114/replay-cause-20261122/repeat-comparison.json` records the comparison. This does not identify the cause of the captured PE/PDB mismatch. The V2 Csc profile is passed through composition in the current sources and accepts up to 2048 source paths and 2048 reference paths; the captured closure's 1191 Csc sources and 887 references are within those count limits. The profile still rejects analyzer paths, generator paths and generated-source paths, so the captured compiler invocation cannot yet be independently re-emitted through this profile. Full independent handoff remains open.

### 2026-11-22 worktree follow-up — CW-INT-03 → CW-R3

CW-R3 now requires an externally pinned Csc closure sidecar; Core independently validates its file/argv crosswalk against the imported V2 index and live workspace before composition, repeats the check before publication, and reports the result. The synthetic fixture passed only as `CandidateOnly`; missing input and a freshly rehashed false execution claim were refused. See `artifacts/processor-20261114/cwr3-closure-sidecar-20261122/receipt.json`. The existing bounded Roslyn Csc profile remains independently necessary and still limits supported source admission; full Golden closure, hosted trust and RTL acceptance remain outstanding.

### 2026-11-22 — pinned Golden Csc observation

A clean TEMP clone at the fixed Golden commit built successfully with SDK 11.0.100-rc.2.26504.105; five live MSBuild Csc events were recorded. Evidence: artifacts/processor-20261114/golden-pinned-csc-task-capture-20261122/receipt.json. Classify as unqualified software observation only. It does not satisfy CW-INT-03/04 independent closure, trust, hardware verification or Processor acceptance.

### 2026-11-22 — Windows task-command projection

Bridge preserves the ordered tokens from the externally pinned Golden task events with a Windows parser. The main project projection contains 1,104 source args, 180 references, 10 analyzers, 2 analyzer configs and 3 embedded inputs; stale pin and response-file negatives refuse. [Evidence](../../artifacts/processor-20261114/golden-pinned-csc-task-capture-20261122/projection-receipt.json). This does not establish OS argv/cwd, compile-time input bytes, independent closure admission, or hardware verification.

### 2026-11-22 — Bridge portable default and pin guard

The Bridge HWIR portable Release Rebuild passed with zero warnings/errors on the pinned RC2 SDK. An opt-in build with an empty expected SDK was refused (HBINT0104 WrongSdk, exit 1). [Evidence](../../artifacts/processor-20261114/hb-p0-portable-sdkguard-20261122/receipt.json). Local check only; hosted matrix and full P0 integration acceptance remain open.

Additional positive opt-in check: legacy Release Rebuild passed against clean TEMP Core clone `714e5c939bb1817481cf4970e3e343aa92bfa23b` on available SDK `11.0.100` (exit 0, 1,021 warnings, 0 errors); wrong SDK pin was rejected as `HBINT0104 WrongSdk`. [Receipt/logs](../../artifacts/processor-20261114/bridge-optin-current-core-20261122/receipt.json). This is not the pinned RC2 SDK or hosted acceptance; the dirty Bridge tree and R0 Companion gap remain open.

### 2026-11-22 — hosted run status

2026-11-23 refresh: the remote Bridge `master` is `0d18ae1acc34a582cc8c3b93d01394bc68f598b1`, and GitHub reports the branch unprotected. Its newest three visible workflow runs are historical failures on `e0fdfde` and `66e7455`; no run on the observed remote tip was returned. Core Actions API returned 404; current Core remote is unconfirmed. [Exact REST snapshot](../../artifacts/processor-20261114/hosted-ci-recheck-20261123/runs.json), SHA-256 `47b2ed64061ad615d3660865d29c03529e10b41708424ee8b8596e7e2c8c1627`. Logs were not fetched; no local uncommitted state is treated as hosted evidence.

R0-01 owner dependency revalidated locally: exact Bridge HEAD `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae` tracked export contains no `Core/IR/Artifacts` contracts and `.gitignore:64` ignores `artifacts/`. Clean Companion Debug and Release each fail with 20 compiler errors on SDK `11.0.100`, including the missing IR.Artifacts namespace and contract types. [Receipt/logs](../../artifacts/processor-20261114/bridge-r0-complete-deps-probe-20261122/receipt.json), receipt SHA-256 `350bd9f3d87bee1032259407101e82698fdb140334e02939bd3d2ac80e3eb374`. This is a clean local tracked-source reproduction, not hosted RC2 acceptance. Exit condition: software compiler owner publishes authentic tracked contracts outside the ignored path and the clean RC2 Companion jobs pass with no-write evidence.

2026-11-23 targeted current-Core checks: clean local clone `714e5c939bb1817481cf4970e3e343aa92bfa23b`, SDK `11.0.100`. CW-INT-04 synthetic Roslyn Csc profile test passed 187 checks over 129 sources/129 references/two roots; CW-R3 qualified-candidate synthetic composition/refusal project exited 0. [Receipt/logs](../../artifacts/processor-20261114/core-current-csc-cwr3-20261123/receipt.json), SHA-256 `3203806b41c2e6e89ed6ae1bea7a0aa84af5382714e87cbdc80f1e84039fd3f7`. Native CIRCT, Golden attestation, P06 and RTL verification remain NotRun/NotVerified.

The latest visible Bridge workflow evidence is not green on the relevant checks: run 44896587044 on exact Bridge HEAD e0fdfde… failed the Windows Companion Debug/Release job; run 44896579817 on 66e7455… failed Core import preflight (UnprotectedMasterRef) and surfaced missing Core compiler contract types. Detailed logs required sign-in. [Recorded metadata](../../artifacts/processor-20261114/hosted-ci-recheck-20261122/runs.json). These historical runs do not validate today's local changes.

### 2026-11-22 — pinned Golden Linux Csc process observation

The fixed Golden commit was cloned cleanly to TEMP and built on Ubuntu WSL with SDK 11.0.100-rc.2.26504.105. The Windows PowerShell VMX projection-lineage verifier succeeded separately (manifest SHA-256 839dfa9ac9c43f51c751104b8886ea8575fa12476fb196b7313a391afbf35724e); only that Windows-shell target was disabled in the Linux build. Release build exited 0; five successful project Csc tasks and five OS Csc execs were observed, including the main project. The main temporary response file was opened and unlinked. Tracked clone status remained clean. Receipt: artifacts/processor-20261114/golden-linux-csc-observation-20261122/receipt.json (task events and logs beside it).

Classification: local unqualified cross-runtime observation. The response-file bytes were not retained; strace files remain in TEMP. This does not prove Windows production execution, full compile-time input closure, independent Core admission, Companion/method facts, RTL, or stateful Processor behavior. No trusted handoff is claimed.

### 2026-11-22 — pinned Golden response-file capture

A separate clean TEMP clone of Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9` was rebuilt on Ubuntu WSL with SDK `11.0.100-rc.2.26504.105` (Core HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`; Bridge HEAD `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae`; neither identifier claims these dirty working bytes are committed). The separate Windows PowerShell VMX lineage verifier succeeded, then only that Windows-shell MSBuild target was disabled in the Linux invocation. Exit 0, five successful task events, five captured response files, and clean tracked status before/after.

The main `HybridCPU_ISE.csproj` Csc task is cross-linked to Csc PID 676 by the exact response path in task interval/OS exec. Its response bytes are 124,246 bytes, SHA-256 `0c4cae5ac1aca2cdb6b6df1c7e7ab55fe98a773927760b568c563db3d0d17b74`; compiler exited 0. [Immutable task events, all five response files, main process trace, and hashes](../../../artifacts/processor-20261114/golden-linux-csc-rsp-observation-20261122/receipt.json).

This remains an unqualified Linux observation: it does not prove Windows production execution, source/reference/analyzer bytes read by Csc, generator output closure, provenance admission, or hardware equivalence. The full 1,104-source Golden task remains outside RoslynCscProfileV2's supported subset.

### 2026-11-22 — Core compiler-source inventory vs binding roots

CW-R3 now permits a profile-bound `source` row to be a compiler-required source that is not itself an approved binding root. The main selected root remains checked against the approved manifest; `owned-body` rows still require independent call-graph ownership; `unselected` remains refused. The synthetic fixture includes `src/AdditionalCompilerInput.cs` as a compiler source outside the binding roots and passes the freshly rehashed `unselected`-role refusal plus existing fail-closed cases. [Build/run receipt](../../../artifacts/processor-20261114/cwr3-additional-source-20261122-final/receipt.json), Core local HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`.

This fixes composition semantics for multi-file compiler closures only. It does not lift production scale bounds or implement analyzer/source-generator replay; V2 still refuses the Golden analyzer/generator profile and independent closure remains unadmitted.

### 2026-11-22 — Csc source bytes reconstructed from process reads

The exact main response file names 1,104 distinct `.cs` inputs. A bounded audit of the Csc process/thread tree (`PID 676`, 67 trace files) reconstructed complete `read`/`pread64` buffers for all 1,104 paths: 8,978,960 bytes total. Each reconstructed digest matches the corresponding post-build byte in the clean pinned clone. The normalized response-file source path set equals the captured manifest set (1,104/1,104); the source archive and 67-thread trace archive were independently rechecked. [Receipt, source manifest, raw traces, reconstructed source archive, and validation](../../../artifacts/processor-20261114/golden-linux-csc-source-read-observation-20261122/receipt.json).

This is still unqualified Linux evidence. It does not capture/reference-hash the 180 references, analyzers/configs, embedded inputs, or in-memory analyzer/generator outputs, and it is not a Core independent admission or trusted handoff. Windows production execution and all hardware/Processor gates remain open.

### 2026-11-22 — Generated-output replay join candidate

A Core-owned candidate join accepted the pinned preflight/inventory/generated-set/adjusted-response/replay receipt and rehashed 50 generated files (583,941 bytes) across three current roots. Build passed; 14 stale, altered, incomplete, unlinked and root/budget negative cases were refused. [Receipt](../../../artifacts/processor-20261114/csc-full-closure-candidate-20261122-current/receipt.json). Classification: `CandidateOnly`; machine-bound non-atomic current-byte checks do not prove historical execution, complete input closure, generator ownership, independent admission or trust.

### 2026-11-22 — Isolated Csc replay receipt recheck

The Core verifier accepted the existing receipt and rehashed 1,296 declared input paths, 1,299 clone paths, 191 unchanged external-input digests, PE/PDB/refout and 50 generated outputs. All eight negative cases refused. [Evidence](../../../artifacts/processor-20261114/csc-replay-receipt-verifier-20261122-current/receipt.json). It did not launch Csc and remains `CandidateOnly`; original execution, receipt provenance, analyzer side effects and trust are open.

### 2026-11-22 — Windows task observation and cross-runtime source/IL comparison

The exact pinned Golden Windows Release build succeeded with five successful MSBuild Csc task events and unchanged tracked tree. The main projected task has 1,104 sources, 180 references, 10 analyzers, 2 analyzer configs, 3 embedded inputs and no response token. Windows task source tokens were resolved against the build invocation project directory for a post-build current-file snapshot, not a Csc read-buffer capture. Windows/Linux source path sets match; 1,102 bytes match exactly, two generated `.cs` files differ only in CRLF/LF, and all normalized text matches. Same-commit Linux rebuild passed; PEReader found 30,561 matching method definitions, method keys, raw signature blobs, IL byte streams, and `MethodAttributes`/`MethodImplAttributes` flags. [Evidence](../../../artifacts/processor-20261114/golden-windows-csc-task-observation-20261122/attempt-03/receipt.json).

PE/PDB and Csc DLL hashes differ. OS process/read buffers, Csc cwd, Windows external-input bytes, full debug/source-map parity, trust and hardware verification remain unproven.

### 2026-11-22 — Windows Csc OS-process observation

The local Windows run now has an OS-process observation in addition to the prior MSBuild task projection: five `csc.exe` processes, five captured response files, five successful task events, build exit 0, pinned Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`, tracked tree unchanged. Evidence remains `ObservedLocalUnqualified`; sampled WMI can miss short-lived processes, response bytes are not read-buffer evidence, and full input closure, trusted handoff, independent Core admission and hardware/Processor verification are still open; Csc read buffers remain unobserved. See the current receipt and hashes in `CW_INT_Backlog.v1.json` → `currentExecutionEvidence.latestLocalObservation.windowsCscTaskObservation.windowsCscProcessCapture`.

### 2026-11-22 — Linux Csc non-source input read buffers

Extended the existing pinned Linux Csc thread-trace reconstruction using the exact main response (`0c4cae5a…d0d17b74`) and trace archive. The response parser identified 196 distinct non-source filesystem inputs; all 196 were observed opened in the 67-thread Csc trace tree. Full `read`/`pread64` buffers matched post-build pinned bytes for 180 inputs totaling 5,338,258 bytes: 178 references, one analyzer config, and one embedded generated source. The other 16 were incomplete: all 10 analyzers, one analyzer config, two embedded sources, two references, and SourceLink. [Receipt, detailed audit and captured bytes](../../artifacts/processor-20261114/golden-linux-csc-input-read-closure-20261122/receipt.json).

This advances but does not close compiler-input evidence. Analyzer DLLs and remaining inputs were not fully reconstructed from read buffers; mapped or truncated content is not claimed. No generator side-effect closure, Windows parity for reads, independent Core admission, trusted handoff, or hardware/Processor result is established.

Verifier `verify-closure-capture.ps1` passed 207 checks over pinned identity, response/trace hashes, all 196 current input paths, the 180 staged read captures and receipt-pinned artifact files; see `verification.json`.

### 2026-11-22 — Linux Csc analyzer mapping and read update

A fresh clean pinned Golden Linux Release build succeeded (commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`, tracked tree `243a67c8ef462c1da2d1f06df9bee2c31508cb40`, Ubuntu WSL SDK `11.0.100-rc.2.26504.105`); five Csc task events succeeded, with tracked state unchanged. The 196 paths in the retained-response/current-task crosswalk were all observed opened. Read buffers for 186 inputs / 6,802,994 bytes matched pinned post-build bytes: 180 references, three embedded inputs, two analyzer configs, SourceLink. All 10 analyzers have successful full-length offset-zero `PROT_READ` mappings, which do not establish mapped contents or page faults; analyzer read-buffer reconstruction remains zero. [Receipt and detailed capture](../../../artifacts/processor-20261114/golden-linux-csc-input-mmap-observation-20261122/receipt.json), SHA-256 `a2a995888080e1351e44fed6102d38f4d7eb06f2bdd6c819fe415c576d3200d9`; verifier passed 218 checks.

At the initial packaging stage, the current temporary response bytes were not separately captured. A follow-up reconstructed the original response from 33 `pread64` buffers in the same PID 705 trace: 124,246 bytes, SHA-256 `0c4cae5ac1aca2cdb6b6df1c7e7ab55fe98a773927760b568c563db3d0d17b74`; bytes match the successful current task's ordered expanded arguments and exact opened-path set. The verifier passed seven checks. [Current response capture](../../../artifacts/processor-20261114/golden-linux-csc-response-read-capture-20261122/receipt.json), SHA-256 `611ef88544589e016dd7a2ae00a7fcf592ff62c08a7ce7516fb122b36fe8c10a`. This remains Linux-only unqualified evidence. Analyzer/generator side effects, Windows read parity, independent admission, trusted handoff and hardware/Processor verification remain open.

### 2026-11-22 — analyzer image snapshot

Ten full analyzer DLL images totaling 8,579,080 bytes were copied from the paths recorded in the pinned Linux Csc PID 705 mmap report. The verifier pins the parent receipt and report and cross-checks each row's exact path, order, length, and SHA; it passed 10/10 ([receipt](../../../artifacts/processor-20261114/golden-linux-csc-analyzer-images-20261122/receipt.json), SHA-256 `c3b4a3527b24cd686d560a7a665e8fc08f8d4cad884b31e6efe2e68af95fe859`). mmap does not prove page faults or consumed contents. Analyzer output/side effects, trust and hardware verification remain open.


### HB-INT-02 local fixture regression update — 2026-11-22

Bridge command `python -m unittest discover -s HWIR/EvaluatedProjectGraph -p 'test_*.py' -v` passed 148 tests with 6 symlink-dependent skips, exit 0 on HEAD `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae`. Evidence: [log](../../../artifacts/processor-20261114/bridge-hbint02-regression-20261122/unittest.log), SHA-256 `4ad9b67fe605abe068becb431fc1df2de405962ee1cde54507f33a7969682ca4`; [receipt](../../../artifacts/processor-20261114/bridge-hbint02-regression-20261122/receipt.json), SHA-256 `d7c868f28cd78065af230066975d03bdfdd5f8741d0a9117f1035a8399cb24c3`. Windows attempt-05 task/process/response crosswalk is 5/5/5 with ordered argument matches, but WMI sampling and copied response bytes do not establish complete process/read observation. No Golden→Core admission or hardware proof is implied. A versioned Windows RSP-bundle adapter is the next Bridge transport slice.


### CW-INT-01 local regression update — 2026-11-22

Local command `python -m unittest discover -s tests/CircuitWeave.CWINT01.CI -p 'test_*.py' -v` passed 24 tests, skipped two symlink cases, exit 0 (Python 3.15.2; Core local HEAD `714e5c939bb1817481cf4970e3e343aa92bfa23b`). This is a contract harness result, not hosted CI or branch-protection evidence.


### Windows task/RSP candidate transport — 2026-11-22

The Windows attempt-05 bundle was independently revalidated into five unqualified command records. [`bundle receipt`](../../../artifacts/processor-20261114/windows-csc-task-rsp-bundle-20261122/receipt.json) SHA-256 `49e2a25351a8c68e25364352afd6f2cb20373ad8464c50fda492618a536700cf` pins 10 actual evidence inputs and three adapter code files. It leaves response consumption, cwd, Core admission, trust and hardware verification unestablished. The updated standard Bridge suite includes its 14 mutation tests and passed 162/162 discovered cases with 6 symlink-dependent skips; [suite receipt](../../../artifacts/processor-20261114/bridge-hbint02-adapter-discovery-20261122/receipt.json) SHA-256 `f98174ccbb5f91e3889b720492d09f7e12f8a8bdf5a751850e29253b0d11b199`. This does not import the bundle into Core.


### Exact Windows candidate staging gate — 2026-11-22

The bundle is not yet a reviewed HB-INT-02 capture accepted by `stage_core_v2.py`: that producer requires a same-invocation `workingDirectory`, evaluated Compile item completeness, exact source-map closure, project graph/root pins and generator-output directory identity. This bundle intentionally reports cwd NotRecorded and contains task/process/response crosswalk only. Do not infer cwd from the project path or launcher. Required evidence before staging: capture cwd directly for each Csc invocation, bind the corresponding evaluated project graph/Compile inventory and generated-output closure to task/PID/response pins, archive current source/reference/analyzer/config/embed bytes, then run Bridge staging and independent Core V2 verifier with external pins.


### 2026-11-22 — Windows instrumented Csc launch and full compiler-input snapshot

A new clean pinned source clone and a separate isolated execution clone both used Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`, tree `243a67c8ef462c1da2d1f06df9bee2c31508cb40`, SDK `11.0.100-rc.2.26504.105`, Release. A disposable `CscToolExe` shim recorded its launch-time working directory, exact response argument, child PID and exit; it held each response file read-only while the pinned Csc child ran and copied raw response bytes. Five task events matched five shim/child records and parsed response arguments exactly; all children exited 0. Same-build `CoreCompile` target facts reported 1,191 Compile items, exactly matching the 1,191 Csc source arguments. Of those, 1,176 source hashes match pinned Golden tracked files; 15 are MSBuild-generated `obj` inputs. An opt-in emitted-source pass captured 50 generator outputs. Tracked C# path/byte/hash inventory stayed identical across the run (3,265 files).

Bridge HB-INT-02 captured a 2,218-row, 86,594,404-byte software-input closure with root `0046f8dde1a242beb95e2c587c4f7d96e54ee20b17d2b33ae9d9415bddc271dc`, index SHA-256 `6cb4dc2e4fb15cebb8a3a629ec6521c5535423c9970ea88fe34f7fccdfda6f4e`. It contains Csc sources, generator outputs, references, analyzers, analyzer configs, embedded inputs, assets, projects and Csc binaries. The copied persistent bundle reverified against the same root/index pins. A direct Csc build on the same isolated clone produced exact equality for all 44 PE/PDB files (zero changed hashes); 1,027 recorded file-input/source/generated rows rehashed unchanged after that direct build. [Capture bundle](../../../artifacts/processor-20261114/golden-windows-csc-capture-20261122/capture-v2), [crosswalk and task/response evidence](../../../artifacts/processor-20261114/golden-windows-csc-cwd-observation-20261122/retry-11-short-gen-path/csc-execution-crosswalk.json), [direct build comparison](../../../artifacts/processor-20261114/golden-windows-csc-cwd-observation-20261122/retry-12-direct-short-gen/comparison.json).

This remains local and unqualified. The launch shim is an instrumented launch path; parity establishes output equality for these two builds, not Csc response/source/analyzer read buffers. Generated source files and input files are post-build snapshots; analyzer execution side effects are not closed. Core staging/import was not attempted because no separately approved Processor root-selector manifest was available. No owned-method graph, Companion facts, HWIR/RTL, simulation, independent Core admission, trusted receipt or Studio publication is established.


The post-slice Bridge discovery run passed: `python -m unittest discover -v`, 177 tests, 12 platform-dependent skips, exit 0, Bridge HEAD `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae`. [Receipt](../../../artifacts/processor-20261114/bridge-hbint02-discovery-windows-capture-20261122.receipt.json), log SHA-256 `0de90f4d2357d1c2c3540bf548662904ade03b90eeac7ad699fe4739cc3b096c`. This is local producer regression evidence only; hosted CI, independent Core admission and hardware qualification remain open.


**Graph provenance correction:** the pinned graph manifest uses values captured by an injected `BeforeTargets=CoreCompile` target in the observed build; this was not a separate MSBuild `ProjectGraph` evaluation. `compileFiles` contains 1,176 Golden-origin inputs. The other 15 Csc source operands are build-generated `obj` files marked separately as `msbuild-generated`; the crosswalk verifies all 1,191 target Compile items against the response-derived Csc source set. Fixture test success, same-build target evidence and instrumented OS child execution remain separate evidence classes.

### 2026-11-23 local opt-in update

The exact pinned .NET SDK `11.0.100-rc.2.26504.105` positive Bridge opt-in build passed locally against the clean Core `714e5c939bb1817481cf4970e3e343aa92bfa23b` clone: 0 errors, 1,021 warnings. Receipt: `artifacts/processor-20261114/bridge-optin-rc2-20261123/receipt.json`. This does not close clean Companion, hosted trust, Core import or hardware packages.

### Pinned Core regression evidence — 2026-11-23

With the exact RC2 SDK, local CW-INT-03/04 and CW-R3 fixture commands all returned 0 (61 assertions, 187 checks, synthetic composition). Full logs and input project hashes: `artifacts/processor-20261114/core-handoff-recheck-20261123/rc2/receipt.json`. This closes no Golden, hosted trust, RTL or stateful simulation gate.

### Golden input gap characterization — 2026-11-23

The retained Windows capture's chunks and argv digests now have a separate Core-side read-only rehash report. It confirms the active profile gap is not source/reference count capacity: the primary Csc has 1,104 source and 180 reference operands, within the current count bounds. Actual blocker is unsupported full argv/analyzer/generator/generated-source handling (plus missing owner-approved root selectors). Details and 110 analyzer/config/generated-input SHA rows are in `artifacts/processor-20261114/golden-csc-inputs-recheck-20261123/report.json`; audit receipt SHA-256 `6cad8b8f60279680a3c4d1b866df0968d93c07fc54e71d8a20bebcde9589c03a`.

### Roslyn captured-byte SourceText API subcheck — 2026-11-23

Using SDK `11.0.100-rc.2.26504.105`, direct `SourceText.From(byte[], length, UTF8, Sha256, throwIfBinaryDetected:true, canBeEmbedded:true)` preserved the indexed SHA-256 and allowed `EmbeddedText.FromSource` for all 15 actual embedded rows (7,733 bytes; zero mismatches). The API log is `CircuitWeave-main/artifacts/processor-20261114/golden-csc-inputs-recheck-20261123/sourcetext-embedded-api-probe.log`, SHA-256 `d6a536a372825c3f0aa8bb147478b30b842649502a30b4581998e75df5bee78a`. This corrects the earlier probe failure mode; it does not qualify a full replay. The next required evidence is an isolated Roslyn replay from captured byte operands with the actual generator-output ordering independently established, exact PE/PDB comparison, and no use of the Golden PDB as an ordering oracle. Integration remains INCOMPLETE.

### Bridge producer mutation suite — 2026-11-23

On dirty Bridge worktree at `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae`, `python -m unittest discover -s HWIR/EvaluatedProjectGraph -p 'test_*.py' -v` passed 177 tests with 12 platform-dependent skips (exit 0; 196.549 s). [Receipt](../../../artifacts/processor-20261114/bridge-producer-suite-20261123.receipt.json), SHA-256 `070ca3cbc4b17d9453f565a07f6ee47c6081ac4a284b0e13a93011c2fdd121eb`; [log](../../../artifacts/processor-20261114/bridge-producer-suite-20261123.log), SHA-256 `f61a2e568dcf94c807b6c533eb4a8afd6ce4bc749e4619666baa11fad05ec318`. This exercises Bridge producer/synthetic fixture refusal paths only. R1-01 task-execution attestation, owner-approved roots, trusted Core admission, hosted CI and hardware verification remain open.

### Portable default and current pinned opt-in build — 2026-11-23

With SDK `11.0.100-rc.2.26504.105`, the default `HardwareBridge.Hwir.csproj` Release build passed with zero warnings/errors; evaluated `ProjectReference` items were empty. Explicit legacy-fixture opt-in rebuilt successfully against a clean TEMP clone of current Core `65c3b961c084039f43b5dc1a9df158d99d2b5844` (zero errors, 1,021 XML documentation warnings). A deliberately wrong Core SHA was refused with `HBINT0103 WrongCoreRevision` (exit 1). [Receipt and logs](../../../artifacts/processor-20261114/bridge-build-recheck-20261123/receipt.json), receipt SHA-256 `95f33e41f39aede16e2894d2cf70ff3e83f6d619b79f6f090d79f220e7f9f98a`. This validates local build isolation and pin guard behavior only; companion compiler contracts, trusted Core admission and Processor hardware remain open.

### R0 Companion tracked-contract recheck — exact pinned SDK, 2026-11-23

A clean TEMP clone of the tracked parent repository at `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae` was checked with SDK `11.0.100-rc.2.26504.105`. `git ls-files Compilers/HybridCPU_Compiler/Core/IR/Artifacts/**` returned zero files; `git check-ignore -v` attributes `CompilerEmissionPackage.cs` to root `.gitignore:64` (`artifacts/`). `HardwareBridge.Companion.csproj` failed Debug and Release with 20 compiler errors in each configuration for missing `HybridCPU.Compiler.Core.IR.Artifacts` and associated contracts. [Proof, logs, and receipt](../../../artifacts/processor-20261114/bridge-r0-current-tracked-recheck-20261123/receipt.json), SHA-256 `2c5d3a60454a5ebfbe3847379a2b00820d5a9b7e2f088a5a9f0b39de5300a26c`. Resolution owner: Core compiler owner must publish the complete compatible artifact/sideband/descriptor/typed-slot/evidence contract set as tracked files in an allowed Core-owned location. Then rerun clean pinned Companion Debug/Release and independent handoff. This is an owner blocker; no ignored file was copied into the clone and no out-of-scope path was edited.

### Full Golden Roslyn replay differential — 2026-11-23

An isolated Core-side Roslyn API replay consumed the pinned capture rows: 1,104 source operands, 180 reference byte images and 50 generated-source snapshots. Direct byte `SourceText` construction reproduced all 1,154 PDB document paths and SHA-256 values; adding captured generator snapshots as embedded text reproduced all 53 decompressed EmbeddedSource payloads. The captured logical generator-row order does not match PDB document order. A diagnostic variant used actual Golden PDB ordering, and a second diagnostic injected VERSIONINFO `.res` extracted from the actual PE. Neither variant matched full PE/PDB hashes. With the output-derived resource the `.rsrc` section matched exactly, while `.text` still differed; method IL bodies matched, but the native PDB id/hash still differed. These two oracle-guided inputs make the runs diagnostic only. [Receipt/report/harness and logs](../../../artifacts/processor-20261114/golden-full-replay-diagnostic-v4-20261123/receipt.json), receipt SHA-256 `2ddd023fa84f47adc6b8174f70f92faa900da545c71ace8adca190d22ad79290`. Required next evidence: independently run pinned analyzers to derive and byte/order-check generator outputs, bind MSBuild-generated VERSIONINFO/native-resource bytes to the actual Csc task or postprocessor, and close the remaining full PDB serialization comparison. No profile widening or PE/PDB equivalence is claimed; integration remains INCOMPLETE.


### Current local Roslyn replay evidence — 2026-11-23

CW-INT-04's earlier diagnostics had generator and VERSIONINFO sub-witnesses, but PE/PDB still differed due to generated-source document checksum metadata. That differential is superseded by the exact replay entry immediately below. The independent admission, R0/R1, hosted trust and Processor RTL/stateful acceptance requirements remain open. Matrix status remains INCOMPLETE.

### Exact captured-input Roslyn replay — 2026-11-23

The local serialization delta is resolved: pinned Roslyn GeneratorDriver independently executed all 10 captured analyzers and emitted 50 generated sources in the same order as the Golden PDB comparison, without using PDB order as input. Reconstructing each generated `SourceText` with the primary Csc `/checksumalgorithm:SHA256` option aligned its document checksums and EmbeddedSource serialization. Together with captured source/reference/config/embedded bytes and VERSIONINFO synthesized from captured compilation metadata, Roslyn emitted PE and PDB byte-identical to the pinned Golden outputs; all 1,154 PDB document paths/order match. The replay PDB path came from captured command `cwd` and `/out`; Golden PE/PDB were read only for comparison. Analyzer DLL paths were rehashed immediately before path-based dynamic load, but the load was not atomically bound to those bytes. The capture/output came from clean TEMP clone commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`, tree `243a67c8ef462c1da2d1f06df9bee2c31508cb40`; the dirty user Golden worktree was not used. [Receipt, report, harness and log](../../../artifacts/processor-20261114/golden-generator-direct-source-checksum-replay-20261123/receipt.json), receipt SHA-256 `355e61fcac923bff1261c577b32707bb2b5826eaa09f045f32bbf60e6b596790`. This proves local deterministic replay from the retained capture only. Core composition already passes the narrow V2 profile, but V2 intentionally refuses analyzer/generator/generated-source paths; the raw Bridge Csc byte inventory was subsequently imported by Core, but the separate staged Core V2 source import/admission was not run. A bounded replay contract and qualified isolated generator execution remain required before that gate. This does not attest original Csc reads/execution, capture atomicity/completeness, analyzer-side-effect closure, trusted Core admission, hosted no-write, or hardware. CW-INT-04 remains open pending independent Core verifier integration and trusted paired admission; owner-approved roots and tracked compiler contracts remain blockers. Overall integration remains INCOMPLETE.

### SignExtendWord UInt32 full-domain comparison — 2026-11-23

The actual pinned Golden PE MethodDef `0x0600180d` (`SignExtendWord(UInt32):UInt64`, PE SHA-256 `dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0`, MVID `0c68887d-128e-4a50-add2-d38aafc99d72`) matched the sign-extension expression for all 4,294,967,296 UInt32 inputs; at `0x80000000` the zero-extension alternative differs. The prior finite native RTL receipt separately records an actual RTL mutation mismatch. The candidate RTL is the pinned `assign result={{32{word[31]}},word}` from Core HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`. [Receipt/report/harness/log](../../../artifacts/processor-20261114/integration-20261121/sign-extend-full-domain-20261123/receipt.json), SHA-256 `96356ace545662e1816b2fd72d25909ea091e7d1d302bc47a12a420408055280`. This extends Golden software-to-expression evidence only. Native RTL comparison remains finite at 196,608 vectors; source admission, Studio publication and Processor/stateful acceptance remain open.

The projection was regenerated at current Core HEAD `9d0b4b9f50ab30bba3bea5eb2d59a4509cf0f435` and returned `Admitted`; HWIR, MLIR and the 196,608-vector file match the earlier projection byte-for-byte. [Current-Core receipt](../../../artifacts/processor-20261114/integration-20261121/sign-extend-generic-current-core-20261123/receipt.json), SHA-256 `2a303689fe98b25e4657f099b3bc5c0e44b74bb2e90a663f886ad13928cc6d2f`. This does not admit the complete Bridge capture. CIRCT was not rerun (pinned executable unavailable); the existing native RTL receipt is from earlier Core HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`.

CW-INT-14 now has an immutable-byte request/result contract under
`src/CircuitWeave.RoslynSandbox`; 22 contract assertions pass on Windows and
WSL2. [Receipt](../../../artifacts/processor-20261114/roslyn-sandbox-contract-20261123/receipt.json),
SHA-256 `2e1c3c754891063881ef3cd8e91807863c9fb3920109cefe119e55de55c64849`.
It bounds role paths, file counts/bytes, aggregate frozen inputs, pins and
requested runtime limits. This is a contract-only implementation: no process
host, real generator execution, trusted receipt or source admission. EXT01
launch remains closed and CW-INT-14 remains Open.

### CW-INT-14 follow-up seam — 2026-11-23

Independent source review confirms EXT01 remains deliberately prelaunch-only:
it expands inputs to absolute workspace paths and refuses approved execution
without OS isolation. `IHardwareToolBridge` is not the sandbox boundary and
its observation has no isolation receipt. Preserve fail-closed behavior. The
next implementation slice is a distinct Core Roslyn replay contract over
staged immutable bytes and exact generator/analyzer/reference/SDK/runtime pins,
plus an OS sandbox host returning bounded generated bytes and an independently
validated isolation receipt. The detailed mandatory controls and negative
tests are recorded in
`docs/implementation/CW_INT_14_Approved_Isolation_Audit.md`. WSL2 fixture
success does not qualify Core production integration, Windows, hosted CI, or
CW-INT-14 acceptance.


### CW-INT-14 local Linux isolation mechanism — 2026-11-23

Ubuntu 26.04 WSL2 probe with bubblewrap 0.11.1 passed a Python adversarial fixture in user/PID/network/IPC/UTS/mount namespaces, UID 65534, zero effective capabilities, closed host mounts, read-only input, and declared output-only persistence. cgroup v2 CPU (20%), memory (128 MiB), and PID (12) limits were observed; a 512 MiB allocation was killed and a fork probe stopped at nine children. Evidence: `../../../artifacts/processor-20261114/cw-int14-bwrap-probe-20261123/receipt.json` (SHA-256 `e422608eef895b861fd011c6326ae6c3dc771fae6bcefbb54421abe291eaf30c`). This is mechanism-only evidence: no Core ToolBridge integration, Roslyn generator, Windows isolation, or hosted run. CW-INT-14 remains Open.


### CW-INT-14 Roslyn generator sandbox fixture — 2026-11-23

The local WSL2 isolation probe covers a Core-owned fixed-purpose Linux supervisor/host/worker and cgroup containment. A hostile generator can forge a valid worker-output frame and exit before `GeneratorDriver` completes; the current host accepts it, so its receipt is not execution evidence. The fixture also covers PID/memory/timeout/cancellation cleanup, pin drift and missing-controller refusal. Receipt and pins: `../../../artifacts/processor-20261114/roslyn-sandbox-linux-host-20261123/receipt.json`. The host is not wired into EXT01 or production Csc composition; output authenticity, unprivileged/hosted and Windows execution, Bridge package handoff, and Core source admission remain open. CW-INT-14 remains Open; overall integration remains INCOMPLETE.


### CW-INT-03 raw Csc capture import — 2026-11-23

Core now has a dedicated read-only importer for the actual HardwareBridge raw
`hybridcpu.hardwarebridge.csc-closure-index/v2` bundle; the staged Core V2
source index remains a distinct contract. The importer verified the exact
pinned Golden capture: 5 commands, 2,218 rows, 2,241 chunks, 86,594,404 bytes,
four negative refusals, and second-pass current-byte checks. Receipt:
`../../../artifacts/processor-20261114/csc-capture-core-import-20261123/receipt.json`.
Disposition is unqualified byte inventory with no root selection/admission.
This closes only raw byte re-read for the retained capture; independent root
selection, typed source admission, generator semantics, Bridge trusted handoff,
hardware/RTL and Processor verification remain open.


### 2026-11-23 — Root-selector evidence boundary

A pinned scalar candidate exists, but selector identity is PE-build-specific (Debug AddWord token `0x06001837`; separately audited Release token `0x06001834`). The full replay output is a third PE/PDB pair. No complete owner-approved Processor root set is available, so CW-INT source admission cannot be promoted from the raw byte inventory. Close only after owner selects and approves exact PE/PDB pins, complete identities, and source/contract scope; Core then independently revalidates and imports a sealed capture. Processor/global acceptance remains INCOMPLETE.

### 2026-11-24 — Raw capture to Core staged V2 transport

Core now has `HardwareBridgeRawCaptureStagerV2`, an explicit adapter between the raw `hybridcpu.hardwarebridge.csc-closure-index/v2` byte importer and the distinct `circuitweave.bridge-source-closure-index/v2` reader. It first reimports raw pins, then copies and rehashes every row/chunk into a fresh sibling workspace, emits a deterministic Core V2 index and a separate raw-path crosswalk, independently verifies the staged closure through both Core reader layers, and atomically publishes only to an absent destination. The exact capture passed ten positive/negative fixture checks on Windows and Ubuntu 26.04.1 WSL2 with identical staged index, closure and map hashes. Receipt: `../../artifacts/processor-20261114/csc-capture-core-stage-20261124/receipt.json` (SHA-256 `8d7fa612fc1ce0e88b86c152c964f1c7686719828713696295535c1dbb4f10ad`).

The output remains `CandidateOnly` / `NotAdmitted`: test roots are mechanics inputs, not owner approval, and the stage receipt itself does not establish PE/PDB identity; subsequent PEReader candidate review v2 now binds AddWord to the full-replay pair, but does not establish owner approval or complete Processor scope. It does not create the unsupported Roslyn Csc profile or run CWR3 composition; analyzers/generators/generated-source execution still needs a separate isolated profile. It also does not establish an atomic snapshot of mutable raw inputs, production Csc read/execution, trusted handoff, HWIR/RTL, simulation, or Processor equivalence. Integration remains INCOMPLETE.


### 2026-11-24 — Full-replay AddWord selector identity

A pinned metadata-only PEReader probe verifies `YAKSys_Hybrid_CPU.Core.ScalarAluOps.AddWord` as MethodDef `0x06001834` in the byte-identical full-replay PE/PDB pair (`1ed303674a94b65276ae56e57d877647d7e28400ac8c9b4d7ea6a4371d7b2859` / `164f6a911f94715ead588e843c6fcb2a6c77ebc5ae920fbedafa32fb80af718a`; MVID `ff458091-35ad-4db1-8458-a00fa367ffce`). See candidate review v2 at `../../artifacts/processor-20261114/processor-root-candidate-review-20261124/candidate-review.json` (SHA-256 `7701ac986c0f2d4613befa3d11c02667592d1fe8a9ac86f88d8bcf0dbf073b1e`) and its reproducible metadata probe. This corrects the prior note that this replay token had not been inspected.

Only this individual method identity is now bound to the exact replay output. It is still not owner-approved and does not define the complete Processor scope. The candidate root used for transport mechanics is not a source-admission receipt. Owner approval, full roots, CWR3 profile compatibility, trusted handoff, and Processor verification remain open; integration remains INCOMPLETE.


### 2026-11-24 — Raw Csc closure-profile sidecar

The raw-to-staged Core adapter now emits and independently audits `CscClosureProfileV1` alongside Core V2. The candidate sidecar binds five commands, all 2,218 file rows, 2,153 file-valued argv operands, per-command compiler/project/assets hashes, and all 50 captured generated-source rows to the raw capture and staged Core index/closure. The exact same staged index, transport map and profile hashes were produced on Windows and Ubuntu 26.04.1 WSL2. Eleven checks passed, including wrong raw pins, altered schema/chunk, argv mismatch, wrong external root and wrong profile pin. [Receipt](../../artifacts/processor-20261114/csc-capture-core-stage-20261124/receipt-profile-v2.json), SHA-256 `507902222f749b250e651cad7c01b0be7cecd0d829693768a8d067a5d9bc1da1`.

This profile records closure/path/ordinal facts only (`CandidateOnly`, `NotAdmitted`; execution and provenance `NotEstablished`). It is distinct from Roslyn re-emission profile V2, which still refuses the captured analyzer/generator/generated-source pipeline. No CWR3 source composition, owner-approved Processor source admission, trusted handoff, or hardware verification is claimed. Overall integration remains INCOMPLETE.

### Evidence correction — AddWord source join (2026-11-24)

The candidate source and Csc capture are content-equal after the explicit CRLF-to-LF conversion recorded in the receipt; raw-byte identity is not claimed. The initial mismatch receipt is historical and superseded by processor-root-source-capture-join-20261124/receipt-v2.json. Root approval, full Processor scope, and Core admission remain incomplete.


### Core generated-source order audit — 2026-11-23

The staged Core V2 contract now keeps `generator-source` rows distinct from Csc `source` operands. A separately pinned Core audit joins all 50 captured generated rows to GeneratorDriver output ordinals using full syntax-tree paths/hints, verifies captured bytes and BOM-aware SourceText hashes, and compares all 1,154 document paths in the actual pinned primary PDB; the 50 generated paths match driver order. Four fail-closed mutations (wrong PDB pin, row reorder, altered byte hash, missing row) were refused. The CWR3 synthetic fixture also confirms a generated-source row with a valid sidecar is rejected at the explicit guard before stage publication. The fixture passed 13 checks on Windows and Ubuntu 26.04.1 WSL2 with identical staged hashes. Core CLI Release build: 0 errors, 2,865 existing CS1591 warnings. [Receipt](../golden-generated-order-audit-20261123/receipt.json) (SHA-256 `bdd339ab27240b4383e1a23c078e81b899f8f09c668795516e576112315ee468`); [updated evidence matrix](integration-matrix.json) (SHA-256 `f3017c3e9c4f4abeb0b60533e1d24eb5a2744885b5e5d6b5578803b770e41023`).

This is a byte/order/PDB-path consistency audit only. It does not establish production GeneratorDriver execution, provenance, source admission, PE/PDB CWR3 composition, trusted handoff, owner-approved Processor roots, HWIR/RTL/simulation, or Processor equivalence. Integration remains INCOMPLETE.


### HB-INT-01 current portable/pin recheck — 2026-11-23

Current Bridge bytes preserve portable HWIR as source-snapshot-only with no default ProjectReference. Fresh .NET 11.0.100 Release default build passed with zero warnings/errors; `PortableDependencyBoundary.Tests.py` and `HWIR/Tests/test_parity_guard.py` passed. Empty and mismatched SDK pins refuse with `HBINT0104`; missing Core root/frontend refuses with `HBINT0101`. Positive pinned opt-in is carried by the existing current-Core build receipt: the clean Core clone is HEAD `9d0b4b9f50ab30bba3bea5eb2d59a4509cf0f435`, and the current project/pin-test bytes match the recorded Bridge input inventory. [Recheck receipt/logs](C:/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/bridge-portable-gate-20261123/receipt.json), SHA-256 `7dc52b9f4b8abd439fe46de27bf2e860b641dda62be126847b85f6e0c65c9299`.

This closes local portable/pinned build mechanics only. Hosted CI, protected branch/trusted handoff, Golden execution, CWR3 complete Processor scope, RTL/simulation, and Processor equivalence remain open.


### Supplemental PE/PDB candidate closure — 2026-11-23

A new Core V2 candidate workspace now appends the exact recorded isolated-capture PE/PDB bytes to the 2,218-row staged input package as `compiler-pe` and `compiler-pdb`, preserving the original raw capture and old immutable stage. Core independently imported and audited the resulting 2,220 rows, output-role/profile joins, 50 generated-source entries, and all 1,154 actual PDB document paths; four malformed order/pin mutations were refused. Index SHA-256 `1c12a236664a283486cfd550c2d82b254e8b69bb9897fad17df8a04faabea4b2`, closure `cdd75ea5d434649976599d85323ada86bfe99899fa6cade5fc8b46ee9581b7c1`, closure profile `3af238e6fa6c9b2ed2d975c8f92cf596d21bf2890aa59aba1b93917be8a5ec02`. [Receipt and retained pair](../../artifacts/processor-20261114/csc-output-pair-stage-20261123/receipt-v1/receipt.json), SHA-256 `368d5538245a540b08a2fed4299149d86274641bba85901c62b3e7cdec639da3`.

This closes candidate output-byte availability only. Producer execution/provenance remain unestablished, the recorded independent Roslyn replay remains `UnqualifiedReplayMismatch`, and generated-source CWR3 composition, trusted handoff, owner-approved roots and all hardware/Processor verification remain open.

### CW-INT-03 V4 witness-row cross-check — 2026-11-24

Core's V4 importer fixture recomputed both witness and index pins after each witness row mutation (role/path/hash/length/order); all five were rejected and the full fixture passed 31 assertions. Exact Windows command: `dotnet run --project tests/CircuitWeave.BridgeV4OutputImport.Tests/CircuitWeave.BridgeV4OutputImport.Tests.csproj -c Release --no-build`, SDK `11.0.100`. [Receipt/log](../../artifacts/processor-20261114/csc-v4-witness-rows-20261124/receipt.json), receipt SHA-256 `67c02dcebda3659b6b35600c77e96b18b85b95baa8dbcd7597538ab52b8fb2f4`; log SHA-256 `11fb99241a224137b01dd428d171d11154cde57cdd93ba1fe51834f56fd62ff1`.

The current-Core V4 real-pin CLI fixture imported 2,168 staged V2 inputs, 50 generated outputs and three standalone exact-RC2 replay outputs, then refused before composition or publication. Input pins and limitations are recorded in the receipt. This adds a transport linkage regression; output bytes remain candidate-only, original Csc task consumption is unestablished, Core replay/admission and hardware proof were not performed. [Current matrix](../../../artifacts/processor-20261114/integration-20261121/integration-matrix.json), SHA-256 `90944f3475e18d24e0cf112b4bf054d334df66efee909e95f3475087a4117081`. Overall integration remains INCOMPLETE.

### CW-INT-03 PE/PDB/refout identity join — 2026-11-24

The Core V4 output reader now validates PE CodeView GUID/stamp against the Portable PDB ID and compares PE/refout assembly identity; mismatch fixtures use real Roslyn outputs and both fail closed. The importer suite passed 33 checks, then the pinned current-Core V4 CLI passed 15 synthetic plus 3 real-pin checks over 2,168 sources, 50 generated rows and three replay-produced compiler outputs. It stayed CandidateOnly and refused before composition/session publication. Receipt `artifacts/processor-20261114/csc-v4-output-identity-20261124/receipt.json`, SHA-256 `eb60745baa7f801ed533112d3d55203e7ab61e3ebf80e9d623a3dc4809a7ce70`. These are artifact-identity checks, not complete PE/PDB semantic equivalence, original Csc task evidence, independent Core replay/admission or hardware verification; integration remains INCOMPLETE.
### Roslyn sandbox result trust state — 2026-11-23

The Core sandbox validation DTO now exposes `EvidenceLevel=StructuralOnly`, `Execution=NotEstablished`, and `Admission=NotAdmitted` as fixed properties. This makes the non-authoritative status explicit even when a hostile generator forges the stdout frame and the host accepts a structurally valid payload. The Windows and isolated Linux contract fixtures each passed 23 assertions. The Linux worker Release build passed with zero warnings/errors on the exact RC2 Linux SDK; the Windows worker Release build passed with zero warnings/errors under SDK 11.0.100. The root-WSL native Linux harness passed 14 isolation and fail-closed assertions against the current worker, including a generated syntax-error refusal; a forged frame remains `StructuralOnly` / `NotEstablished` / `NotAdmitted`. The worker calls `RunGeneratorsAndUpdateCompilation`, checks updated-compilation diagnostics, and verifies its generated-tree count before returning candidate bytes. Receipt `artifacts/processor-20261114/roslyn-sandbox-explicit-status-20261123/receipt.json`, SHA-256 `12b69a7aef640ef67d86a75277534bfa6bc56fa304bfa05fdc465cc1b9e286fe`. This does not authenticate GeneratorDriver completion or admit sources. The next Core-owned slice needs a strict resolved profile joined to staged V2 rows: exact ordered sources/references/analyzers, analyzer-config and additional-file bytes/paths, source encoding/checksum, and parse/compilation options. CWR3 must remain fail-closed pending independent Csc replay and trusted admission. Integration remains INCOMPLETE.

### V4 output identity importer follow-up — 2026-11-24

The importer now binds PE CodeView GUID/stamp to the Portable PDB content ID and checks PE/refout assembly identity. The focused Roslyn-emitted fixture passed 33 checks; the current-Core CLI fixture passed 15 synthetic and 3 real-pin assertions on 2,168 staged inputs, 50 generated outputs and three standalone replay outputs, then refused before composition/publication as CandidateOnly. Receipt `artifacts/processor-20261114/csc-v4-output-identity-20261124/receipt.json` (SHA-256 `eb60745baa7f801ed533112d3d55203e7ab61e3ebf80e9d623a3dc4809a7ce70`); importer/test source hashes and logs are in the receipt. This does not prove full PE/PDB semantic equality or original task output consumption; Core-owned replay/admission, trusted handoff, Linux task replay and hardware verification remain open. Matrix SHA-256 `90944f3475e18d24e0cf112b4bf054d334df66efee909e95f3475087a4117081`. Integration remains INCOMPLETE.

### 2026-11-24 — sandbox Csc assembly identity

The Linux GeneratorDriver worker no longer substitutes a fixed assembly name. Its strict compiler profile advanced to v2 with a bounded required `AssemblyName`, and the worker uses this identity for `CSharpCompilation`; the profile bytes are already hash-bound through the sandbox request. Release builds of worker and host-specific test project passed with zero warnings/errors. The portable contract fixture passed 24 assertions, including assembly-name sensitivity in the request digest. Receipt `artifacts/processor-20261114/sandbox-assembly-profile-v2-20261124/receipt.json`, SHA-256 `9052e58c86f764362cba1283f0cb77bda7bcf54bd602f66dc5bece2084f75489`. At the initial Windows-only check native execution had not yet run; the later WSL2 exercise below passed 16 synthetic checks, without establishing staged Csc mapping, independent admission, or hardware parity. Matrix SHA-256 `90944f3475e18d24e0cf112b4bf054d334df66efee909e95f3475087a4117081`. Integration remains INCOMPLETE.

### 2026-11-24 — strict profile compiler-option fields

Profile v2 now enumerates output kind, optimization level, deterministic/unsafe, documentation mode, source kind and source encoding, alongside assembly identity, language/nullable/check overflow and defines. The worker fail-closes on values outside the bounded supported profile, then constructs Roslyn parse and compilation options explicitly. Release builds passed with zero warnings/errors and portable request-contract fixture passed 24 assertions. Updated receipt SHA-256 `9052e58c86f764362cba1283f0cb77bda7bcf54bd602f66dc5bece2084f75489`. Native GeneratorDriver execution, exact Golden profile derivation, replay provenance, trusted admission and hardware comparison remain open. Matrix SHA-256 `90944f3475e18d24e0cf112b4bf054d334df66efee909e95f3475087a4117081`. Integration remains INCOMPLETE.

### 2026-11-23 — Native profile v2 worker exercise

The pinned RC2 Linux SDK/runtime and WSL2 cgroup-v2 host ran the native sandbox suite: 16 assertions passed. A synthetic hostile generator checked the actual Roslyn compilation and parse/source text settings received from strict profile v2; isolation and failure-path checks also passed. Native log SHA-256 `676360221fabb4ba47c15609804d92810c6a3c94ced698efc9d98cb91f4aeaf3`; receipt SHA-256 `9052e58c86f764362cba1283f0cb77bda7bcf54bd602f66dc5bece2084f75489`. The worker's stdout is not authenticated, so output remains StructuralOnly / NotEstablished / NotAdmitted. The synthetic profile is not derived from original Golden Csc task capture; task replay, independent admission, and RTL/Processor proof remain open. Current matrix SHA-256 `90944f3475e18d24e0cf112b4bf054d334df66efee909e95f3475087a4117081`. Integration remains INCOMPLETE.

### 2026-11-23 — Freeze selected Csc file inputs before worker composition

The new Core resolver accepts an explicit primary command id and only returns CandidateOnly frozen buffers after V2/profile re-audit, row-role join and workspace reread/hash. On the current staged Windows candidate the primary command had 1,323 argv tokens, 1,299 file-valued rows (1,104 source files, including two zero-byte sources, 180 references, 10 analyzers, plus other supported file inputs), and 50 separately retained generated witnesses. The run passed 5 resolver-specific synthetic checks, 15 V4 CLI synthetic checks, and 5 real-pin assertions, including refusal of stale profile pins and mutated source bytes; receipt SHA-256 `f0748e7ff7b6fbc0c9824ea2db2abac20033266004b3d6f519328c9c25a4c7cc`, log SHA-256 `a58b28f7412d799a3389a3077970034ca30a58a023dabfd704f2abea0f2bc9e5`. This package step covers input-byte freezing only. Analyzer-config evaluation, full option transfer, actual GeneratorDriver/Csc execution, output equivalence and provenance/admission remain open. Current matrix SHA-256 `11abab7787826e4e05e0d1681e6bf7ad0d885c9b0125468b2cc622d2a7b9aed3`.

### 2026-11-23 — Zero-byte source continuity

The Core sandbox request now accepts a zero-byte frozen source under the empty-content SHA-256 and the Linux worker pinned-read helper no longer rejects length zero. Compiler profiles remain nonempty. RC2 worker build passed (0 warnings/errors), portable contract tests passed 25 assertions, and the native WSL2 sandbox suite passed 17 assertions including an empty source. Receipt SHA-256 `fc30939741e7e95da1d95ef2b96ef68fec300c2af6392f9abd4e90b53b3f37d7`, native log SHA-256 `73dac501677e25d7dfbad616381fddc984ea5a7706d4c5f963f460246c9a07d7`. Analyzer-config transfer remains open; worker output stays StructuralOnly / NotEstablished / NotAdmitted. Matrix SHA-256 `11abab7787826e4e05e0d1681e6bf7ad0d885c9b0125468b2cc622d2a7b9aed3`; integration remains INCOMPLETE.

### 2026-11-23 — Analyzer-config and virtual-path sandbox handoff

The Core request, worker manifest, and worker output now use v2 schemas. Frozen analyzer-config bytes and virtual paths participate in request SHA-256; source and AdditionalText objects also keep their original virtual paths. A native hostile generator observed build_property.FeatureFlag=enabled and the original source/additional paths. The worker's strict parser accepts only global-only configs and refuses section syntax, malformed assignments, non-global files, and ambiguous duplicate keys; it does not claim general EditorConfig matching. RC2 Linux Release build passed with zero warnings/errors, portable contract tests passed 27 assertions, and native WSL2/cgroup-v2 tests passed 19 assertions. Receipt `artifacts/processor-20261114/roslyn-analyzer-config-v2-20261123/receipt.json, SHA-256 e0e11cc3ddecac61ce74b2352eb477bad18bf0f2f6a9e66541f918f6f06d5c6d; native log SHA-256 8120ca4a933566b2d037ae9c86c5744cf09f08415d1c2f75f9412583c5f20f8f; build log SHA-256 fe92afb76911f29c769b87f3e0d84ed16b76f209c37df36e683ac2c8cbcca8a5. A Windows SDK contract attempt was blocked by absent local package Microsoft.CodeAnalysis.Analyzers 5.9.0; Linux RC2 contract run passed. Candidate resolver output still is not assembled into the sandbox request, complete Csc profile mapping is open, and no Golden task execution/provenance, independent output admission, RTL/Processor, or Studio qualification is established. Current matrix SHA-256 772ae35afdc1c49bc4008ba44bc5c7da034551d1b04a7ddeb9334976b765a885; integration remains INCOMPLETE.

### 2026-11-23 — Resolver rows into a v2 sandbox request

Added CscCandidateSandboxRequestFactoryV1 to map supported audited resolver rows into the frozen sandbox request by category, preserving per-category argv order, byte pins, and original virtual paths; generated-output witnesses remain separate. The synthetic V4 fixture passed two mapper assertions, including analyzer-config transfer and explicit refusal when an embedded token is present. The same fixture re-resolved the staged primary command (1,299 file-valued rows) but the factory correctly refuses its unsupported embedded role. The caller still supplies the compiler profile; no derivation or match to complete Csc argv is claimed. Receipt `artifacts/processor-20261114/csc-candidate-sandbox-map-20261123/receipt.json, SHA-256 9f65490f0789c1c4fa63c8c2430b3221459a84f7d4d17507f0755c050afd9135; RC2 regression log SHA-256 63ea9b0a87e3d93904108925b17f4745f4efe940719c7467a3ed1083987ed936. Next: model/embed all Csc inputs needed for replay and derive a complete strict option profile, then execute independently and compare against captured outputs. Current matrix SHA-256 772ae35afdc1c49bc4008ba44bc5c7da034551d1b04a7ddeb9334976b765a885; integration remains INCOMPLETE.

### Compiler profile v2 field completion — 2026-11-24

The v2 profile now explicitly carries `OutputKind`, `OptimizationLevel`, `Deterministic`, `AllowUnsafe`, `DocumentationMode`, `SourceKind`, and `SourceEncoding` in addition to assembly/language/nullable/overflow/defines. The Linux worker validates the supported values and applies corresponding Roslyn parse and compilation options. Worker and native-test-project Release builds again passed with zero warnings/errors; portable contract fixture remains 24 checks. Updated receipt SHA-256 `9052e58c86f764362cba1283f0cb77bda7bcf54bd602f66dc5bece2084f75489`; exact source and log hashes are in the receipt. Native synthetic GeneratorDriver execution is now recorded below; mapping from staged Csc closure remains unproven. Updated matrix SHA-256 `90944f3475e18d24e0cf112b4bf054d334df66efee909e95f3475087a4117081`. Integration remains INCOMPLETE.

### Native profile v2 execution — 2026-11-23

The pinned Linux SDK/runtime was used in WSL2 with current Core worker sources copied into an isolated Linux temp project and rehashed. The 16-assertion native fixture passed; its hostile generator verified the actual `GeneratorExecutionContext.Compilation` assembly name, output kind, Release optimization, determinism, unsafe/check-overflow/nullable settings, parse language/docs/source kind, UTF-8 encoding and SHA-256 source checksum. It also exercised the cgroup/mount/network/process controls, deterministic repeat, forged-frame caveat, compile-error refusal, resource limits, timeout/cancellation, bad pins and missing-controller refusal. Native log `artifacts/processor-20261114/sandbox-assembly-profile-v2-20261124/linux-native-profile-v2-options.log`, SHA-256 `676360221fabb4ba47c15609804d92810c6a3c94ced698efc9d98cb91f4aeaf3`; receipt SHA-256 `9052e58c86f764362cba1283f0cb77bda7bcf54bd602f66dc5bece2084f75489`. This proves native execution of the synthetic bounded profile only. The hostile worker can still forge its stdout frame; evidence remains StructuralOnly / NotEstablished / NotAdmitted. No mapping from original Golden Csc, original task consumption, independent replay/admission, or hardware parity is claimed. Matrix SHA-256 `90944f3475e18d24e0cf112b4bf054d334df66efee909e95f3475087a4117081`. Integration remains INCOMPLETE.

### 2026-11-23 — Analyzer-config and virtual-path sandbox handoff

The Core request, worker manifest, and worker output now use v2 schemas. Frozen analyzer-config bytes and virtual paths participate in request SHA-256; source and AdditionalText objects also keep their original virtual paths. A native hostile generator observed build_property.FeatureFlag=enabled and the original source/additional paths. The worker's strict parser accepts only global-only configs and refuses section syntax, malformed assignments, non-global files, and ambiguous duplicate keys; it does not claim general EditorConfig matching. RC2 Linux Release build passed with zero warnings/errors, portable contract tests passed 27 assertions, and native WSL2/cgroup-v2 tests passed 19 assertions. Receipt `artifacts/processor-20261114/roslyn-analyzer-config-v2-20261123/receipt.json, SHA-256 e0e11cc3ddecac61ce74b2352eb477bad18bf0f2f6a9e66541f918f6f06d5c6d; native log SHA-256 8120ca4a933566b2d037ae9c86c5744cf09f08415d1c2f75f9412583c5f20f8f; build log SHA-256 fe92afb76911f29c769b87f3e0d84ed16b76f209c37df36e683ac2c8cbcca8a5. A Windows SDK contract attempt was blocked by absent local package Microsoft.CodeAnalysis.Analyzers 5.9.0; Linux RC2 contract run passed. Candidate resolver output still is not assembled into the sandbox request, complete Csc profile mapping is open, and no Golden task execution/provenance, independent output admission, RTL/Processor, or Studio qualification is established. Current matrix SHA-256 772ae35afdc1c49bc4008ba44bc5c7da034551d1b04a7ddeb9334976b765a885; integration remains INCOMPLETE.

### 2026-11-23 — Resolver rows into a v2 sandbox request

Added CscCandidateSandboxRequestFactoryV1 to map supported audited resolver rows into the frozen sandbox request by category, preserving per-category argv order, byte pins, and original virtual paths; generated-output witnesses remain separate. The synthetic V4 fixture passed two mapper assertions, including analyzer-config transfer and explicit refusal when an embedded token is present. The same fixture re-resolved the staged primary command (1,299 file-valued rows) but the factory correctly refuses its unsupported embedded role. The caller still supplies the compiler profile; no derivation or match to complete Csc argv is claimed. Receipt `artifacts/processor-20261114/csc-candidate-sandbox-map-20261123/receipt.json, SHA-256 9f65490f0789c1c4fa63c8c2430b3221459a84f7d4d17507f0755c050afd9135; RC2 regression log SHA-256 63ea9b0a87e3d93904108925b17f4745f4efe940719c7467a3ed1083987ed936. Next: model/embed all Csc inputs needed for replay and derive a complete strict option profile, then execute independently and compare against captured outputs. Current matrix SHA-256 772ae35afdc1c49bc4008ba44bc5c7da034551d1b04a7ddeb9334976b765a885; integration remains INCOMPLETE.
### 2026-11-24 — package evidence update

Core's v3 mapped staged Roslyn request is now exercised in the isolated worker, but full replay exits 137 while initializing the tenth analyzer (`System.Text.RegularExpressions.Generator.dll`); no generated output is accepted. Follow-up 30 contract and 21 native Linux fixture checks passed with fail-closed/structural-only semantics. Keep the replay, independent verification/admission, trusted handoff, hardware, stateful Processor and Studio stages open. See the 2026-11-24 replay follow-up and integration matrix; integration remains INCOMPLETE.

**Correction, 2026-11-24:** WSL kernel journal correlates full replay exit 137 with a 262,144 kB effective cgroup OOM ceiling, not an established analyzer exception. The request's 4 GiB memory.max does not override the hidden WSL/distro ancestor. The subsequent one-analyzer/full-source diagnostic also exited 137 without a correlating kernel OOM record. Resolve the host resource ceiling or demonstrate materially lower measured memory before another full run. No output is admitted; downstream trust, independent replay, hardware, Processor and Studio packages remain open.

### 2026-11-24 — AddWord current-Core candidate update

Core working bytes at HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75` rebuilt pinned Golden AddWord into current HWIR and native RTL. HWIR and Icarus matched all 8,292 frozen outputs from Golden PE MethodDef `0x06001837`; zero-extension mutation was rejected at vector 4. Current RTL bytes match the historical candidate. Keep CandidateOnly/NotAdmitted: the original receipt records finite vector evidence only; the separate 2026-11-24 bounded source-model SAT proof is linked below. Neither artifact supplies trusted source admission, hosted qualification, P06 attestation, or stateful Processor evidence. Receipt: `artifacts/processor-20261114/addword-current-core-20261124/receipt.json`. Overall integration remains INCOMPLETE.

#### 2026-11-24 — P02/P06 AddWord composition wiring audit

Qualified CWR3 verifies P02 source/closure and live pins, then invokes the candidate-only composition. That composition does not wire P06 material/oracle/simulator/formal/attestation authorities; PinnedAddWordOracleProvenanceGate correctly returns null without an independent source verifier. See CW-INT-10 addendum and audit receipt. Closure requires a session-bound provider for actual emitted RTL and exact Golden PE/PDB/closure bytes plus independently qualified P06 authorities; until then P06 remains Blocked and integration INCOMPLETE.


### 2026-11-24 — AddWord source-model formal comparison

Yosys 0.52 SAT proved the current-Core CIRCT AddWord RTL equivalent to a separately authored direct bit-vector translation of the pinned Golden `ScalarAluOps.AddWord` (raw Git blob `c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc`, source SHA-256 `f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe`, actual Golden PE MethodDef `0x06001837`). All 128 two-state input bits were unconstrained; no mismatch model exists. A zero-extension mutation produced a SAT counterexample at `op1=op2=0x0000000040000000`, where the source model sign-extends `0x80000000` and the mutant does not. Receipt: `artifacts/processor-20261114/addword-current-core-20261124/formal-source-model/formal-receipt.json`, SHA-256 `119df27f30b686fdfc219d06ba982905513b8e56152c8968de8e600b48010636`.

This is a bounded combinational source-model proof, not a qualified independent C#-to-RTL translation or P06 authority. AddWord remains CandidateOnly/NotAdmitted; no trusted handoff or Processor/stateful claim. Integration remains INCOMPLETE.

### 2026-11-24 — SubWord current-Core native/formal recheck

Current dirty Core HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75` rebuilt SubWord from raw Golden blob `c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc` and executed actual pinned Golden PE `dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0`, MethodDef `0x06001835`, MVID `0c68887d-128e-4a50-add2-d38aafc99d72`. The 8,292 freshly generated ordered PE outputs matched the archived vector records; current Core HWIR and CIRCT/Icarus RTL matched all vectors. Yosys SAT proved the RTL equivalent to a direct pinned-source subtraction/sign-extension bit-vector model for all 128 two-state input bits. The zero-extension mutant failed native vector 1 and produced a formal counterexample. Receipt: `artifacts/processor-20261114/subword-current-core-20261124/receipt.json`, SHA-256 `3832ee093fdc852af96e6c05a9b865aca8dc28bd3942d5b1dd4046ec28fa654a`.

CandidateOnly/NotAdmitted: current dirty Core, hand-authored source model, and bounded scalar scope; no P06 authority, trusted handoff, stateful Processor claim, or Studio qualification. Integration remains INCOMPLETE.

### 2026-11-24 — MultiplyWord current-Core native/formal recheck

The current dirty Core harness build compiled MultiplyWord from the pinned raw Golden blob. It executed Golden PE MethodDef `0x06001836` from PE SHA-256 `dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0` (MVID `0c68887d-128e-4a50-add2-d38aafc99d72`). Fresh output rows matched all 8,292 archived ordered Golden vectors; Core HWIR and CIRCT/Icarus RTL each matched those outputs. Yosys SAT proved current RTL against a direct modulo-32 multiplication and sign-extension model of the pinned method for all 128 two-state input bits; a zero-extension mutation failed native vector 14. The bounded Core harness uses a custom wrap multiply evaluator because the stock evaluator still rejects `mul` (HWV0502). Receipt: `artifacts/processor-20261114/multiplyword-current-core-20261124/receipt.json`, SHA-256 `015b9fe93d14bddbaf34b18c678c97199051b1192d8f61ba8a2c801d01c4032c`.

CandidateOnly/NotAdmitted: no independent C#-to-RTL authority, P06 attestation, trusted handoff, owner approval, stateful Processor claim, or Studio qualification. Integration remains INCOMPLETE.

### 2026-11-24 — Integration matrix receipt-link audit

Audited every `receipt` and `formalReceipt` path in `artifacts/processor-20261114/integration-20261121/integration-matrix.json`. Twenty stale relative paths pointed outside the `processor-20261114` artifact subtree; each was corrected only after confirming the target file exists. Two additional stale receipt SHA fields were updated to the current bytes after hashing the referenced file. Re-resolution now reports zero missing receipt targets and zero receipt-hash mismatches; JSON parse passes. Current matrix SHA-256: `723AD7E0BCF54CA6AFD88EF0C56E828CFB6C4D5490ABAF748816C8DCADF593E6`. The backlog records this as `currentExecutionEvidence.currentMatrixSha256`; historical package receipt hashes remain unchanged. This bookkeeping repair does not upgrade any evidence or integration status.

### 2026-11-24 — AddWordImmediate bounded candidate slice

Pinned Golden commit 6946ccab9d888f7dae0a4d8e18480f436138acd9, MethodDef `0x06001833` (MVID `0c68887d-128e-4a50-add2-d38aafc99d72), source SHA-256 `f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe, PE SHA-256 `dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0`, and PDB SHA-256 `3a5aaa1fdbf18032199d0fea4f26cdc0b64afb0a5a475e7115c2556b249de578` are recorded for the current AddWordImmediate candidate. Core-only Release build passed (0 errors; 1,417 warnings); the harness matched 8,292 actual Golden PE outputs, native RTL matched the same 8,292 with zero mismatches, and a zero-extension mutant failed at vector 4. Yosys result is a candidate-only bounded SAT against a hand-authored direct source model, not a P06 attestation. Binding remains Proposed/NotAdmitted; trusted handoff, independent P06 and stateful Processor evidence remain open. Receipt: `artifacts/processor-20261114/addword-immediate-golden-oracle-20261124/receipt.json`, SHA-256 08d1b7c690503037ebcf2760d039ca115ab67e3b5462304b96f5c9296f834222. Updated integration matrix SHA-256: 772ae35afdc1c49bc4008ba44bc5c7da034551d1b04a7ddeb9334976b765a885. Integration remains INCOMPLETE.



### 2026-11-24 — ShiftLeftWordImmediate bounded candidate slice

Pinned Golden commit 6946ccab9d888f7dae0a4d8e18480f436138acd9, MethodDef `0x0600183c` MVID `0c68887d-128e-4a50-add2-d38aafc99d72` source SHA-256 `f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe, PE SHA-256 `dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0`, and PDB SHA-256 `3a5aaa1fdbf18032199d0fea4f26cdc0b64afb0a5a475e7115c2556b249de578` identify the inputs. Core source projection, typed HWIR and native RTL matched all 8,362 actual Golden PE vectors. RTL mutations removing sign extension and using mask `0x3f` were rejected at vectors 23 and 24. Yosys 0.52 SAT passed against a hand-authored direct bit-vector model; this is candidate-only and is not a P06 attestation. The proposed binding remains NotAdmitted. Receipt: `artifacts/processor-20261114/shiftleft-word-immediate-golden-20261124/receipt.json, SHA-256 96873d35c9b9576ee353cacb0b483061c8ea7740cf38949b95997b1d17fcd027. Updated integration matrix SHA-256: 772ae35afdc1c49bc4008ba44bc5c7da034551d1b04a7ddeb9334976b765a885. No trusted handoff, independent P06 authority, stateful Processor proof, or Studio load verification is established. Integration remains INCOMPLETE.







### 2026-11-24 — Matrix path and binding-contract recheck

A recursive audit found 7 stale receipt paths that escaped the processor-20261114 artifact root; corrected them after confirming each target exists. All 81 receipt/formalReceipt JSON targets now resolve and every present receipt digest matches. The current matrix SHA-256 is a8694463bfb851c5b45198d655800affe1b180fe6ccfb8942e8db41976675296. The ShiftLeftWordImmediate compiler now rejects a binding whose declared signedness differs from the mixed contract; the negative mutation returns HWG0602. Updated bounded-slice receipt SHA-256: 96873d35c9b9576ee353cacb0b483061c8ea7740cf38949b95997b1d17fcd027. These bookkeeping and refusal checks do not advance admission, P06, or Processor integration; overall status remains INCOMPLETE.


### 2026-11-24 — ShiftRightLogicalWordImmediate bounded candidate slice

Pinned Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`, MethodDef `0x0600183d`, MVID `0c68887d-128e-4a50-add2-d38aafc99d72`, source SHA-256 `f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe`, PE SHA-256 `dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0`, and PDB SHA-256 `3a5aaa1fdbf18032199d0fea4f26cdc0b64afb0a5a475e7115c2556b249de578` identify the pinned inputs. Core source projection/HWIR and native CIRCT RTL matched all 8,362 actual Golden PE vectors. Arithmetic-shift, mask-0x3f, and zero-extension RTL mutants were rejected at vectors 69, 24, and 68. Yosys 0.52 SAT passed against a hand-authored direct model; this is candidate-only, not a P06 attestation. The compiler now checks the proposed mixed signedness contract; the binding remains NotAdmitted. Receipt: `artifacts/processor-20261114/shiftright-logical-word-immediate-20261124/receipt.json`, SHA-256 `bbf9cfeb581f1c769c1324dfc79bc4a6f6ce7100f5b7389864ec0da5d1cc9cd6`. The integration matrix now resolves all 82 receipt/formalReceipt JSON links with zero digest mismatches; its SHA-256 is `a8694463bfb851c5b45198d655800affe1b180fe6ccfb8942e8db41976675296`. Integration remains INCOMPLETE; trusted handoff, independent P06 and stateful Processor evidence remain open.



### 2026-11-24 SRAIW candidate slice

`ShiftRightArithmeticWordImmediate` (pinned Golden MethodDef `0x0600183e`) теперь имеет ограниченный Core source→HWIR→firtool RTL candidate: 8,362 фактических Golden PE outputs совпали в Core evaluator и Icarus на generated RTL; generated RTL прошёл candidate-only Yosys SAT; три RTL semantic mutations и binding Revision mutation отказаны. Receipt `artifacts/processor-20261114/shiftright-arithmetic-word-immediate-20261124/receipt.json` SHA-256 `480bb8593ad297712e3648035317ee5cfb1d4fec805d932fc58ac24147549209`. Admission/P06/trusted handoff/full Processor acceptance остаются открытыми.

### 2026-11-24 SRAW bounded candidate

`ShiftRightArithmeticWord(ulong, ulong)` имеет candidate source→typed HWIR→CIRCT RTL. Golden PE MethodDef `0x06001840` и source/PE/PDB pins зафиксированы в receipt; PE MethodDef также проверяется Core harness. 8 372 actual PE vectors совпали в Core и на generated RTL, три semantic mutations отказаны, generated module прошёл bounded Yosys SAT. Owner admission, trusted handoff, P06 и stateful Processor acceptance остаются открытыми. Receipt: `artifacts/processor-20261114/shiftright-arithmetic-word-20261124-sraw/receipt.json`, SHA-256 `313665d74717b00c783f1d472a95e5f5b4fa11ba1160ccd9db280473738d944a`.

### 2026-11-24 SRLW bounded candidate

`ShiftRightLogicalWord(ulong, ulong)` теперь имеет отдельный bounded source→HWIR→RTL candidate. Golden PE MethodDef `0x0600183f`, exact PE/PDB/source pins, vector oracle, native simulation и generated-module SAT находятся в receipt `artifacts/processor-20261114/shiftright-logical-word-20261124-srlw/receipt.json` (SHA-256 `dfc7aad6dd972ec59a32a50cd6fb408eb7ffc8c6996bda4a8b3546c25a6a5d83`). Независимый review подтвердил unsigned shift followed by source-owned sign extension. Полное admission/trust/P06/stateful acceptance остаётся открытым.

### 2026-11-24 SLLW bounded candidate

`ShiftLeftWord(ulong, ulong)` is the final register word-shift sibling in the candidate ladder: pinned source/PE/PDB, source-owned `SignExtendWord`, typed HWIR, native RTL simulation, generated-RTL SAT, and three rejected semantic mutations are recorded in `artifacts/processor-20261114/shiftleft-word-20261124-sllw/receipt.json` (SHA-256 `2c6eb306026f473ac95f9c688e430be1e06ad0142032cd76ec10b2a5168597d3`). All seven word-shift/ADDIW projects passed after the shared mode extension. Binding admission, independent P06, trusted handoff and stateful Processor proof remain open.

### 2026-11-24 HardwareBridge portable build check

Уточнено по текущему Bridge worktree: portable `HardwareBridge.Hwir` default проходит без Core `ProjectReference`; legacy fixtures остаются explicit opt-in; missing SDK pin отказывается fail-closed (`HBINT0104`). Static mutation tests: 8/8 PASS. Dynamic dirty-Core pin gate now verified: with Git/.NET on the cmd.exe child PATH, MSBuild refuses `HBINT0103 DirtyCoreCheckout`; initial attempt without that PATH exited 9009. Evidence в `artifacts/processor-20261114/bridge-portable-boundary-20261124/receipt.json`.

Provenance recheck: raw source copy hash yields expected Git blob SHA-1 `c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc`, but the current dirty Golden clone does not contain pinned commit object `6946ccab9d888f7dae0a4d8e18480f436138acd9` (git object queries exit 128). The captured source blob identity is confirmed; current-clone commit-to-blob membership remains inherited from archived evidence and was not freshly proven here. The live remote was unavailable through the timed GitHub requests.


### 2026-11-24 regression evidence

Current-Core Release build and seven word operation candidate harnesses passed after NuGet restore; exact inputs, vector counts, log hashes and scope limits are in `artifacts/processor-20261114/current-word-regression-20261124/receipt.json` (SHA-256 `ed8851958c59205b42a7192908f1dfb7a83aac738de8b92ec049b0223d5d5aa3`). The integration matrix is `artifacts/processor-20261114/integration-20261121/integration-matrix.json` (SHA-256 `27bea854e62ad48323e29c8669a6bcfd5e80b3a79455dd66ac8a5ea0b70d6cb3`). Candidate-only; CW-INT admission, trusted handoff, independent P06 and stateful Processor criteria remain open.


### 2026-11-24 — Bridge Csc output supplement contract tests

Initial test-only checkpoint (superseded by the archived-output capture below): the additive Bridge output-byte supplement passed 9 synthetic tests. The current receipt, SHA-256 `40433828ab571f70cef37b76aca05c3d08b74d1d45d5a4331619a32628d325cb`, now records 11 synthetic tests plus capture of three archived standalone replay outputs and their independent Core V4 Candidate import. It does not establish original production Csc task execution/consumption or trusted provenance/admission. Current matrix SHA-256 `27bea854e62ad48323e29c8669a6bcfd5e80b3a79455dd66ac8a5ea0b70d6cb3`; integration remains INCOMPLETE.

### 2026-11-24 — independent P06 path audit

Read-only re-audit confirms the candidate research path returns immediately after RTL emission and does not enter the P06 ladder. P06 requires a pre-existing Verified binding/current lock and production code has no independently qualified P02/P06 authorities or session-bound capture wiring. No source-code shortcut is safe. Closure requires a trusted protected-branch paired Bridge/Core receipt; completed Csc/generator/analyzer capture and replay; owner-issued signed P02 admission; independent P06 Golden/native/formal/equivalence attestations; CW-INT-09/11 content-addressed proof linkage; and Processor-owned timing/lifecycle contracts. Integration remains INCOMPLETE.


### 2026-11-24 output-source binding audit follow-up

An independent audit prompted a negative test: an unrelated hash-pinned file at a different path must not impersonate a primary Csc output. The Bridge now resolves each `sourcePath` against the primary command `workingDirectory` and requires both the argv-derived logical location and normalized absolute path to match; the mutation is rejected. Rechecking the actual archived manifest showed its source paths do match the primary command `workingDirectory` (the project `nodeId` uses a different launch-probe path), so the real archived output snapshot succeeds. The current receipt SHA-256 is `40433828ab571f70cef37b76aca05c3d08b74d1d45d5a4331619a32628d325cb`; Core V4 imported all three output roles as Candidate. The archived bytes originate from standalone exact-RC2 response replay; original production task execution/consumption and trusted provenance/admission remain unestablished. Current matrix SHA-256 `27bea854e62ad48323e29c8669a6bcfd5e80b3a79455dd66ac8a5ea0b70d6cb3`.


### 2026-11-24 archived Csc output bytes → current Core V4 candidate import

The strict Bridge output capture consumed the archived primary V2 index/root and the pinned `primary-output-manifest.json`, copied three existing replay-output files (PE/PDB/refout; 9,131,180 bytes), verified their hashes, and emitted V4 index `a067d2b7a5616f364720771b71aeceff964930162938082ec340c2e088019ed6` / closure `dee3490f7d5328a892e30e21ea27311e4f7db772b8726de29da3ac4a04df921f`. Current dirty Core `BridgeSegmentIndexImporterV4` independently imported them with `CWINT03_V4_OUTPUTS_UNQUALIFIED`, three expected roles, and execution/provenance/task witness `NotEstablished`, admission `NotAdmitted`. Full provenance and command are in [receipt](../../artifacts/processor-20261114/bridge-csc-output-v1-20261124/receipt.json), SHA-256 `40433828ab571f70cef37b76aca05c3d08b74d1d45d5a4331619a32628d325cb`; matrix SHA-256 `27bea854e62ad48323e29c8669a6bcfd5e80b3a79455dd66ac8a5ea0b70d6cb3`.

Important scope: the files are archived outputs of a standalone exact-RC2 response replay whose hashes match the recorded direct-build comparison. This does not prove the original production Csc task wrote or consumed them, nor trusted provenance/admission. The original execution custody, secured handoff and P06 remain open; integration is INCOMPLETE.

### Exact-host Windows Csc replay recheck (2026-11-24)

The current pinned harness now runs under Windows PowerShell 5.1 and explicitly selects the captured RC2 runtime (`DOTNET_ROOT` pinned; roll-forward disabled). It exited 0, preserved 1,352 input hashes, and reproduced PE/PDB/refout hashes from the pinned direct-build manifest. Receipt SHA-256 `a5f1f28940a35f1f495ae21ad1827b60a1b164b91dfc3ef18a853f855eb6b414`; script SHA-256 `432ddca4819f266e13df2e787b9af03f7a63f6d71d93b97ca5cf9b37aea3dd38`. This establishes standalone response replay only, not original task output consumption, Core-owned re-emission, trust, or admission.

The V4-to-CWR3 audit found that real V4 compiler-output rows are separate from the V2 base input index, while CWR3 requires PE/PDB in that base and a strict Roslyn Csc profile that can bind generated and embedded inputs. The existing `AuditV4TransportAndRefuse` remains fail-closed; do not remove it or merge roles without implementing and independently re-emitting a complete profile. Matrix SHA-256: `9ec79638b71b2f6d2edc2c3f050822474c4da3cd3ad9c14a978749baa80b8361`. Integration remains INCOMPLETE.

### DivideWord oracle preparation (2026-11-24)

A separate oracle runner invoked the pinned Golden PE method `DivideWord`, verified the expected source/PE SHA-256, MVID, signature, and MethodDef `0x06001837`, and emitted 8,501 actual PE results. Receipt `artifacts/processor-20261114/divideword-pe-oracle-20261124/receipt.json` (SHA-256 `c367781ac15aca2b6643931d696790d5e48e016a4f865c5944253e53c284c88d`); vectors SHA-256 `7bebaa6fd19257a1f72610eae3a3173e4a45c467e7ef157209edae4cb64480c5`.

At this oracle-only checkpoint, no HWIR/RTL slice was claimed yet. This state is superseded by the exact-width candidate section immediately below. Preserve Golden's exact semantics: truncate both operands to signed 32-bit, return all ones on zero divisor, special-case `int.MinValue / -1`, then sign-extend the quotient. Next close the end-to-end exact-width division opcode and independently compare against this oracle. Historical matrix SHA-256 at this oracle-only checkpoint: `03bfc70be1541c975eceb23c46a86f391aef2c833fd6c85f0d0d73008a451c43`. Integration remains INCOMPLETE.

### DivideWord exact-width candidate (2026-11-24)

Added the Core `CompileDivideWord` projection and a dedicated actual-PE comparison fixture. `divw32_trunc0` is total and narrowly typed: u32 bit-pattern inputs/output, signed 32-bit quotient, truncation toward zero, divisor-zero all ones, and `INT_MIN / -1` wrap. All 8,501 pinned PE vectors matched both the Core scalar evaluator and generated `scalar_divw` RTL in Icarus. CIRCT output is independently SAT-compared against a direct hand-authored source model with Yosys; the proof returned no counterexample. A zero-divisor mutant was rejected at the first vector. The formal result is source-model candidate evidence, not P06 or an independent compiler result. Receipt SHA-256 `c367781ac15aca2b6643931d696790d5e48e016a4f865c5944253e53c284c88d`. Full Release solution build passed with zero warnings/errors. Matrix SHA-256 `0d2cfd4b79ae9f99208fc1c2abf8170289c6fe194ba3d94db63b556166448f6d`.

No binding admission, trusted handoff, stateful Processor evidence, or Studio qualification is established. Integration remains INCOMPLETE.

### 2026-11-24 AddWord compatibility pin recheck

After supplying the required explicit Core properties, the Bridge opt-in fixture exposed missing direct compile references to the Core `Bindings` and `Contracts` projects. The HWIR project now declares these conditional references beside its existing pinned Frontend/HWIR references; portable default remains opt-out. With Git available to MSBuild `Exec` via a temporary command shim, `dotnet restore`/`dotnet build` of `HardwareBridge.Hwir.csproj` passed against a clean detached Core `23c01bf5baeb1377a1317e2523a25f96713a1c75` at SDK `11.0.100` (0 warnings/errors). The full `CircuitWeave.Golden.AddWord.Smoke` restore/build/run then passed: HardwareBridge → Golden AddWord Roslyn closure/effects → validated HWIR, 8,292 C# oracle vectors each for AddWord, SubWord and MultiplyWord. Evidence is recorded in `artifacts/processor-20261114/divideword-pe-oracle-20261124/receipt.json`, SHA-256 `c367781ac15aca2b6643931d696790d5e48e016a4f865c5944253e53c284c88d`; matrix SHA-256 `3ee21eedafa613450f484ec8bafad64c1f6a4ffb8fd8811d78df5faa1e55e0ce`.

This is bounded CandidateOnly compatibility evidence: no CIRCT/RTL/formal proof was performed for this smoke, and it does not establish a trusted handoff, admission or P06. Main Core working tree remains dirty, so its uncommitted changes were not represented by this clean SHA pin; the run qualifies only the committed `23c01bf…` Core revision. Integration remains INCOMPLETE.
### 2026-11-24 — DivideUnsignedWord (DIVUW) actual-PE source-to-RTL candidate

Pinned Golden method `DivideUnsignedWord` was invoked from the archived pinned PE: commit association `6946ccab9d888f7dae0a4d8e18480f436138acd9`, source Git blob `c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc`, source SHA-256 `f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe`, PE SHA-256 `dc7f02ca3bc714f9e6a83b9de3c03b8dd6da64794eb477b2c5b057d7b7d10dc0`, MVID `0c68887d-128e-4a50-add2-d38aafc99d72`, MethodDef `0x06001838`. Its 8,501 actual PE vectors include zero divisor, low-32 operand truncation, unsigned quotient and sign extension of result bit 31. The source/PE bytes are archived pins; current Golden worktree was not used, and commit membership remains linked to prior archived evidence.

Core added the narrow `divuw32_divzero_ones` u32-only opcode through the exact pinned compiler mode, both HWIR validators, scalar evaluator, CIRCT lowering (`comb.divu` plus zero-divisor mux), and source-model formal mapper. Core HWIR/evaluator matched all 8,501 PE rows. Core-generated CIRCT RTL passed Icarus 12.0 across those same rows; a zero-divisor mutant failed at row 0. Yosys 0.52 SAT passed against a hand-authored direct 2-state source model. The full `CircuitWeave.slnx` Release build passed with zero errors and 1,056 warnings.

Commands: pinned RC2 `dotnet run --project DivideUnsignedWordOracle.csproj -c Release --no-build -- <pinned source> <pinned PE> <vectors>`; `dotnet build CircuitWeave.slnx --no-restore --configuration Release --verbosity minimal`; test project `dotnet run --project tests/CircuitWeave.Golden.DivideUnsignedWord.Tests/CircuitWeave.Golden.DivideUnsignedWord.Tests.csproj -c Release --no-build -- <source> <binding> <vectors> <oracle.json> <pinned PE> <output dir>`; native tools: `firtool --verilog`, `iverilog -g2012`, `vvp`, and `yosys -p "read_verilog -formal -sv divuw.sv divuw-formal-miter.sv; prep -top divuw_formal_miter; flatten; prep -top divuw_formal_miter; sat -prove mismatch 0"`. Exact arguments, input/output SHA-256 and tool hashes are in `artifacts/processor-20261114/divideunsignedword-pe-oracle-20261124/{oracle-receipt.json,candidate-receipt.json}`.

This remains `CandidateOnly`: binding Proposed/NotAdmitted, no trusted handoff, no Core formal-adapter execution, no independent P06, no hosted evidence, no stateful Processor lifecycle or Studio load check. Integration remains INCOMPLETE. Current candidate receipt SHA-256 `65085bae84dca05fc0c52341edc9da0a6ba0866c893c01105248df655291a0fc`; oracle receipt SHA-256 `fbe9ef79186803576cb7394ac6aee7f43bed2af3c753eca0ecd4d003617a4835`; integration matrix SHA-256 `772ae35afdc1c49bc4008ba44bc5c7da034551d1b04a7ddeb9334976b765a885`.

### 2026-11-24 — trunc signedness regression repaired

Current-Core requalification found that the shared compiler emitted valid unchecked UInt64-to-Int32 low-bit truncation for SLLW, while both HWIR validators and the scalar evaluator incorrectly rejected signedness changes on `trunc`. The validators/evaluator now accept strictly narrowing truncation regardless of source/destination signedness; the destination type defines interpretation. Full Release solution build: 0 warnings/errors. All 8,372 SLLW PE vectors matched current Core HWIR; current-Core-generated CIRCT RTL passed Icarus on all vectors and Yosys candidate source-model SAT passed. Nine word/division Core harness regressions passed; native RTL was requalified for SLLW only. Receipt SHA-256 `eb1a58be38b7b7e919e663f7e8875c1afd6931ec740efdd2cddc5a6630e728eb`; current matrix SHA-256 `242e00602c22289cb71ba519943cf38eed2abe5183a274d98ecc656a29d82678`. CandidateOnly, NotAdmitted, P06 NotQualified; Processor lifecycle and Studio remain open.

### 2026-11-24 — DivideWord current-Core native/formal recheck

After the shared `trunc` compatibility change, the exact archived pinned source/PE bytes were rehashed and DivideWord was rerun against current dirty Core `23c01bf5baeb1377a1317e2523a25f96713a1c75` (SDK 11.0.100). Core HWIR matched all 8,501 actual pinned PE vectors; fresh current-Core MLIR was lowered by CIRCT firtool 1.160.0, and Icarus 12.0 passed all vectors with zero mismatches. Yosys 0.52 SAT found no counterexample against a hand-authored direct 2-state source model (13,255 variables / 39,319 clauses); zero-divisor mutation failed at vector 0. Targeted test project build passed with 0 warnings/errors. Receipt: `artifacts/processor-20261114/divideword-current-core-20261124/receipt.json`, SHA-256 `da761f7213f9a70293844d1efee0ddbe0d1a82cca103bb23d06873e65468d18e`; current matrix SHA-256 `fa6912b2bae3c15b02d847290c0d4d10777f8ad4398800451c3b6ca5e4612f51`.

This requalifies only the current-Core combinational candidate for DivideWord. Source/PE hashes match retained archived pins; current Golden commit membership was not freshly verified from the Golden clone. Binding remains Proposed/NotAdmitted; no trusted handoff, independent P06, stateful Processor, hosted or Studio qualification is established. Integration remains INCOMPLETE.

### 2026-11-24 — DivideUnsignedWord current-Core native/formal recheck

Following the shared `trunc` compatibility repair, the archived pinned DivideUnsignedWord source/PE and vector bytes were rehashed and rerun against current dirty Core `23c01bf5baeb1377a1317e2523a25f96713a1c75` (SDK 11.0.100). Core HWIR matched 8,501 actual pinned PE outputs; fresh current-Core MLIR lowered via CIRCT firtool 1.160.0 to RTL that passed Icarus 12.0 for all 8,501 vectors with zero mismatches. Yosys 0.52 SAT passed against a direct hand-authored 2-state source model; a zero-divisor mutant failed at vector 0. The targeted test build passed with 0 warnings/errors. Receipt `artifacts/processor-20261114/divideunsignedword-current-core-20261124/receipt.json`, SHA-256 `272ec1af4a50128f20b1c5167ba5751ce680a986f51a45963681b193de36dfa1`; current matrix SHA-256 `aada31962b80bae0ed4666d5f8b8ba885a96328c82c16ae86818bad8ca829060`.

This qualifies only the current-Core combinational candidate for DIVUW. Golden source/PE commit membership is inherited from prior archived evidence, not freshly verified from the current Golden clone. Binding remains Proposed/NotAdmitted; trusted handoff, independent P06, stateful Processor, hosted, and Studio qualification remain open. Integration remains INCOMPLETE.

### 2026-11-24 — AddWordImmediate current-Core PE-bound native/formal recheck

Independent audit found the previous ADDIW fixture compared its saved vector file only with a custom BigInteger evaluator and did not load or invoke the pinned PE method. The fixture now verifies PE SHA-256/MVID/MethodDef `0x06001833`/signature and invokes that method for every vector before comparing with current Core HWIR. Against pinned source/PE bytes and 8,292 vectors, the updated harness passed; fresh current-Core MLIR lowered to CIRCT RTL and Icarus passed all vectors, while Yosys SAT passed against a direct low-32 wrapping-add/sign-extension source model. A zero-extension mutant failed at vector 4. Targeted and full CircuitWeave.slnx Release builds passed with zero warnings/errors; full-build log SHA-256 `c27b51b33843847d9510183aabb6324bde471e8c79b15fb7b8b5ca9dc3748d3c`. Test source SHA-256 `76fbf16e97d654c9b77b7d45bfd917b33e1d41235824da2bbbba6e61ac38fdcb`; receipt `artifacts/processor-20261114/addword-immediate-current-core-20261124/receipt.json`, SHA-256 `4aab66cd2c4ee4ed8f7819dbf456a8bee42f2a0ed29a8acfd7e440ab18b4cfd1`; current matrix SHA-256 `41b1bb0ecaee3abf7f667eda0b21dff9bdf18fab54224c327c5c96fa4a77906b`.

This remains one combinational candidate. Source and PE hashes match archived pins; the current Golden clone lacks the pinned commit object, so commit membership is inherited from prior evidence. No trusted handoff, admission, independent P06, stateful Processor, hosted CI, or Studio qualification is established. Integration remains INCOMPLETE.

### 2026-11-24 — cgroup-v2 effective budget and receipt v2 fail-closed hardening

The Linux sandbox previously attested only child cgroup controls. Core now parses unified `/proc/self/cgroup` membership and cgroup2 mountinfo into a unique visible ancestor chain, decodes mountinfo escapes, and explicitly treats mountinfo root `/` as insufficient proof that host ancestors are visible. A pure reducer computes the minimum CPU quota ratio, memory.max and pids.max over ordered visible samples plus an externally host-pinned hidden-ancestor sample. Before launch, the host requires a fresh SHA-pinned attestation bound to host id, cgroup namespace, mount root/point and delegated root; it must cover hidden ancestors, declare an exclusive budget, provide finite caps, and remain valid through the requested runtime plus cleanup. After descendant reaping, it rechecks the attestation, visible hierarchy digest and OOM-kill counters. Receipt v2 reports hierarchy completeness/digest, attestation SHA, effective limits and child memory.current; the Core structural verifier refuses missing/incomplete/drifted evidence.

Portable tests passed: hierarchy/attestation 22, effective-limit reduction 15, and sandbox receipt contracts 39. Full `CircuitWeave.slnx` Release build passed with 0 errors and 3,041 warnings (log SHA-256 `0546fdaf61acaf7df303999484ddbb0bfc8003f7a85e23a3a98c5c6788b8d104`). Receipt: `artifacts/processor-20261114/cgroup-effective-budget-v2-20261124/receipt.json`, SHA-256 `5c5ef2e66dd28cbcf219ec1cccef528913d63acd13807c8dd23042501338f9ff`; current matrix SHA-256 `0b867fc5235c307b8805649155b54b2f1602259cf707f7e2f139d634d696a9c6`.

Native Linux qualification and CWR3 replay were not run: current WSL has `/proc/self/cgroup=0::/non-systemd`, a cgroup2 mount with visible root `/`, but no host-budget attestation variables; `dotnet` is not available on WSL PATH. No host budget was raised or freshly attested. The previously observed 256 MiB ancestor remains prior evidence, not a new measurement. Positive receipt, trusted admission and integration completion remain unestablished. Closure requires the WSL/distro owner to provide a fresh externally verified exclusive budget attestation pinned in host deployment configuration and a reviewed Linux runtime for native replay.

### 2026-11-24 bounded scalar candidate recheck

Core added a PE-backed recheck of the saved CLMUL and high-multiply candidate RTL: actual pinned PE MethodDef `0x06001841` matched 346,336 and 359,488 vectors respectively, and Icarus passed every PE-output vector. Receipt SHA-256 `21f80eb602eaf8fae614890ba624ef10273e46ab6228dff793ffa08f76821e32`. This requalifies only saved combinational candidate artifacts; RTL was not regenerated in this turn, commit reachability is inherited, and neither P06/trusted admission nor Processor lifecycle is established. Integration remains INCOMPLETE.

### 2026-11-24 scalar ALU PE/RTL recheck

Core's actual-pinned-PE `ScalarAluOps.Compute` outputs now match the saved candidate RTL across CLMUL-family (346,336), high multiply (359,488), signed/unsigned word remainder (377,024), and wide DIV/DIVU/REMU (372,640) corpora; Icarus passed all rows, and a result-XOR mutation was rejected. Receipt SHA-256 `77ee371e8be08c64a0d8430ec76032b464c8afdcc2a50fa94e57bb2a17782ac7`. RTL was carried forward, not regenerated in this turn; the REM overflow sideband is not an architectural trap proof. Golden commit reachability is inherited. No admission/P06/trusted handoff or full Processor proof; integration remains INCOMPLETE.


### 2026-11-24 — Csc re-emission profile mapping audit

Core added `CscReemitProfileAuditV1`, a strict candidate-only classifier for ordered Csc argv and byte-pinned input rows. Nineteen synthetic assertions passed. The real pinned Core V4 fixture also mapped all 1,299 Csc command tokens and 2,168 file input rows to a `CandidateOnly / MappingOnly` profile; the raw SDK analyzer argv retains `..` segments but is not used as a filesystem path, while pinned Core logical and sandbox paths remain traversal-checked. Full Release solution build passed with 0 warnings and 0 errors. Receipt: `artifacts/processor-20261114/csc-reemit-profile-audit-20261124/receipt.json`, SHA-256 `317d28cc6aef631f5b8e5b331f72a1e9453a3f7afddee745616f094b79313c38`.

The profile compares emitter options with the Csc generator crosswalk and checks ordered input bindings, output/refout/debug options, duplicates, paths, lengths, and SHA-256. `/pathmap` remains refused because the crosswalk does not model it; signing, resource/Win32/native/subsystem/base-address/module/main/platform options, separate `/pdb:` semantics, and unknown options also refuse. This audit is not connected to `QualifiedBridgeCandidatePipeline` and does not call `CSharpCompilation.Emit`. The pinned V4 suite passed 15 checks but still stopped before CWR3 composition; execution and independent replay are NotRun, composition is unauthorized, and admission is NotAdmitted. Integration remains INCOMPLETE. Matrix SHA-256 `25f89adc649ebbf70be3bb9aa68e7d766a361106dcae2c154114f1d45818d2a3`.


### 2026-11-24 — High-multiply formal attempt

A Yosys SAT attempt compared the saved MULH/MULHU/MULHSU RTL against a direct 128-bit signed/unsigned product model derived from the pinned `ScalarAluOps.Compute` cases. The exact saved candidate RTL SHA-256 is `f344577d9651093faa0d7b5a9385cdb2c31c24de94f5797734e9c0192318e0fc`; its earlier actual Golden PE + Icarus finite-vector check passed 359,488/359,488 rows, but this RTL was not regenerated in this turn. The combined SAT solve built 307,092 variables / 914,857 clauses and produced no result after approximately 9m38s; an isolated MULH attempt built 260,200 variables / 775,365 clauses and likewise produced no result after approximately 3m. Both processes were stopped without claiming proof; the mutation negative control was prepared but not run. Attempt receipt: `artifacts/processor-20261114/highmul-current-core-formal-20261124/attempt-receipt.json`, SHA-256 `02c63f26bb0348e7ae22a8ebae27bca53676a37789f5eae8f268729ce35bcd2b`.

This remains unproven and CandidateOnly. Next closure requires a bit-vector solver or partitioned source-derived proof that finishes and rejects the result-bit mutation. No P06, trusted admission, or full Processor scope follows. The integration matrix SHA-256 is `25f89adc649ebbf70be3bb9aa68e7d766a361106dcae2c154114f1d45818d2a3`; integration remains INCOMPLETE.


### 2026-11-24 — High-multiply split-product formal proof

The earlier direct 128-bit multiplication miter timed out, so the source model was rewritten from the pinned `Int128`/`UInt128` cases into four 32×32 partial products plus the mathematically derived carry and signed corrections. Yosys 0.52 then proved MULH/MULHU/MULHSU equivalent for all 128 two-state input bits: 106,994 SAT variables, 314,867 clauses, `SAT proof finished - no model found: SUCCESS`. A scalar_mulh result-bit XOR mutant was rejected with a concrete counterexample. [Formal receipt](../../artifacts/processor-20261114/highmul-current-core-formal-20261124/formal-receipt.json), SHA-256 `4b7d0854208c212c92414d5ef58757b6b864ef82da77d7fb370f07cf02865878`; positive log `split-model-yosys-sat.log`, negative log `split-model-mutant-counterexample.log`.

The candidate RTL SHA-256 remains `f344577d9651093faa0d7b5a9385cdb2c31c24de94f5797734e9c0192318e0fc`; it was carried forward, not regenerated in this turn. Prior actual Golden PE + Icarus evidence matched 359,488 finite vectors, but commit reachability is inherited. Formal equivalence is only against a separately authored source-derived bit-vector model; no independent C#-to-RTL authority, P06, trusted admission, or Processor lifecycle is established. Integration remains INCOMPLETE. Current matrix SHA-256 `25f89adc649ebbf70be3bb9aa68e7d766a361106dcae2c154114f1d45818d2a3`.


### 2026-11-24 — Release import graph tuple recheck

A direct audit corrected the earlier mismatch conclusion for the current v6 dispatch bundle: its `source-capture.json` SHA-256 `5355938f42025ba63801677e9f226a3a39ca40f57d3f301e482084404f8a366c`, `project-graph.json` SHA-256 `99124e360b82634952ebe7a7bccc57f91296ba20d5fef6f30730699b53915ae9`, and `matched-release-imports.json` SHA-256 `9bb54ebc9894d85a8a184fc2a2f06ffda65a87067b34dda2b8676f50140e0c44` agree. Semantic inventory SHA-256 `64440e5c55bfb24a66a482e577174eeb2f59ef1a7e5d4b663e873c8a22c67a7c` and crosscheck SHA-256 `dc4e5dfdf767405b6f76bc1586c0c594a039ba141468c09af5e45a5f16676ffd` bind the same capture/graph and replay. This confirms internal consistency of the existing Release bundle; it does not make its dirty Golden inputs equivalent to pinned commit bytes.

Exact fresh CLI reproduction remains incomplete: v6 does not retain the original binding manifest, working-source file, enum-source file, or exact imports-collector command/log. No regenerated artifact is claimed from this audit. Current integration matrix SHA-256 `25f89adc649ebbf70be3bb9aa68e7d766a361106dcae2c154114f1d45818d2a3`; status INCOMPLETE.

### 2026-11-24 — Dispatch publisher v7 remains CandidateOnly

The isolated Core/Bridge compatibility build and v7 publisher are recorded in the machine backlog as `dispatchCurrentCorePublisherReplay20261124V7`. The temporary clean Core revision `32713671acc39a84c5279cf5fac8a864ded8d4d0` contains the 5.12.0 Roslyn package pin and capture-bound import-graph v2 validator; it passed with 0 errors and 2,865 warnings. The dirty Bridge inputs were bound by the composite SHA-256 recorded in the receipt. Publisher exit 0 produced the same snapshot digest/HWIR/MLIR hashes as v6 using a derived source inventory, not the missing original v6 input bytes.

The source fixture manifest SDK pin (`11.0.100-rc.2.26504.105`) does not match SDK `11.0.100`; Golden source bytes are from a dirty worktree. The existing 377,024-row PE/RTL result is inherited from v6 and was not rerun. RTL generation, simulation, independent Core receipt, P06, protected trusted handoff, and Studio load remain NotRun/NotAdmitted. Exact v6 invocation remains unreconstructed. Integration remains INCOMPLETE. See the updated backlog/matrix and v7 receipt.


Negative import-graph test: altered `sourceCaptureSha256` refused with `HWC1403`; no artifacts emitted. Remote refs remain unobserved: Core query stalled, Bridge query not completed. Updated v7 receipt SHA-256 `bb01ed6bf0f106a599f7ca5821204b8e93f2fda404b0c46f492e80eb9a3c5f99`.
Static package integrity check passed for all 8 `cwstudio.project/v1` artifact references (length and SHA-256); the Studio consumer itself was not launched. Updated v7 receipt SHA-256 `bb01ed6bf0f106a599f7ca5821204b8e93f2fda404b0c46f492e80eb9a3c5f99`.


### 2026-11-24 — Exact pinned-byte Windows Release Csc capture

A clean temporary checkout was created from pinned Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9` with `core.autocrlf=false` and `core.eol=lf`. All 3,530 tracked regular blobs were byte-identical before and after Release builds. Windows SDK `11.0.100` was used; Golden declares `11.0.100-rc.2.26504.105` with roll-forward, so this is a separately pinned toolchain candidate, not a silent replacement for the declared pin.

The baseline build passed (45 warnings, 0 errors). A second build instrumented the Csc task and child process, emitted generated source files, and passed with 5 successful task events, 5 pinned compiler processes, 5 saved response files, and ordered task-command/RSP crosswalk. The root project response names 1,104 source files, 180 references, 10 analyzers, 2 analyzer configs, and 3 embedded inputs. Post-build hashing and rehashing recorded 1,299 existing file rows with no drift. Fifty generated outputs (583,942 bytes) are retained by content hash. PE method/IL comparison across default and `EmitCompilerGeneratedFiles=true` builds found 30,561 method definitions and no method-body, signature, or method-flag differences; PE/PDB bytes differ.

Receipt: `artifacts/processor-20261114/golden-pinned-6946ccab-release-20261124/pinned-windows-csc-capture-receipt.json`, SHA-256 `BAD86844AC8B0D63603214006F14CC11CC5ABDB932CBC515259AEA6717CE0B13`. Machine record: `pinnedGoldenWindowsCscCapture20261124`. The probe holds the response path read-only during child execution but does not prove Roslyn consumed those exact bytes; the recorded input inventory is post-build hashing, not OS read attestation. Non-root task inputs are not fully byte-inventoried. No independent Core admission, CWR3 composition, hardware verification, trusted handoff, or Studio load follows. Integration remains INCOMPLETE.


### 2026-11-24 — Pinned Golden Csc capture → independent Core v2 import

This follow-up removes the earlier gaps in the pinned Windows capture bundle. Five successful Csc task/process/response-file crosswalks were captured from a raw-blob checkout of Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9` (tree `243a67c8ef462c1da2d1f06df9bee2c31508cb40`). Before and after both Release builds, all 3,530 tracked regular blobs were exact. The active Windows SDK was `11.0.100`; Golden declares `11.0.100-rc.2.26504.105` with roll-forward, so SDK compatibility remains explicitly open.

The generated v2 bundle records all five Csc response closures and 50 generator outputs: 2,223 entries, 2,246 chunks, 86,325,070 bytes, and 2,158 argument-bound inputs. Core `HardwareBridgeCscCaptureImporterV2.Import` independently rehashed it; `HardwareBridgeRawCaptureStagerV2.Stage` produced a fresh staged v2 workspace and independently reimported it. Four negative checks refused a wrong external index pin, wrong capture-root pin, altered chunk, and missing chunk. The Core source was the current dirty HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75`; importer/stager source SHA-256 values are `ffc483144b71190a7c2bb78009b0703ee6bf41c2a107533ac8bf98e7067d7725` and `68c66287cea46513228ad6a948a66627d74a124571bcbfc5d02ad5b4c3a69400`. Admission remains `NotAdmitted`.

Raw index SHA-256 `AEFEABF11C004F8BE4DB3997538CF18852209501B9B3C336773DE60EA741AA08`; capture-root SHA-256 `BF5A40F5E32ACF4165760AD892373DAEB63AA4CE5D6F63D641855F1F9680D507`. Staged index `22AABE251BD8E8DD366BB4210D120521BFE4891D8CF43986E6E72B6BD5D619C4`, closure `BA787AF77C28011AD22BA3F9C437540E085EC80F61FD4234358D8D2BE200210B`, transport map `C3A6CB109A054E619D2E828A32349EEC93A1B997A908D905108A8C09A478548F`, and Csc closure profile `F19FE6934FF588A923A60250FA55DFC4E661CC7DACAC99DF98B249BA96E261DD`. Output manifest pins 15 PE/PDB/refout files across all five Csc tasks (SHA-256 `1C10A35781C9B1DDE5F4D2EF9F021C378D3A83C3504A9A6F8FE85322E2366280`). Slice receipt: `artifacts/processor-20261114/golden-pinned-6946ccab-release-20261124/pinned-golden-core-csc-integration-slice-v1.json`, SHA-256 `EDD793BE20964A4F5A0937849971AA25E7FB8129B0C28B5E99C7224419893D06`. Machine record: `pinnedGoldenCoreCscIntegrationSlice20261124`.

The capture is a post-build byte inventory: the probe held the response path read-only during execution but did not prove Roslyn consumed the exact saved bytes. No owner-approved source scope, P06, CWR3 composition, RTL, simulation, protected trusted handoff, or Studio consumer load is established. Existing v2 capture claims sourced from a CRLF-converted checkout are not substituted for this exact-blob capture. Integration remains INCOMPLETE.


PE/PDB identity is now directly paired for the current generated-output Csc build: PE SHA-256 `c83c09a84f52aca5f5dc7f20c2844f638ce077adeabfd1953eef5e3380bfdf70`, PDB SHA-256 `765cd64c3cce42a34ac3c9511c0dd0240c2963a524abd5738a1c591ca7dd45c4`, MVID `76cddc5e-7202-4948-a401-e18d444b70f1`, CodeView/PDB identity matched. `ScalarAluOps.AddWord` is MethodDef `0x06001834`; its PDB document SHA-256 matches pinned source `f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe` (2 sequence points). Audit `pe-pdb-source-audit.json`, SHA-256 `98C790D59C9733C01E53E793E80AC34FDFB7BBDE7F3D2E29309DBB4B90A4DF39`. This establishes method/source identity for this build, not Csc input consumption or hardware equivalence.


### 2026-11-24 — Pinned PE CLMUL family and fixed-bit formal check

The exact pinned-source Windows Release PE (`c83c09a84f52aca5f5dc7f20c2844f638ce077adeabfd1953eef5e3380bfdf70`, MVID `76cddc5e-7202-4948-a401-e18d444b70f1`, Compute MethodDef `0x06001841`) was run on the existing 346,336-row CLMUL-family candidate corpus for opcode values `0x003a`, `0x0160`, and `0x0161`. The source file hash was the exact pinned blob `f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe`; current dirty candidate source normalizes to those bytes. The PE output vectors matched the existing corpus byte-for-byte. Icarus then compared all 346,336 pinned-PE rows against saved candidate RTL and passed.

Yosys 0.52 proved 192 fixed output-bit cones (64 low, 64 high, 64 reverse) against an independent XOR-of-bit-products model directly derived from pinned source window starts 0/64/63. All 192 returned `SAT proof finished - no model found: SUCCESS`. A model mutation changing high-window start 64→65 was rejected with counterexample `op1=0x2`, `op2=0x8000000000000000`, output bit 0. The earlier combined 552,106-variable proof was stopped before a result and is retained only as an unqualified attempt.

Formal slice receipt: `artifacts/processor-20261114/golden-pinned-6946ccab-release-20261124/clmul-formal-slice-receipt.json`, SHA-256 `D5D705220FB085989D5139B5B1A1226A99C55D069A5915EF2EAC0C5A50C34C1B`. Machine record: `pinnedGoldenClmulFormalSlice20261124`.

This is CandidateOnly. The saved candidate RTL (`e5176bb397922da4112717275403266ad95685bae2ca90c2457e96fe5276463a`) was carried forward and was not regenerated by current Core HEAD; the source model is independent but source-derived, not a separate authority. No current Core owner scope/admission, CWR3 composition, P06, trusted receipt, full Processor lifecycle/timing contract, or Studio load is established. The pin/toolchain mismatch between Windows SDK `11.0.100` and Golden RC2 `11.0.100-rc.2.26504.105` also remains open. Integration remains INCOMPLETE.


### 2026-11-24 — SDK pin compatibility comparison

To qualify the explicit Windows `11.0.100` versus pinned RC2 toolchain difference, the exact-byte RC2 PE (`ae6c12d93b834405db2b5f8ec0442073d83b3a0901b9f7a7497afeaafdeb72cd`) was compared against the exact-byte Windows default Release PE (`efc1ab689a2667b6ed669fd0e0e6d43456beb9c8b3964c03f26de6de751c5d5d`). The bounded comparer found 30,561 MethodDefs on both sides, zero missing methods, zero raw IL body differences, and zero signature/method-flag differences. Comparison receipt `rc2-vs-windows-baseline-pe-il.json`, SHA-256 `A1FC192DF0D26F248033B6F3CB61F74AB361CDFE671B5F407CADAE3DFB011D10`. The generated-source-output Windows PE was also compared to RC2 with the same method-level result (receipt SHA-256 `A800FE49D0E51AE09449F0C18FEBE160130F847437C109835440F07CFE02C27C`).

This resolves method-level IL compatibility for these exact inputs and configurations only. It does not establish full PE/PDB identity, generator/analyzer/reference equivalence, whole compiler profile compatibility, or replace the declared RC2 pin. Updated Csc integration receipt SHA-256 `EDD793BE20964A4F5A0937849971AA25E7FB8129B0C28B5E99C7224419893D06`; updated CLMUL receipt SHA-256 `D5D705220FB085989D5139B5B1A1226A99C55D069A5915EF2EAC0C5A50C34C1B`.

### 2026-11-24 — CW-INT-02 local portable build update

The old `--no-restore` project graph was stale legacy opt-in state; isolated fresh `ArtifactsPath` restores and builds the current portable default with no Core/package references. See `artifacts/processor-20261114/hb-portable-clean-artifacts-20261124/receipt.json` (SHA-256 `2423E3DB104006C34CD9E82D3287616F578443C998F659C38D42F3BD8DFA08AB`). Hosted clean-checkout validation remains required.

### 2026-11-24 — CW-INT-03 C# output capture

Core C# now produces and immediately reimports a V4 output supplement from pinned V2/profile/manifest inputs; synthetic test suite 40/40 passed. Receipt: `artifacts/processor-20261114/bridge-v4-csharp-output-producer-20261124/receipt.json`, SHA-256 `EC0512537EDE5481BE431FF4FCDA9AC654B4086F3832FDE3BF3AFCB6D6F50ED5`. Execution/provenance/admission remain unestablished. Bridge Python V4 output capture still needs raw capture pin alignment before it can hand off to this reader.

Follow-up: Python output capture now accepts raw capture root/index pins separately from V2 and its self-test passes 12/12. Receipt `artifacts/processor-20261114/bridge-v4-raw-pin-parity-20261124/receipt.json`, SHA-256 `457E2BA34CE86640DBC964BE14C9CF11DB2D9C0A1816D1AD62E18681851A9FC0`. Core import of an artifact emitted by Python remains unverified.

Interop fixture audit: Python producer verifies a HardwareBridge V2 parent (`commands`/`entries`); Core V4 independently imports a distinct Core V2 base (`Roots`/`Chunks`). A test must pin both and bind the shared primary command/source through the Csc profile. Genuine Roslyn PE/PDB/refout and unchanged Python-produced index/witness bytes are required because Core checks output identities. The current synthetic Python dummy outputs cannot meet that contract. Implement a test-only dual-contract fixture host plus Windows wrapper and stale-pin/payload/witness negatives. No cross-import was run in this audit. Core remains C#-owned and Windows/.NET-first; Python is transitional/minimum wrapper only.

The C# producer's fresh isolated build and expanded suite pass 42/42, including stale raw pin and altered output hash refusal; receipt `artifacts/processor-20261114/bridge-v4-csharp-producer-42-20261124/receipt.json`, SHA-256 `87CF53AECD160939CC81E6C14A62C324EDCC7C5F876EF8CFCD60357E09215716`. Production Csc witness, Python-to-Core artifact import and trusted admission remain open.

The native C# producer then imported the existing pinned Golden output manifest/profile candidate. The first attempts found and fixed (1) rejection of valid zero-byte Core V2 inputs during snapshot copying and (2) a manifest parser binding raw HardwareBridge `base*` pins to Core V2 pins. The corrected parser binds the manifest to the raw capture pins; Core V2 remains independently pinned and audited. SDK 11.0.100, Core HEAD `23c01bf5baeb1377a1317e2523a25f96713a1c75`, Bridge HEAD `2be1784125193911ea635cb4fce0661b0b4a4bda`. Target suite: 42/42. Native C# producer result `CandidateOnly`, Core V4 independent import passed for the pinned Golden output bytes (PE/PDB/refout, 9,131,180 bytes total). Receipt `artifacts/processor-20261114/bridge-v4-golden-csharp-import-20261124/receipt.json`, SHA-256 `EAA75D02EB3F32644C2AF895F43814389903941E0A7451404D16F9851547963A`; snapshot file manifest SHA-256 `6B168939A72CB08CE879593EE52471F9F260575AB4FB5E21D7F6A9FEB08FB373`, 2,262 files rehashed with zero drift. Claims remain `NotEstablished`/`NotAdmitted`; no Csc response consumption, trusted receipt, Python-to-Core interop, RTL, P06, Processor timing, or Studio load is established.

The Python V4 output producer has now handed its unchanged index and witness bytes to the independent Core V4 reader using the separate Core V2 closure/profile for the same pinned Golden output snapshot. Core import returned `Candidate` for 3 compiler outputs (9,131,180 bytes). Wrong raw capture pin, altered payload and stale witness SHA were rejected. Core suite 42/42 and Python suite 12/12 passed. The replay script also revalidated the HB parent, regenerated the Python output and reimported it through Core, while checking exact SDK/runtime versions, repository HEADs, and source hashes. Receipt: `artifacts/processor-20261114/bridge-v4-python-core-import-20261124/receipt.json`, SHA-256 `D06B7B9835AADF2D0E2954C969CFC001E0B6F4DA1702A281D49EE48E8919CEA8`; file manifest SHA-256 `625A871B78CDF57701824245BFB2963101CE7DB353A14306F46CF90E645379C0` (2,276 files rehashed). This supersedes the earlier same-date statement that no Python output had been imported by Core. It proves candidate byte-contract interoperability only. Execution/response consumption/provenance remain NotEstablished, admission NotAdmitted, and trusted handoff, CWR3, RTL, simulation, P06, Processor lifecycle and Studio load remain open. Core remains .NET/C#-owned; Python remains transitional/minimum wrapper on Windows.

### 2026-11-24 — Bridge .NET raw V2 writer cross-runtime check

The Bridge `EvaluatedProjectGraph` app now has an additive .NET 11 `capture-v2` writer for already prepared graph/observation facts. Independent reproduction: `dotnet build HWIR/EvaluatedProjectGraph/EvaluatedProjectGraph.csproj -c Release -p:ArtifactsPath=<fresh TEMP>` (SDK `11.0.100`, 0 warnings/errors); `python -m unittest HWIR.EvaluatedProjectGraph.test_segmented_csc_capture_v2 -v` (29 passed, 3 platform-specific skips). C# output matched the Python fixture index byte-for-byte (3,995 bytes, SHA-256 `099cfd3eb4b2cccd15158df7fe4817e1949f60847b7688f7fe87c412d1015c2f`) and all six chunk hashes. A temporary Core reader harness independently accepted the actual bundle as `UnqualifiedByteInventory`, 1 command/6 inputs/6 chunks/219 bytes, `NotAdmitted`; a wrong index pin was rejected. The producer also rejected an unknown Csc option and stale graph pin before creating output. Receipt: `artifacts/processor-20261114/hb-v2-dotnet-writer-parity-20261124/receipt.json`.

This closes only synthetic transport parity. No production execution/response-read capture or pinned Golden raw capture has been qualified. Observation generation still depends on Python; next .NET-first slice is a C# task/launch evidence-to-observation producer with an execution-bound witness, followed by the actual pinned Golden capture through Core raw import and staging. No Bridge→Core runtime dependency was introduced. Integration remains INCOMPLETE.

Correction to the preceding raw-writer entry: after read-only code review, C# graph/observation project-path binding, generated-tree count/timeout bounds and exclusive Windows output-directory creation were added. The parity fixture was corrected to use a full project-path node identity. Updated index SHA-256 `30385be5369b48ff5af05897e83434852865aac724ead747c0696f8c73b86092`, closure root `e76ea472ee4a562b16c66a8d36ffba699f77578b18bcb10e15340985576d0545`; all six chunks match Python. Independent Core raw import still returns `UnqualifiedByteInventory` / `NotAdmitted`, 1 command, 6 rows, 219 bytes; wrong external pin is rejected. Updated receipt `artifacts/processor-20261114/hb-v2-dotnet-writer-parity-20261124/receipt.json`, SHA-256 `d0851e1f2c07697877aab716f99de8349b1b30d9f48a9ae2dec7d2639b8fa0d0`. This supersedes prior same-date raw-writer pins. The test remains synthetic transport and does not establish production execution, response reads, Golden capture, trusted admission or hardware behavior.

### 2026-11-24 — C# assembly of the pinned Windows task/RSP capture

The standalone .NET 11 assembler validated the existing five task events, five sampled Csc processes, five response copies, capture receipt and ordered task/RSP argument crosswalk for pinned Golden `6946ccab9d888f7dae0a4d8e18480f436138acd9` / tree `243a67c8ef462c1da2d1f06df9bee2c31508cb40`. Python and C# bundle bytes matched exactly: 281,939 bytes, SHA-256 `786b2896e1c7885365212bdcd9f3e100e6a9904d7f930991614b87a03c52a58e`. Synthetic .NET suite: 3/3 including stale input pin and changed response bytes. Replay script `artifacts/processor-20261114/hb-rsp-bundle-dotnet-golden-20261124/replay.ps1` passed with SDK/runtime/input/source pin checks and byte comparison. Published bundle: `artifacts/processor-20261114/hb-rsp-bundle-dotnet-golden-20261124/windows-csc-task-rsp-bundle.v1.json`; receipt SHA-256 `e35df02a9f0394f327ad494771f46b07a7cc351cfde45bcdcc74cf224d82a3b6`.

This is evidence assembly, not new process execution. `workingDirectory=NotRecorded`, response consumption `NotEstablished`, source closure `NotEstablished`, admission `NotAdmitted`; there is no independent Core importer for this Windows task/RSP bundle. Next gate is an actual Windows cwd/read-buffer witness tied to evaluated source inventory, followed by C# observation generation. Java is not an application runtime, Linux is supporting only, and Python remains an auxiliary/oracle wrapper. Integration remains INCOMPLETE.

### 2026-11-24 — Pinned Golden C# launch probe, Debug and Release

On a clean TEMP clone of exact Golden `6946ccab9d888f7dae0a4d8e18480f436138acd9` (3,530 tracked files / 3,265 C# files), the C# CscLaunchProbe ran both Debug and Release builds with the pinned RC2 SDK. Each build intercepted five Csc launches, all compiler pins matched, all children exited 0, and the five captured response copies per configuration matched logged byte lengths/SHA. A read-only response handle prevented writes/deletes until each child exited. The before/after tracked source manifest is stable with SHA-256 `752c3ed30ccdccce4e211df4e1c331cc13b7cc9bc218452d96a5694ff1d27e36`; build errors 0, warnings 49 Debug / 45 Release. Evidence package `artifacts/processor-20261114/golden-csc-launchprobe-dotnet-20261124/`, receipt SHA-256 `03406f33561d1cf722e643bf55ba3a3a4930de19884f2ec875ae0c8334846cd5`.

This gives exact C# launcher cwd, child PID/exit and an RSP snapshot stable while the child ran. It does not prove the child consumed those response bytes. The probe run is separate from stored task-event evidence and carries no shared MSBuild task ID; `directJoin=NotEstablished`. Input-byte closure, Core import/admission, trusted handoff and hardware behavior remain unestablished.

### 2026-11-24 — Same-run task/process/RSP crosswalk established

C# `CscTaskLogger` and `CscLaunchProbe` ran together on one Release build of the clean pinned Golden clone. Five task records uniquely match five Csc child launches through full ordered token equality (`TaskCommandLine` sans executable/`/noconfig` equals Win32-parsed RSP bytes), project-directory/cwd equality and ordered task-start → launch → snapshot → child-start → exit → task-finish timestamps. All response copies match their hashes/lengths; all children exit 0 with pinned compiler path/SHA. Source tree stayed stable: 3,530-file manifest SHA `752c3ed30ccdccce4e211df4e1c331cc13b7cc9bc218452d96a5694ff1d27e36`. Release build: 0 errors, 45 warnings. Receipt `artifacts/processor-20261114/golden-csc-task-launchprobe-joined-dotnet-20261124/receipt.json`, SHA-256 `c38871f44a4dd0f1960e77d46a6b594d0fbfa2d5145e641540947eb7490295c9`; 15 evidence file hashes independently verified. Replay: `python verify-same-run-join.py` returns `PASS 5/5`.

This upgrades the prior separate-run `directJoin=NotEstablished` result for this same-run receipt only. `ResponseReadByCsc=NotEstablished`, `ResponseBytesConsumed=NotEstablished`, complete input closure/Core admission/trust/hardware remain open. Next is C# source closure from the uniquely bound task/RSP facts and evaluated graph. Integration remains INCOMPLETE.

### Runtime orientation and next capture dependency — 2026-11-24

The application path is Windows + .NET/C#. Python/Java/Linux are supporting wrappers or infrastructure only where a concrete launch/tool boundary requires them; Java is not a CircuitWeave application runtime. The evaluator global-property slice passed its Windows fixture and pinned Golden Release graph evaluation (receipt `artifacts/processor-20261114/hb-evaluator-globals-release-20261124/receipt.json`, SHA-256 `917e107fcbad45a5e8886adf8d9edc1c05cd6f937a2985736daa1b9dbaf76403`). Observation V2 remains blocked until C# captures analyzer/generator outputs and exact input bytes from the same witnessed Csc execution; the current joined RSP has analyzer/config inputs but no `/generatedfilesout`. Integration remains INCOMPLETE.

### Source inventory mapping qualification — 2026-11-24

Same-run Release source arguments now map to evaluated Compile items plus three target-generated MSBuild C# files per project (counts 1,104 / 29 / 18 / 9 / 31, with `/embed:` excluded). Full row and file pins: `artifacts/processor-20261114/hb-evaluator-globals-release-20261124/receipt.json`, SHA-256 `917e107fcbad45a5e8886adf8d9edc1c05cd6f937a2985736daa1b9dbaf76403`. Analyzer/source-generator output bytes, exact Csc reads and complete input closure remain unestablished; do not issue an observation V2 or verified receipt.

### Fail-closed C# Csc source argument mapping — 2026-11-24

Synthetic exact-map and three negative cases pass. Real pinned Golden main-task mapping stops before publication on a target-generated `GlobalUsings.g.cs` absent from evaluation-only Compile inventory. See receipt `artifacts/processor-20261114/hb-evaluator-globals-release-20261124/receipt.json`, SHA-256 `917e107fcbad45a5e8886adf8d9edc1c05cd6f937a2985736daa1b9dbaf76403`. Add a separately pinned target-generated input role before attempting source closure; do not infer or waive missing sources.

### Pinned Golden raw C# producer/Core import — 2026-11-24

C# raw capture matched the saved Python index/root for the historical pinned Windows Golden run and Core independently imported/staged the published snapshot: 2,218 rows, 2,241 chunks, 86,594,404 bytes, 13 checks, `CandidateOnly / NotAdmitted`. Receipt `artifacts/processor-20261114/hb-v2-csharp-golden-replay-20261124/receipt.json`, SHA-256 `8be85cc6d0594b353ec2ad9bdad1cd86ae988d7fad2958a2a5db66d41c6712b5`. This supersedes the previous no-Core-import status for that historical bundle only. C# observation generation and latest-run complete input closure remain open; integration remains INCOMPLETE.

### Current-run source mapping with external generated inventory — 2026-11-24

All five joined Windows Golden RSPs now map exactly to Release Compile items plus a graph-bound, independently SHA-pinned inventory of 15 target-generated sources (three per project). Six synthetic negative cases refuse before output. Published source maps: `artifacts/processor-20261114/hb-csc-source-map-golden-20261124/`, receipt SHA-256 `d395475f1b65ff41c1402681a50fd3b4ef87aa8c8f5b618ef66e5781674225f2`. This establishes path-set mapping and generated-source snapshots only; ordinary source hashes, analyzer/generator closure, Csc consumption and Core admission remain open.


### Runtime priority — 2026-11-24

Target the CircuitWeave application at Windows + .NET/C#. Do not prioritize Java or Linux as application runtimes; keep Python/Linux only where narrowly required as Windows launch/orchestration wrappers. New implementation slices should be native .NET/C# where practical. This does not change verification scope or promote any evidence state.

### Windows/.NET source-byte snapshot — 2026-11-24

Added standalone C# `CscSourceByteSnapshotter` to bind the five pinned Release source maps, their exact source-map-set manifest, identical pre/post source manifests, and the pinned 15-row target-generated source inventory. It verifies current bytes before publishing an unqualified snapshot and refuses stale pins, changed files, path drift, missing rows, or malformed map membership. Build: `dotnet build HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscSourceByteSnapshotter.csproj -c Release -p:BaseIntermediateOutputPath=<new TEMP> -p:OutputPath=<new TEMP>` under SDK `11.0.100`, 0 warnings/errors; assembly SHA-256 `66fc476a3a76918614919f08eac0091cca70557ed6f5a4f534d3f66582ef92ef`. Synthetic PowerShell fixture PASS (positive package plus five negative cases).

On Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`, tree `243a67c8ef462c1da2d1f06df9bee2c31508cb40`, isolated source clone `g6946-1279ce2a`, the C# utility matched all 1,176 mapped source bytes against pre/post manifest pin `752c3ed30ccdccce4e211df4e1c331cc13b7cc9bc218452d96a5694ff1d27e36`, plus all 15 generated sources against inventory pin `5fc5fd6d86548c6937b3a9ff8b078147ca717582fafe44e2490d800149864ff1`. Graph SHA `0b962bf78bad350dfa959ef30fdf3689a9c8f40257b7863fe352e1bce013576a`; source-map-set manifest SHA `b75c8dac1e85f9780bd71d06c2226453177c1294a6a6b45cd624f6999117be1c`.

Published snapshot: `CircuitWeave-main/artifacts/processor-20261114/hb-csc-source-byte-snapshot-golden-20261124/`; snapshot manifest SHA-256 `b6ffc1a4acc8515525699c88f1474b6d9aba0eccd1e86d0c6708eb232e26b362`; publication manifest SHA-256 `66da487a02c2677c2b8490ae20d79f3f836b2424132ba678fdcc9ddfc983f420`; receipt SHA-256 `0d0c6ef4d95c2663cd18a81170ca49e044a0407d4c4f409e5072423d90fc57eb`. All 1,201 published data/evidence files were rehashed after copy (12,632,592 bytes). Snapshot is current-byte inventory only: Csc read/response consumption, complete compiler input closure, provenance, independent admission, trust, RTL, and Processor verification remain NotEstablished/NotAdmitted. In particular, this does not replace the absent current-run analyzer/source-generator outputs or create V2 observation.

### Snapshot scope wording correction — 2026-11-24

Independent review found that the first snapshot manifest field `ordinaryCurrentBytesMatchPinnedManifest` could be read as covering every row in the 3,530-row repository manifest. The implementation verifies the 1,176 ordinary source rows selected by the five Csc maps. The C# claim field is now explicitly named `mappedOrdinarySourceBytesMatchPinnedManifest`; the fixture asserts this bounded claim. The v2 snapshot supersedes the earlier publication without overwriting it. Updated artifact: `CircuitWeave-main/artifacts/processor-20261114/hb-csc-source-byte-snapshot-golden-20261124-v2/`; snapshot manifest SHA-256 `b737a88524af791e5e715ccb87f14dcc6d9fbb31fe1ea9cc1c28d27513b7a55f`; publication manifest SHA-256 `30db8b5505d19c680133ab8fea9fa9bff1e397008eed0ba2267bfadb9ed5ae84`; receipt SHA-256 `362d0a7b1b98b09437f785bc4494e24eb3ece0ed3f9dffffbc670f8b0625b49d`. Final C# source SHA-256 `666e5437c9a497b2e6c360bede3380566a16713ff71410dc96739789e8b3bfe7`, fixture SHA-256 `628601c28b095f68837fbd55306f05c36a8470d5741e9a032b142bdb3e2324ee`, SDK 11.0.100 Release build 0 warnings/errors. All 1,201 published rows rehashed (12,632,597 bytes). Scope remains an unqualified current-byte snapshot; it does not establish Csc read/consumption or complete compiler closure.

### Core Windows Csc candidate replay boundary — 2026-11-24

Added an unwired Core-owned C# `CscCandidateReplayRunnerV1`. It accepts a primary resolver-frozen byte set, an audited ordered reemit profile, externally pinned Windows `csc.dll` and dotnet host images, a new direct TEMP output directory, timeout and externally pinned expected PE/PDB/refout/generated-source rows. It materializes input bytes with exact original file leaf names, reconstructs argv using `ArgumentList`, remaps source and generated paths through captured `/pathmap`, verifies tool hashes before/after launch, kills the process tree on timeout, and compares every output row. It does not alter historical execution/provenance/admission claims and is not wired to CWR3.

Independent Windows SDK 11.0.100 fixture command: `dotnet run --project tests/CircuitWeave.CscCandidateReplayRunner.Tests/CircuitWeave.CscCandidateReplayRunner.Tests.csproj -c Release -p:ArtifactsPath=%TEMP%\\cw-csc-candidate-replay-runner-root-final3-20261124\\artifacts -p:NoWarn=CS1591 --no-launch-profile -v:q`; exit 0, log SHA-256 `6d04b82f800792ed7eee68ed8c4bfe2506555c57190cf6d95939200b25b875ef`. The real SDK Csc fixture emitted PDB/refout identical to its baseline (PDB 748 bytes, SHA `25955839325a9be4b1fbc52a7f3cdf3ea6cbcae6773c375abd8e6d3778932c29`; refout 4,096 bytes, SHA `86014ba143831f71eff8e97b3dd1b0a33029c2f4abbaeaccb308920ceb07a81c`). PE lengths match at 3,584 bytes but SHA differs (`4ed2955556d792a7d28343c1d250a9c9b986e34cb6bb5db6d304a3404c6b13de` vs `7baea17a3983702a6a366db1322589bf5f5c34dcc56a239ced39f4198f0bc664`); PEReader confirms the CodeView PDB path changes with the relocated output directory. Replay therefore returns `Refused/NotPassed`; the fixture also verifies stale output pin, wrong Csc pin and bounded timeout refusals.

Receipt and log: Core `artifacts/processor-20261114/csc-candidate-replay-runner-20261124/receipt.json` (SHA-256 `4875ac22e888573a246e7fc581df941d72d37c3bc3756b4e8ee09c6dffac4107`) and `tests.log`. Runner source SHA-256 `3300e4b4a6a5cadd571e9c547c443f47397a371d22a93d78a5e79eb662fe3b94`; fixture SHA-256 `b6ea34c552a04a3947b4d74ecfc41ced3caff42129a4fde95e2d789d0633a4f2`. This is a synthetic relocation boundary check only: no source generator was exercised, no pinned Golden Csc replay succeeded, and no CLI/CWR3 composition, provenance, trust or admission claim follows. Keep V4 composition fail-closed until exact or explicitly accepted path-normalized PE comparison is established under the applicable plan.

### Windows runtime migration gate — 2026-11-24

The current application direction is Windows + native .NET/C#. Python and Linux are allowed only as narrowly required wrappers for launching CircuitWeave under Windows; Java is not an application dependency. The present source does not yet meet that direction end-to-end: `src/CircuitWeave.RoslynSandbox.Linux/LinuxRoslynGeneratorSandboxHost.cs` and `tests/CircuitWeave.CscCandidateSandboxReplay/Program.cs` are Linux-only, while Python remains required by the Bridge R0 observer/capture checks. Treat these as migration/support paths, not product runtime acceptance. Linux/WSL receipts remain useful supporting evidence but cannot satisfy Windows acceptance.

Closure condition: port the required capture/observation producers to C# and preserve Python only as exact-byte parity fixtures; provide an approved Windows isolation boundary for untrusted Csc/analyzer/generator replay (do not launch untrusted compiler inputs directly in the CLI); then pass the independent Core import and bounded replay path on Windows without Python, Java, Linux, or WSL, except a specifically justified minimal launcher wrapper. Keep Linux-only replay fail-closed and non-authoritative until that condition is met. Java application dependency remains prohibited. Integration remains INCOMPLETE.

### Exact-path junction replay attempt — 2026-11-24

The source-generator fixture and five-junction Windows run are recorded in the master plan and machine backlog (`cscExactPathJunctionAttempt20261124`). Exact output parity remains refused: PE/PDB bytes differ under different absolute baseline/replay output roots; refout/generated-source match. Cleanup was confirmed for this mismatch refusal, but failure/timeout cleanup in exact mode is not qualified. Keep CLI/CWR3 composition closed and integration INCOMPLETE until the same Csc-visible absolute paths are used on both sides and all cleanup cases pass.

### Exact-path Csc fixture update — 2026-11-24

The first exact-path generator attempt was refused because baseline/replay roots differed. A later fixture now recreates baseline and replay at the same TEMP root with identical Csc-visible paths. Windows SDK 11.0.100 run passed `CandidateOnly/Passed`; four output rows matched (PE/PDB/refout/generated source), and junction cleanup passed on success, compiler failure, and timeout. See `cscExactPathJunctionReplay20261124` and its receipt in the master plan. This is synthetic fixture evidence only; no Golden replay, production sandbox approval, composition, provenance, trust, or admission. Integration remains INCOMPLETE.

### Bridge portable boundary recheck — 2026-11-24

Windows SDK 11.0.100 portable default Bridge Release build passed without warnings/errors; 8 dependency-boundary checks passed. Legacy opt-in without explicit pins fails closed (`HBINT0101`). Positive pinned opt-in remains unverified because Core is dirty and its remote master could not be established. See backlog entry `bridgePortableBuildRecheck20261124` and receipt under `artifacts/processor-20261114/bridge-portable-build-windows-20261124/`. This does not close trusted handoff or integration.

### C# Windows task-event projection — 2026-11-24

Bridge now has a .NET 11 C# replacement for the Windows event projection step. Its 14-check fixture passed exact byte parity with saved Golden projection V1 (task-event input SHA `74090256719ea20c4d788486d8456cfcd204addbf793cd0daa7f77ba13ef7014`; projection SHA `25f82b0b95159650a19d297f79a93d5e0bcc3b0f211e479b9da1ea8f86079e61`). The standalone C# CLI also matched that SHA. See backlog key `windowsTaskEventProjectorCsharp20261124` and receipt `artifacts/processor-20261114/hb-csharp-windows-task-projection-20261124/receipt.json`. This is task-event projection only; it does not create observation V2 or prove OS argv/input reads. Next: join pinned evidence roles into a strict C# observation V2 assembler before existing C# capture-v2; no Python producer dependency in the final Windows workflow. Integration remains INCOMPLETE.

### Integrated Windows task-event projection route — 2026-11-24

`EvaluatedProjectGraph` now exposes `project-task-events-v1` backed by the standalone C# projector assembly. Saved Golden input produced byte-identical output through this main .NET CLI. Receipt `artifacts/processor-20261114/hb-evaluated-graph-task-projector-cli-20261124/receipt.json`, SHA-256 `e33039f70307d745adb326c99590d11c488d92394b40beab0d710aa37f424616`. This integrates projection only; Observation V2 remains unassembled by C#, and Python remains in broader capture orchestration. Integration remains INCOMPLETE.

### Frozen Windows V2 source-byte rehash — 2026-11-24

Current rehash of the saved pinned Golden input lineage passed: baseline and isolated clones are clean at commit/tree `6946ccab9d888f7dae0a4d8e18480f436138acd9` / `243a67c8ef462c1da2d1f06df9bee2c31508cb40`; 3,389 listed project/source/original-source/file/generated paths all exist and match their saved hashes. Receipt is indexed as `frozenCscObservationSourceRehash20261124` in the backlog. This is saved-byte integrity only, not proof of Csc reads, independent assembly, or admission. Integration remains INCOMPLETE.

### C# Windows Observation V2 reconstruction — 2026-11-24

The C# assembler now reconstructs saved retry-11 Windows observation V2 with exact output SHA `17a5b8153fc15b5a4e9f7668a7e414c851ed3c81c0fc6ee36dc749bf6626e5e9` from independently pinned raw evidence. Wrong graph pin fails closed before output creation. Receipt: `artifacts/processor-20261114/hb-csharp-observation-v2-assembler-20261124/receipt.json`. This does not establish Csc read-consumption, production re-execution, trust/admission, RTL, Processor cycles, or Studio loading. The Windows application target remains .NET/C#; Python is transitional and Java/Linux are not required app runtimes. Integration remains INCOMPLETE.

The V2 assembler passed saved-evidence parity as a standalone .NET executable. The fixture manifest was prepared separately; main CLI wiring and C# manifest production are still open. Python remains transitional until the complete Windows C# capture path is integrated.

Primary CLI wiring has passed frozen parity. The fixture manifest was prepared independently; C# live manifest production and complete Windows capture are still open.

C# manifest preparation now completes the frozen fixture chain through main CLI, yielding exact V2 parity. A wrong primary role is refused. This remains saved-evidence reconstruction; fresh Golden capture and independent admission are outstanding.

Hardening: substituted generated roots fail closed in both manifest preparation and assembly. V2 `owned-body` is only a project dependency reachability hint; Core's independent method graph must prove ownership.

The frozen C# V2 fixture reached the independent Core C# reader/stager and passed 13 checks with exact index/root parity. Admission is explicitly NotAdmitted; the result is byte inventory only.

The fresh pinned Golden build evidence is recorded separately from frozen synthetic/historical fixtures. Crosswalk production, observation assembly, and independent Core check for this new run are pending.

Follow-up on 2026-11-24: those steps passed for the fresh pinned build. C# producer → observation V2 → raw capture → Core independent import/stage passed 13 checks, with candidate-only/not-admitted disposition; the importer was rerun from the published snapshot. Windows .NET 11 CLI full Release build and `--help` launch passed with 0 errors; its 3,119 warnings are retained in the receipt. `eng/circuitweave.ps1` now provides a Windows PowerShell/.NET 11 launch path without Python, Java or Linux. Wrong project-facts/Git pins, untracked worktree input and generated-root overlap were refused before outputs. Fresh assembler replay retained exact observation parity; legacy metadata shape remains accepted for historical fixtures. Receipt: `artifacts/processor-20261114/golden-windows-csharp-crosswalk-v2-20261124/receipt.json`, SHA-256 `64c37c6ab805e04af00655e22214865cc0f91f7f7ece1b186803ce5188db4a35`; crosswalk SHA-256 `34ca2d16650fce43c242220515a3f5328f04cb48f78f7727e21cba0b9d38142a`. CircuitWeave application runtime priority is .NET/C# on Windows; Python/Java/Linux are helper-only when required by external tools.

### 2026-11-25 — Windows .NET default solution boundary

`CircuitWeave.slnx` now omits the Linux-specific Roslyn sandbox host and Linux-only tests. `CircuitWeave.LinuxTooling.slnx` retains those projects as explicit support tooling. Its `linux-tooling-support` job in `.github/workflows/net11-scaffold.yml` runs only when manually requested with `run_linux_support=true`; it is not a default app build/runtime gate. The same workflow has a `windows-latest` job for default-solution restore/build and a native .NET CLI launch; its hosted result is pending. Local Windows SDK `11.0.100`: `dotnet build CircuitWeave.slnx -c Release -p:UseArtifactsOutput=true -p:ArtifactsPath=artifacts/processor-20261114/windows-solution-build-20261124` passed with 0 errors (3,140 warnings). `dotnet build CircuitWeave.LinuxTooling.slnx -c Release` passed with 0 errors (39 warnings). Invoking `eng/circuitweave.ps1 --help` from `%TEMP%` launched Core CLI through .NET only after changing to the repository root, preserving `global.json` SDK selection. Log SHA-256 `be4821a293c4cf341038d2759cc3f4873463559075bee18f660e39ddc37440d1`. Linux support build log SHA-256 `843593abdfb5b36882d0962865e4d66c7f72db7c55cf8f2d4d464e3e3389c2b7`. This is build/runtime-boundary evidence only: no approved Windows Csc isolation, Golden independent replay, trust receipt, RTL, Processor cycle verification, or Studio load. Overall integration remains INCOMPLETE.

### 2026-11-25 — Csc path-map profile and exact-path replay

Core now treats `/pathmap` as a separate ordered path-identity binding. `CscGeneratorProfileCrosswalkV1` validates bounded absolute Windows source prefixes and preserves exact option tokens; `CscReemitProfileAuditV1` requires exact equality between the argv and the independent crosswalk. `CscReemitProfile.Tests` passed 23 checks. `CscCandidateReplayRunner.Tests` now uses real `Derive → Audit → Replay` for its exact-path fixture; .NET SDK `11.0.100` matched PE, PDB, refout, and generated-source bytes, while relocation mismatch, bad tool pin, compiler failure, and timeout remained refused. `CWR3.V4Transport.Tests` passed 15 transport checks and mapped the pinned Golden primary command (1,104 source rows, 180 references, 10 analyzers, 2 configs, 3 embedded inputs) to a candidate request. The real V4 CLI report remained CandidateOnly and stopped before CWR3. The post-change full Windows default-solution Release build passed with 0 errors and 3,141 warnings; log SHA-256 `886e7021ad51d78957b8577ee1cee9ee2c2bc9aeb96c455a26099971e19f36be`. The candidate generator replay project also rebuilt with 0 errors and now reports separate `PathMapOptions`; log SHA-256 `562217b402ed25b996a81ac97b7c55d9be170e710a5a7b30b1d514c2c201ff44`. Logs and capture hashes are in backlog key `cscPathMapReplayProfile20261125`. This qualifies profile eligibility and a synthetic exact-path replay only; it does not execute Csc over pinned Golden rows, establish Windows isolation/trust, or authorize admission. Integration remains INCOMPLETE.

### CW-INT output profile producer gap — 2026-11-25

The current-pin primary AppContainer preflight in backlog key `capturedPrimaryAppContainerPreflight20261125` is blocked. Core's V3/V4 APIs audit supplied profile/order/manifest bytes; `bridge capture-csc-outputs` consumes a supplied manifest and does not produce current-pin V3/V4 artifacts. The raw output hash manifest is byte inventory only, not a compiler task witness. The on-disk historical generated-order artifact now hashes to `DE42395B48332F91A231EF81BCF894461C054F5A2DC9A4D8955475CF5B91CB26` (previously recorded as `D8519662…`); its Core/Capture pins remain `726cad…` / `6cb4…`, so it is still stale. Next producer must derive order from retained GeneratorDriver witness, have Core independently audit it against PDB/capture rows, bind current task witness/crosswalk/comparison and emit canonical candidate-only profiles under fresh paths. Existing captured CWD and three writable-`obj` source overlaps remain unresolved; exact-file ACL path replacement remains unqualified. Current checked-out Golden is dirty and not at pinned commit `6946ccab…`; no new Golden execution is permitted from that checkout. Core remote master could not be refreshed during this check. Overall integration remains INCOMPLETE.

### Current-capture GeneratorDriver replay — 2026-11-25

The retained order manifest from the Nov 23 RC2 probe could not be rebound: 49/50 generated sources matched current bytes, with `ProfileSerializerContext.g.cs` differing by one byte. I reran the C# GeneratorDriver probe against the current SHA-pinned captured closure using stable .NET SDK `11.0.100` and its Roslyn `bincore`. It parsed 1,104 sources, 180 references, 10 analyzers, and 2 analyzer configs; loaded 10 generator instances without diagnostics/load failures; and regenerated 50/50 current captured source texts byte-for-byte. Receipt `artifacts/processor-20261114/current-captured-generator-driver-witness-20261125/receipt.json` SHA-256 `55f8be8c9b10314ed25638ce094b5d1410115352fe296b4cc9a7caf0d3628687`; log SHA-256 `583689176f2dd3f9f659ad1ca0b19767ee991a7fe6ec2cba06b9db2690105302`; probe source SHA-256 `f0eaad104158ce92c73c1c8c63a9dd71979eea01e5a52b471433ee7b42746dc3`. This is a GeneratorDriver replay over saved captured bytes, not a Golden Csc execution. The probe's path-string PDB-order counter is not trusted; independent `CscGeneratedSourceOrderV1.Audit` must still validate the manifest rows and actual current PDB order. No current V3/V4 output profile or admission is established; integration remains INCOMPLETE.
`receipt.json` now also records the failed first invocation (wrong chunk-bundle directory) as a separate diagnostic artifact. The current receipt SHA-256 is `0efba823c227a4f5cec76e84bc381b51e9d88282990a2895a067e8ae6d79f79e`; this supersedes the preliminary receipt hash in the preceding entry. The successful current-driver log remains `583689176f2dd3f9f659ad1ca0b19767ee991a7fe6ec2cba06b9db2690105302`.

### Current-pin generated-order producer and audit — 2026-11-25 follow-up

Core now exposes the C# API `CscGeneratedSourceOrderProducerV1` and CLI `bridge produce-csc-generated-order`. It consumes SHA-pinned closure/profile, Core index, GeneratorDriver log and PDB; binds all rows to current captured generated-source bytes; and runs `CscGeneratedSourceOrderV1.Audit` before writing the manifest. The current probe regenerated 50/50 captured source texts under .NET/Roslyn 11.0.100. A Windows-only PDB path normalization accepts the exact `\\?\C:\...` DOS form as its drive path and refuses UNC/device/malformed forms. Synthetic producer tests passed 21/21; separate Core consumer passed 8/8 for 50 rows and 50 PDB generated documents. Manifest SHA-256 `5489dd8a32e8ad9156973596103ec7e00702d2854d0ee5a86e58c3e592b59f0c`; driver log SHA-256 `583689176f2dd3f9f659ad1ca0b19767ee991a7fe6ec2cba06b9db2690105302`; final source SHAs are in backlog key `currentCapturedGeneratorDriverWitness20261125`. This remains a replay of saved captured closure bytes: Golden Csc execution is `NotRun`; execution provenance is `NotEstablished`; admission is `NotAdmitted`. Next: produce/import current-pin task-output manifest and V4 output profile. Golden primary AppContainer execution is still blocked on current CWD/output mapping and the exact-file grant hardlink threat. Integration remains INCOMPLETE.

### Exact-file grant hardlink refusal — 2026-11-25

Core now rejects every otherwise-valid exact-file write grant before creating an AppContainer profile or child. The reason is a reproduced Windows same-user race: `CreateHardLinkW` succeeds while a compatible file handle is open, so handle-bound ACL mutation alone cannot contain an AppContainer writer from writing through an outside hardlink. Targeted policy probe passed: `dotnet run --project tests/CircuitWeave.WindowsAppContainerHost.Tests/CircuitWeave.WindowsAppContainerHost.Tests.csproj -c Release --no-restore -p:WarningLevel=0 -- exact-file-grant-policy-probe`; it confirmed refusal before launch with ACL/target bytes unchanged. Log SHA-256 `04e9670d71d0c861e532ecc5c7c59133c25b06e77a2b024f8400aa2a21822024`. Host/test source SHAs and status are in backlog key `appContainerExactFileGrantHardlinkRefusal20261125`. The full host suite was interrupted after a stall at the external-CWD alias probe and is not a pass. Exact-file grants are unavailable; the hardlink/TOCTOU threat is not fixed, and primary Golden replay remains blocked. Integration remains INCOMPLETE.
### 2026-11-25 V4 profile producer update

The current pinned V4 output bytes now have a Core-owned C# producer/reader join: `bridge produce-csc-output-profile` reimports V2 and V4, then independently audits profile pins and actual generated PDB order before writing. Current artifact SHA-256 is `456c6de272c76c9c1fb1506ef165a5c51eedad285f94fd16c104a17cf43d0873`; CWR3 V4 transport tests passed 15 synthetic checks plus the real pinned V2/V4 candidate probe (log SHA-256 `9902118256fc720c4a022eec2b2db822590fa8a316fc0cee6fb4ed666680b01e`), with composition NotRun and admission NotAdmitted. Inputs and bounded scope are recorded in master-plan section “Current-pin V4 compiler-output profile”. This is byte linkage for post-process inventory, not Csc task output provenance or admission. Keep the PowerShell Windows application entrypoint .NET-first. Current R0 state and evidence are in the Windows .NET R0 receipt migration entry below. Python remains only in legacy observer parity tests; Windows entrypoint and R0 CI are C#/.NET. Integration remains INCOMPLETE.

### Windows .NET R0 receipt migration — 2026-11-25

Replaced the Windows `eng/build.ps1` Python dependency with the Core-owned C# runner `eng/CircuitWeave.R0Receipt`. The R0 workflow and managed receipt jobs now run on `windows-latest`; both policy checks and receipt execution use .NET/C#. `eng/build.sh` is now only a WSL interop shim to the Windows PowerShell entrypoint and fails closed if that interop is unavailable. Python remains in legacy observer parity tests, not the Windows application/build entrypoint. C# policy tests passed 26/26. The Windows script ran the full 11-command R0 sequence under SDK 11.0.100: mandatory smoke restore/build/run, actual evaluated `ProjectReference` check, Core solution restore/build, P14 restore/build/run all exited 0; receipt result `Passed`, Golden snapshot `NotRun` because no Golden root was supplied. Receipt: `artifacts/processor-20261114/r0-dotnet-runner-final-receipt-20261125/receipt.v1.json`, SHA-256 `58c071d1b21d38475d433e087ad4451a2942e5b401c6024e43286f23bb501d21`. C# and legacy Python workflow audits produced identical 50-workflow JSON bytes, SHA-256 `107d7e760e92d3e49c9e314390c208c5d72e188e114f046cbfcde9a7c2325c27`. Two existing push allowlists that contradicted the R0 `master` policy were corrected (`cw-int-03` and `cw-p06`). Hosted evidence for this dirty local revision is not available. This closes the local R0 Windows entrypoint slice only; no Golden Csc, independent RTL, Processor state, trusted handoff or hardware admission is established. Integration remains INCOMPLETE.

### Independent Core V4 candidate consumer — 2026-11-25

A fresh Core CLI process ran `pipeline qualified-candidate` against the current V2/V4 pins and generated-order witness. The process revalidated 50 generated-source rows against 50 PDB documents and three V4 compiler outputs, then exited 2 before CWR3 composition as required by CandidateOnly provenance. Receipt `artifacts/processor-20261114/current-captured-generator-driver-witness-20261125/v4-independent-core-consumer.stdout.json` SHA-256 `BE5C6B938C8ECC42236FB6BEB8EA6F17FECFB324D63829260B1E43B8BFAA4D9C`; stderr SHA-256 `0B45416281EC4056E8D0439BA2496FC10818F30FD26C6548DADF200043942A42`. No CWR3 session root was created. This proves separate-process candidate transport, not execution, provenance, replay, task ownership, trust, admission, RTL or Studio acceptance. Continue with the Windows C# isolated replay boundary and secure writable-directory design. Application target remains Windows/.NET/C#; Python/Java/Linux may serve only narrowly required support/launch roles. Integration remains INCOMPLETE.

### AppContainer full host regression follow-up — 2026-11-25

`dotnet build tests/CircuitWeave.WindowsAppContainerHost.Tests/CircuitWeave.WindowsAppContainerHost.Tests.csproj -c Release --no-restore -p:WarningLevel=0` passed with 0 warnings and 0 errors. The test's loopback probes now use a cancellation-bounded 3-second `ConnectAsync` (`Program.cs` SHA-256 `F189E6D2DD3728982B2FD544849A2D25D64BEC0428F80341A5BB2B6F3388F188`). Two full-fixture attempts reached the capability-free synthetic AppContainer and synthetic Csc checks, but neither reached the final cleanup/timeout assertions; both were interrupted in the external working-directory alias phase. Treat the fixture as incomplete. The interrupted test roots/junctions were removed after validating their target identities, and only the two associated AppContainer ACEs were removed from TEMP; verification confirmed those paths and ACEs absent. The hard-link probe still demonstrates same-user hard-link creation while a file handle is open, so exact-file write grants remain fail-closed. Next: diagnose and complete the alias fixture, then design safe CWD/read/write separation before Golden replay. Integration remains INCOMPLETE.

### Windows alias DACL fix and remaining replay-plan blockers — 2026-11-25

The external working-directory alias no longer edits the global TEMP DACL. The host grants only the unique alias-parent chain temporary traverse/read-attributes; the fixture asserts TEMP DACL equality across the normal and timeout cases. Full Windows host test passed on SDK `11.0.100` (log `artifacts/processor-20261114/appcontainer-alias-no-global-temp-acl-20261125/windows-appcontainer-host-tests.log`, SHA-256 `EC3D9D900BFE85545CAD4CFEF118A51C33CEB792185AF609837BFB019E59EC06`). It also confirmed fail-closed exact-file grants after observing same-user hardlink creation, outside-TEMP/network denial, synthetic Csc, alias cleanup, timeout and cancellation cleanup. These are local synthetic host results, all CandidateOnly.

`CscAppContainerReplayPlan.Tests` still passes its four negative/shape checks while explicitly blocking the current captured layout: CWD alias path already exists, and three relative `obj` source operands conflict with the writable output junction. Planner log SHA-256 `7DC0F50CEFDDD85F5AAB1CA037F9F12B44381F8868FDF3EA61749A1DA0BB08AA`. Do not launch Golden Csc until those mappings and the same-user replacement threat are resolved.
