# CW-INT-01…16 — исполнения, зависимости и тесты

**Status:** implementation plan only; none of the packages is claimed complete by this document. See [master plan](11_Compiler_Pipeline_Automation_Master_Plan.md).
**Repositories:** code owners named in each section; HardwareBridge changes are tracked in the companion repository PR; no change to Golden C# files.

[Локальная матрица исполнения](../../../artifacts/processor-20261114/integration-20261121/integration-matrix.json) дополняет исторический backlog текущими ограниченными результатами и условиями приёмки. Production handoff и Processor остаются открыты.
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
