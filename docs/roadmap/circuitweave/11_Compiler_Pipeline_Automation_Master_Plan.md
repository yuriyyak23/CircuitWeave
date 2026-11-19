# CircuitWeave — полная автоматизация Golden C# → RTL → Physical Design

**Статус:** proposed refactoring roadmap; НЕ реализация и НЕ evidence о прохождении EDA.  
**Baseline:** `CircuitWeave/master@58a7c44c3353a9c95108192224b5ea190f96464b`, `HybridCPU-Compilers/master@c66d2ec2bb8a06e29ced1d884c98a055054b4a26`, проверено 2026-11-19.  
**Scope:** только существующие production owners CircuitWeave + read-only HardwareBridge. Studio — потребитель, не исполнитель.  
**Execution backlog:** [12_CW_INT_Execution_Packages.md](12_CW_INT_Execution_Packages.md).  
**Machine-readable dependencies:** [CW_INT_Backlog.v1.json](CW_INT_Backlog.v1.json).  
**Cross-repo companion:** [HardwareBridge integration refactoring plan](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/master/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/CircuitWeave_Pipeline_Integration_Plan.md) (ссылка на `master` заработает после слияния соответствующего PR).

## 0. Критерий успеха и запреты

Цель — повторяемый, opt-in, fail-closed путь: неизменённая Golden C# база → точные software facts → independently qualified source/bindings → typed HWIR → deterministic transformations → настоящий native CIRCT RTL candidate → independent simulation/formal/equivalence → accepted RTL в **заявленном** scope → target-specific synthesis / P&R / STA → immutable publication. Малый поддерживаемый slice принимается раньше всего CPU; отсутствие доказательства CPU нельзя компенсировать успехом отдельных ALU/scheduler примеров.

Нарушения, блокирующие PR: (1) любые изменения исходных Golden C# файлов или навязывание им `[Hardware]` / `Tick()`; (2) новый runner/registry/source resolver/proof authority рядом с существующими; (3) переименование `candidate`/report-only в `Verified`/signoff; (4) автоматический запуск непроверенного EDA executable/script, разрешение по простому наличию SHA; (5) неконтролируемое сетевое обращение, PATH, workspace symlinks/TOCTOU; (6) ложный PASS при `NotRun`, timeout, missing native, stale source/target/tool; (7) интерпретация одного source Git HEAD как идентичности изменённого worktree.

Все новые hardware semantics — во внешнем sidecar/manifest и CircuitWeave-owned typed contracts; если Golden не определяет требуемое физическое поведение (clock, arbitration, rank4 и др.), `Blocked/Unsupported`, а не изобретённая семантика. Дополнительное hardware intent само по себе не доказывает Golden equivalence.

## 1. Текущие владельцы: повторное использование, а не замена

| Owner | Точка расширения | Как соединяется |
|---|---|---|
| HybridCPU-Compilers | `HardwareBridge/SourceSnapshot`, `CompilerFacts`, `GoldenOracle` | только исходные byte-pinned software facts и допущенные observations; hardware authority отсутствует |
| Bindings | `IIndependentBindingSourceVerifier`, `HardwareBindingResolver`, `HardwareBindingLockCodec`, `IHardwareBindingEvidenceGate` | re-derive current source/owned closure, manifest, target, затем independent evidence promotion |
| Frontend | `IHardwareFrontend`, `RoslynOwnedBodyClosureAnalyzer`, `RoslynHardwareBodyInspector` | external root selection → bounded `IOperation/CFG` admission → typed `HwDesign` |
| HWIR | `CanonicalHwirCodec`, `BoundedHwirSemanticValidator`, `HwComponent` | единый canonical typed design и stateful semantics с fail-closed validator |
| Passes | `DeterministicHardwarePassExecutor`, `ExternalOptimizationCandidateExecutor` | изменённые artifacts → revalidation и equivalence obligations |
| Backend | `CirctScalarCandidateEmitter`, `CirctCliBackend`, `IHardwareBackend` | настоящий CIRCT candidate с immutable RTL; `Accepted` emitter result ≠ accepted hardware |
| ToolBridge | `IHardwareToolBridge`, `PinnedProcessToolBridge`, `ExternalToolActionPlanner` | общая политика запуска, отдельные проверенные OS-specific containment implementations |
| Verification | `HardwareVerificationLadder`, `IndependentVerificationRunner`, `VerificationMaterial` | независимые Golden/native observers и attestation; не self-proof |
| Orchestration | `HardwareCompilationCoordinator`, `HardwareBuildSession` | **единственный** owner последовательности и статусов, без нового orchestration engine |
| Physical | `IExternalTargetImplementationProvider`, `ExternalTargetDescriptorAdapter` | qualified synthesis/P&R/STA как отдельная target-стадия, без автоматического signoff |
| Publication | `StudioCompilationPublicationService`, `StudioSnapshotPublisher` | atomic immutable candidate/evidence/physical artifacts; Studio только читает |

