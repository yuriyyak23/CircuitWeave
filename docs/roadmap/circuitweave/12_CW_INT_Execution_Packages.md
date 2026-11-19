# CW-INT-01…16 — исполнения, зависимости и тесты

**Status:** implementation plan only; none of the packages is claimed complete by this document. See [master plan](11_Compiler_Pipeline_Automation_Master_Plan.md).
**Repositories:** code owners named in each section; HardwareBridge changes are tracked in the companion repository PR; no change to Golden C# files.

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