## 2. Девять межкомпонентных границ, которые требуется закрыть

| Seam | Сейчас | Target producer-to-consumer contract | Packages |
|---|---|---|---|
| S1: Cross-repo assembly | CLI → sibling `HardwareBridge.Hwir.csproj`, reverse path → `CircuitWeave-main` | portable versioned JSON/byte snapshots, opt-in test adapter отдельно; no circular project refs | 01–03 |
| S2: Bridge facts → verified source | `sidecar/v1` unqualified; Core verifier SPI может отказывать без injection | independent read/re-hash exact Csc/source/reference/PE/PDB + primary body closure, current source pin | 03–04,10 |
| S3: Manifest → orchestrator | accepted `Manifest.Bindings.Count == 1`, `BindingLock.Bindings.Count == 1`, kind combinational | multi-binding manifest/lock, workspace, target, stable ordered stage graph, compatible scalar path | 04–05,13 |
| S4: Source → general HWIR | `RoslynHardwareFrontend.Extract` pinned AddWord-only | versioned C# subset, exact-symbol `IOperation/CFG` rule dispatch, negative cases, stateful semantics | 06,13 |
| S5: HWIR → passes → RTL | native scalar CIRCT candidate отдельно; accepted `CirctCliBackend.EmitAsync` refuses | typed validated module → pass journal/revalidation → qualified CIRCT emitted file set in owned workspace | 07–08 |
| S6: Candidate → independent proof | ladder owns stages, but missing actual material/oracle/attestation DI | independent frozen inputs and real simulator/formal, proof scope and signed/verified authority context | 10–12,14 |
| S7: EDA plan → execution | `ExternalToolActionPlanner.ExecuteApprovedAsync` refuses `CW-EXT01-ISOLATION` | approved action digest + real OS isolation / CPU/RSS/process-tree/TOCTOU controls through same bridge | 14 |
| S8: RTL → physical | `DescriptorOnlyTargetImplementationProvider` returns `NotRun`; importer `ReportOnly` | actual pinned FPGA/ASIC netlist/constraints/P&R/STA provenance; separate target qualification | 15–16 |
| S9: Stage outputs → durable publisher | specialized CLI and publication; no universal candidate/physical stage index | artifact DAG/session, candidate visibility without promotion, explicit physical receipt and atomic snapshot | 05,09,12,15 |

`HardwareCompilationCoordinator` currently uses enum ordinals as stage-array indices: **do not insert new enum members in the middle** without a tested migration. `CompileAsync` returns validated design only when promoted; candidate publication must go through `ResearchCandidateAsync` and fail-closed preflight, not fake accepted results.

## 3. Target architecture / state transitions

```text
Read-only Golden + HardwareBridge opt-in capture
     └─ exact hashes / Csc closure / Candidate software facts (unqualified)
          └─ CircuitWeave ingest + independently resolved bindings/lock
               └─ owned Roslyn CFG/effect + HWIR admission [S01..S03]
                    └─ deterministic passes + revalidation [S04]
                         └─ approved CIRCT via IHardwareToolBridge → emitted RTL candidate [S05]
                              ├─ immutable *candidate-only* publisher
                              └─ independent Golden/RTL simulation + SBY/EQY attestations [S06..S07]
                                   └─ P02 evidence gate → *scoped* accepted RTL
                                        └─ approved physical provider [S08]
                                             └─ immutable target report + producer publisher
```

Существующие P08 `CompilationStage` семь стадий не равны восьми Studio stage views. Подготовить версионированный `PipelineStageReceipt`/artifact DAG **внутри Orchestration**, связывающий их без переосмысления статусов. Core owns execution semantics; Studio reads. Предлагаемые поля receipt: schema, build/session, parent receipt digests, stage/profile, exact immutable source/lock/hwir/rtl/target/tools/stimulus hashes, input/output artifact roles, current disposition, reason code, tool audit and independent authority reference (if any). Изменение target/lock/source/tool invalidates descendants. Отдельные trust axes: `candidateIntegrity`, `functionalAcceptance`, `targetObservation`, `physicalSignoff` — успешный этап не повышает остальные.

**Policy profiles**: `candidate` допускает bounded HWIR/SV и публикацию без verified; `accepted-scalar` требует полный заявленный independent ladder; `accepted-stateful` требует temporal/state/memory obligations; `fpga-implementation` требует accepted RTL + отдельные design constraints и реальные reports; `asic-implementation` требует свои corners/PDK/signoff. Никакой обязательный этап не может быть optional путем изменения JSON без policy authority.

## 4. Явные design decisions (ADR кандидаты)

1. **Ownership:** создание session/workspace — Core; исполнение внешних процессов только через существующий ToolBridge и reviewable OS isolation; P02 владеет evidence promotion; физический provider **никогда** не утверждает C# equivalence.
2. **Bridge contract:** read-only software source facts, distinct SourceSnapshotDigest/CompanionSourceInputDigest/PE/PDB hashes; проверка не полагается на sender assertions; chunked manifest для 1k+ source files. Нет расширения простого in-process delegate до arbitrary Golden runner.
3. **No generic C# synthesis claim:** сначала версионированное строгое subset; loops, objects, exceptions, interop, async, mutable heap, temporal effects — только при отдельной семантике и независимых тестах.
4. **Versioning:** новые и legacy scalar schemas сосуществуют через строгие readers; неизвестная версия → `Blocked`; никаких неявных формат-конверсий с изменением authority.
5. **Physical:** отдельное `ReportOnly` и scoped target qualification; FPGA не подразумевает ASIC; DRC/LVS/STA и constraints должны быть target-specific.
6. **No silent native side effects:** approved host action + immutable action digest + pinned binary/distribution/dependencies + resource policy; работа на Windows и Linux возможна через разные реализации **одного** transport contract.
7. **No mutable source tree:** любые outputs только в новом owned workspace/TEMP, Golden исходники хешируются до/после; не запускать непросмотренные MSBuild targets или generated scripts в Golden worktree.

## 5. Порядок релизных ворот (не смешивать с объёмом CPU)

| Gate | Требуется | Не считается достижением |
|---|---|---|
| R0 clean baseline | чистый clone, build/CI `master`, no-Golden-write guard, declared prerequisites | branch-specific workflow PASS вместо mainline |
| R1 genuine candidate | real captured Golden → current source verifier → general bounded HWIR → pinned CIRCT RTL → candidate snapshot | ручной `.sv`, preview digest или только static adapter tests |
| R2 accepted scalar | независимые Golden/RTL observations, mutation, formal/equivalence, authority receipts, P02 gate, stable replay | `ExitCode=0`, fake oracle, `PASS` в JSON |
| R3 sequential slice | clock/reset/stall/state/memory temporal contract + multicycle Golden↔RTL tests | локальный counter без связи с source |
| R4 FPGA | accepted RTL → real Yosys + nextpnr iCE40 with constraints → STA + gate netlist identity | descriptor accepted, synthetic WNS, report-only |
| R5 Processor subsystem | scheduler/SRF/pipeline/retire/trap/replay compositions, 4 SMT, typed lanes, admitted memory | отдельные 12k vectors ALU/slot-facts вместо CPU top |
| R6 ASIC | pinned Sky130 PDK, qualified OpenROAD/OpenSTA, routed outputs, DRC/LVS required checks | FPGA timing или generic synthesized cell count |

R1 и R2 предшествуют R4; R3/R5 можно развивать инкрементально параллельно approved EDA containment. Полный CPU top **остается No-Go**, пока source-derived hardware semantics/clock/memory/retire contracts не замкнуты и не прошли независимую проверку.

## 6. QA, CI и приёмка

- `CI-BASE`: `dotnet restore/build CircuitWeave.slnx`, native inventory, portable paths; исправить `push: main` на актуальный `master` в `net11-scaffold.yml`, `ext-cw15-e2e.yml` и проверить весь список workflows/веток. `cw-p14-cli.yml` push привязан к старой feature branch; запретить «только feature branch» mainline coverage.
- `CI-SOURCE`: fresh exact capture/PE/PDB/reference/SDK/Csc options, primary-owned method body, generated outputs, symbol collision/overload/generics, dirty worktree, symlink/path traversal, in-place edit sentinel.
- `CI-CANDIDATE`: real component pipeline до candidate RTL; wrong target, malformed HWIR, backend mutation, changed RTL bytes, missing tool pin, partial publish rollback.
- `CI-PROOF`: independent oracle vs RTL, formal witness/assumptions/scope, mutation sign/width/reset/latency, stale lock, wrong oracle attestation; `NotRun` не PASS.
- `CI-FPGA`: exact executable pins + constraints + actual synth/P&R/STA; missing tool/PDK → `Blocked/NotRun` (не зеленый «qualifying» gate).
- `CI-ASIC`: separate signoff and library/corner/PDK legal checks; signing/release только утверждённым production authority.
- `CI-INTERCHANGE`: read-only Studio consumer backward compat/schema, missing/corrupt artifact, reproducible publisher + pointer remains prior on failure.

Каждый пакет из [execution ledger](12_CW_INT_Execution_Packages.md) должен добавлять positive, negative, mutation, replay, timeout/cancel, wrong-pin, and permission/platform acceptance при применимости. Для каждого PR: указать source commit, exact artifacts, команду и exit, current owner, scope, evidence, а также статус `NotRun` для реально не исполненного.

## 7. Управление программой

- One package = reviewable PR или серия маленьких PR на тот же ID; каждый PR прикладывает тестовое evidence/No-Go. Не создавать 16 пустых placeholder implementations.
- Любое изменение Core-owned SPI сопровождается отрицательными контрактными тестами и синхронизированным docs-only bridge consumer contract. Cross-repo PR review order: bridge DTO/export → Core reader → Core source verifier → integration CI; compatibility window обязательна.
- DoD каждого пакета: точные изменённые файлы, нет изменений Golden, backward-compatible reject path, clean-host execution, reproducibility и release gate. Если prereq отсутствует — не закрывать задачу.
- Сквозной `NO-GO`: full Processor compilation/physical signoff, пока не доказана единая цепь. Документация отражает будущие работы и не является свидетельством их выполнения.

## 8. Source-anchored entry points

- [P08 orchestration](../../implementation/P08_Orchestration_Acceptance.md), [P06 verification](../../implementation/P06_INDEPENDENT_VERIFICATION.md), [P02 resolver](../../implementation/P02_RESOLVER_EVIDENCE_GATE.md), [P10 ToolBridge](../../implementation/P10_ToolBridge_Security.md).
- [EXT15 E2E (native NO-GO)](../../implementation/EXT15_EndToEnd.md), [EXT11 isolated flow](../../implementation/EXT11_IsolatedFlow.md), [EXT12 target](../../implementation/EXT12_Targets.md), [P16 Processor incomplete](../../implementation/P16_Processor_Traceability_20261114.md).
- [External tools adoption](09_External_Tool_Adoption_2026-11-10.md), [HybridCPU porting matrix](07_HybridCPU_Porting_Matrix.md), [P15 traceability](P15_Traceability.md).

**Этот PR добавляет план, а не native исполнение, RTL proof или physical signoff.**
