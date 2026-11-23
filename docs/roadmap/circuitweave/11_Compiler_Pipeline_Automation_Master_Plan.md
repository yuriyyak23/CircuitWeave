# CircuitWeave — полная автоматизация Golden C# → RTL → Physical Design

**Статус (2026-11-22):** реализация отдельных CW-INT пакетов продолжается. Production handoff HardwareBridge → Core заблокирован.

**Baseline:** `CircuitWeave/master@58a7c44c3353a9c95108192224b5ea190f96464b`, `HybridCPU-Compilers/master@c66d2ec2bb8a06e29ced1d884c98a055054b4a26`, проверено 2026-11-19.  
**Scope:** только существующие production owners CircuitWeave + read-only HardwareBridge. Studio — потребитель, не исполнитель.  
**Execution backlog:** [12_CW_INT_Execution_Packages.md](12_CW_INT_Execution_Packages.md).  
**Machine-readable dependencies:** [CW_INT_Backlog.v1.json](CW_INT_Backlog.v1.json).  
**Cross-repo companion:** [HardwareBridge integration refactoring plan](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/master/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/CircuitWeave_Pipeline_Integration_Plan.md).

## Состояние HardwareBridge → Core на 2026-11-21

На Bridge `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae` слиты PR #41–51. На Core `b5c44685197a40df99a4d48891120b12475c6ca5` слиты staged v2 reader, профиль независимого Csc replay и opt-in композиция CW-R3. Два запуска CI на точном Bridge SHA завершились failure. Windows job обнаружил отсутствующие в checkout контракты software compiler, а Core gate остановился на `UnprotectedMasterRef`. [R0-01](https://github.com/yuriyyak23/HybridCPU-Compilers/actions/runs/44896587044), [HB-INT-06](https://github.com/yuriyyak23/HybridCPU-Compilers/actions/runs/44896587092).

- [ ] **P0 · CW-INT-01/02.** Получить сборки из чистых парных checkout. Восстановить публикацию настоящих `Core/IR/Artifacts` в репозитории компилятора и проверить portable default Bridge без sibling Core. Исправить подтверждённые ошибки Core на зафиксированном SHA и повторить сборку на новом закоммиченном pin.
- [ ] **P0 · CW-INT-03.** Согласовать парные pins и выполнить разрешённый запуск на защищённом `master` с read-only доступом. CW-INT-03 producer-reader workflow по-прежнему закреплён на Bridge `797b6dd4fc1c7a44f958ebb22d43e745d0e6938c`. Для актуальной пары требуются положительный Core receipt и отрицательные проверки altered/stale inputs. [Текущий reader и hosted gate](../../implementation/CW_INT_03_Staged_Bridge_Producer_Parity.md).
- [ ] **P0 · CW-INT-04/05/10.** Зафиксировать фактический Golden Csc в изолированном checkout и связать входы, PE/PDB, MethodDef и факты Companion. Подключить staged reader и независимый профиль Csc v2 к composition root для поддерживаемого среза. Исторический CW-R3 в чистом `b5c4468` принимал один source и одну metadata reference. Рабочие изменения передают independently pinned CscProfile, дополнительные owned bodies и metadata rows в verifier и composition. Критерий закрытия — независимый re-emit из полного набора допустимых входов с отказом при подмене байтов. [CW-INT-10](../../implementation/CW_INT_10_Frozen_Verification_Material.md).
- [ ] **P1 · CW-INT-06/10/11/13.** Выполнить Core-owned source-derived dual-run, native RTL и независимую Golden/RTL проверку для явно поддерживаемого scope. Приёмка stateful Processor требует отдельных контрактов и трасс clock/reset, stall, arbitration, RAM, retire и trap/replay. P16 остаётся `INCOMPLETE`.

### Повторная сверка рабочих байтов

[Машиночитаемая матрица](../../../artifacts/processor-20261114/integration-20261121/integration-matrix.json) связывает CW-INT-01…16, HB-INT-01…06 и 60 legacy projection rows. [Сводка GitHub API](../../../artifacts/processor-20261114/integration-20261121/hosted-evidence.json) фиксирует точные SHA, events и jobs. На Bridge master по-прежнему `protected:false`; разрешённого dispatch и Core receipt нет. Core-side pin `797b6dd4fc1c7a44f958ebb22d43e745d0e6938c` относится к synthetic producer fixture. Его digest совпал с локальной production codec parity на текущих Bridge encoder bytes. Для trusted пары требуется отдельная публикация согласованных чистых SHA и авторизованный dispatch.
Локальный Core Release solution и 18 релевантных managed test executables прошли на точном RC SDK. Независимый staged reader принял synthetic encoder package как candidate. CW-R3 v2 с двумя sources и двумя references дошёл до валидированного HWIR и остановился на предусмотренном отказе native backend `CWO0807`. Altered PE/PDB, wrong MethodDef и ordering отклонены. [Core test evidence](../../../artifacts/processor-20261114/integration-20261121/core-tests/reconciled-results.txt).

Две отдельные exact RC2 Release сборки зафиксировали pinned raw Golden (5 проектов, 1 387 compiler inputs) и captured dirty Model (6 проектов, 1 451 inputs). Сохранились live Golden Csc argv, оригинальные response bytes, options, генераторы, reference pins и PE/PDB/MethodDef metadata. Точный Release Csc replay с закреплённым RC2 runtime воспроизвёл PE/PDB и 50 generated files побайтно для каждого из двух исходных наборов. Открыты production Companion facts и независимая Core квалификация этой полной closure. Отдельный bounded AddWord прошёл native CIRCT/Icarus и независимую finite-vector проверку на Golden PE. Stateful CSR-clear test вновь дал divergence между captured dirty Model и pinned Golden. [Сводка локальных проверок](../../../artifacts/processor-20261114/integration-20261121/README.md).

Фактический AddWord body graph из Golden PE/PDB теперь проходит независимую read-only Core проверку по внешней policy. Сверены два MethodDef, прямой IL-вызов и 15 PDB rows с отдельно хэшированным source. Подмены facts и policy отклоняются. Это candidate-only атрибуция ограниченного CIL-графа, без P02 source admission и trusted handoff. [Матрица проверок](../../../artifacts/processor-20261114/integration-20261121/independent-body-audit/observed-audit-matrix.json).
### Исторические Core build и managed regression TODO

На чистом `git archive b5c4468` команда `dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release -v:q` с SDK `11.0.100` упала с `CS1012` в `RoslynIndependentBindingSourceVerifier.cs:489`. После отдельной правки литерала в TEMP сборка выявила `CS0103` для `HwBindingStatus` в `QualifiedBridgeCandidatePipeline.cs:125`. После обеих правок сборка Release прошла. Результаты относятся к TEMP копии и доступному SDK. До hosted qualification требуется закоммиченный Core pin с исправлениями и проверка на заданном RC SDK.

- [x local / hosted still open] **CW-INT-03 fixture inputs.** Текущие рабочие байты `CircuitWeave.CWINT03.BridgeImport` прошли 61 assertion на SDK `11.0.100`, включая канонический V1, V2 positive/negative gates и read-only 1,200-файловый temp tree; Windows symlink case `NotRun`. [Receipt](../../artifacts/processor-20261114/core-cwint03-fixture-regression-20261122/receipt.json), SHA-256 `3d3e134af0b15b25b033d56a574626a66a794d27d7211a8bdce1a0643409dd95`. Это не устраняет paired pins, hosted trusted reader или semantic admission.
- [x local / hosted RC run still open] **CW-INT-04 host runtime reference budget.** CW-INT-04 текущих рабочих байтов успешно обработал runtime `System.Private.CoreLib` и прошёл V2 re-emission matrix с 129 sources/129 references (включая 128 отдельных references) на SDK `11.0.100`; exact PE/PDB, два roots, P02 lock и reference-order refusal прошли. [Receipt](../../artifacts/processor-20261114/core-csc-profile-capacity-20261122/receipt.json). Это устраняет зафиксированный локальный 16-MiB fixture defect для проверенной среды, но не подтверждает clean hosted заданный RC SDK или Golden closure.
- [x local / hosted still open] **CW-R3.** Текущий CWR3 candidate executable собрался и прошёл synthetic positive/negative composition checks; старый `CS0136` не воспроизводится. Candidate RTL намеренно остановлен на `CWO0807`; independent verification/promotion `NotRun`. [Receipt](../../artifacts/processor-20261114/core-cwr3-composition-regression-20261122/receipt.json). Не hardware qualification.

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

Текущее локальное свидетельство 2026-11-22: generic `AndNot64` AST projection → typed HWIR → CIRCT/Icarus совпал с закреплённым Golden PE на 8 292 конечных входах; mutation обнаружена. [Receipt](../../artifacts/processor-20261114/integration-20261121/and-not-generic/receipt.json). Independent source admission и полный домен не квалифицированы; M2 и Processor остаются открыты.

Локальная SAT-проверка `AndNot64` доказала эквивалентность RTL и отдельной source-derived формулы на двухзначном 64-битном домене ([receipt](../../artifacts/processor-20261114/integration-20261121/and-not-formal/receipt.json)); сравнение с исполняемой Golden PE и admission остаются ограниченными.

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

### 2026-11-22 — capture root separation and repeat replay

The candidate full-closure join previously accepted the same directory for capture and replay and counted its bytes twice. It now rejects equal or lexically nested sealed, raw and replay roots, including a drive root; linked path components are rejected separately. The final targeted build and positive/14 negative cases are in Core `artifacts/processor-20261114/csc-full-closure-roots-20261122-final/negative-cases.json`. Root separation does not establish physical independence, execution, provenance, atomicity or admission.

An isolated replay followed by the same Csc invocation at the same cwd, response and output paths produced matching PE, PDB, refout and all 50 generated files; `artifacts/processor-20261114/replay-cause-20261122/repeat-comparison.json` records the comparison. This does not identify the cause of the captured PE/PDB mismatch. The V2 Csc profile is passed through composition in the current sources and accepts up to 2048 source paths and 2048 reference paths; the captured closure's 1191 Csc sources and 887 references are within those count limits. The profile still rejects analyzer paths, generator paths and generated-source paths, so the captured compiler invocation cannot yet be independently re-emitted through this profile. Full independent handoff remains open.
# 2026-11-22 evidence update — Bridge Csc sidecar

Local synthetic producer→independent-Core transport is now exercised through `CscClosureProfileV1.Audit` in the disposable Core reader host. Receipt: `artifacts/processor-20261114/csc-profile-sidecar-fixture-20261122/receipt.json`. Result is `CandidateOnly` (1 command, 5 files, 1 generated row); altered sidecar bytes fail the external profile SHA pin. This does not establish Csc execution/provenance/admission, is not Golden evidence, and is not yet CW-R3 composition evidence. Hosted clean-pin replay, semantic sidecar negatives, trust receipt and Processor/stateful acceptance remain open.

**Follow-up:** the sidecar audit is now a required CW-R3 composition input and is repeated before publication. A separate fixture receipt records the CLI's `CandidateOnly` sidecar result and refusal of absent or rehashed false claims: `artifacts/processor-20261114/cwr3-closure-sidecar-20261122/receipt.json`. This supersedes only the earlier “not yet CW-R3 composition evidence” clause for the local synthetic path. Production Golden capture, full-profile admission, hosted trust, and hardware verification remain open.

Pinned Golden follow-up (2026-11-22): the fixed Golden commit compiled successfully from a clean TEMP clone under the exact RC2 SDK, with five live successful MSBuild Csc task events. The main project event recorded 1,104 source args, 180 references and 10 analyzer switches. Evidence: artifacts/processor-20261114/golden-pinned-csc-task-capture-20261122/receipt.json. This is unqualified task-level software observation, not an OS execution witness, independent Core handoff, or hardware verification. Golden byte closure, trusted receipt, and stateful Processor acceptance remain open.

Windows task-command projection follow-up (2026-11-22): the fixed Golden task event set now has an externally SHA-pinned Windows token projection. Main project token kinds: 1,104 sources, 180 references, 10 analyzers, 2 analyzer configs, 3 embedded inputs. Evidence: artifacts/processor-20261114/golden-pinned-csc-task-capture-20261122/projection-receipt.json. The task command is not process argv; cwd and input reads remain unobserved, so independent Core closure admission is still open.

Bridge portable-build follow-up (2026-11-22): a Release Rebuild of the current portable default succeeded with zero warnings/errors on the pinned RC2 SDK; explicit legacy opt-in with an empty SDK pin was refused as HBINT0104 WrongSdk. Evidence: artifacts/processor-20261114/hb-p0-portable-sdkguard-20261122/receipt.json. This is a local Bridge project check, not a hosted or Core trust gate.

Hosted evidence refresh (2026-11-22): public Bridge runs 44896587044 (e0fdfde…, R0 Companion) and 44896579817 (66e7455…, HB-INT-06) both concluded failure. The latter annotations report UnprotectedMasterRef and absent tracked compiler contract types; detailed logs were not available to this review. Exact metadata and artifact digests: artifacts/processor-20261114/hosted-ci-recheck-20261122/runs.json. Neither run covers current unpushed local changes. Required owner action: publish the compiler contracts in the Core-owned allowed tree; after that rerun clean exact-pinned CI and obtain a positive trusted handoff.

Bridge legacy opt-in follow-up (2026-11-22): `EnableBridgeHwirLegacyFixtures=true` Release Rebuild passed against a clean TEMP Core clone at `714e5c939bb1817481cf4970e3e343aa92bfa23b` on available SDK `11.0.100` (exit 0, 1,021 warnings, 0 errors); wrong pin `9.0.321` was refused with `HBINT0104 WrongSdk`. [Receipt](../../artifacts/processor-20261114/bridge-optin-current-core-20261122/receipt.json). This is local dirty-Bridge evidence and does not satisfy the required RC2 SDK, hosted exact-SHA matrix, Companion qualification, or trust gate.

R0-01 recheck (2026-11-22): clean tracked export of the full compiler subtree plus `HybridCPU_Platform.Contracts` at Bridge HEAD `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae` has zero tracked files under `Core/IR/Artifacts`; `.gitignore:64` excludes `artifacts/`. Companion Debug and Release each fail with 20 errors, including the missing `HybridCPU.Compiler.Core.IR.Artifacts` namespace and software compiler contract types. [Receipt](../../artifacts/processor-20261114/bridge-r0-complete-deps-probe-20261122/receipt.json), receipt SHA-256 `350bd9f3d87bee1032259407101e82698fdb140334e02939bd3d2ac80e3eb374`. Available SDK was `11.0.100`, not pinned RC2. Resolution requires the software compiler owner to publish authentic tracked contracts and fix the excluded path, followed by clean RC2 Debug/Release and no-write qualification; Bridge must not invent these contracts.

Current Core targeted regression (2026-11-23): on clean clone of HEAD `714e5c939bb1817481cf4970e3e343aa92bfa23b`, `CircuitWeave.CWINT04.RoslynSource` passed 187 synthetic profile/re-emission checks (129 sources, 129 references, two roots), and `CircuitWeave.CWR3.QualifiedCandidate` exited 0 with synthetic refusal/composition checks. [Receipt](../../artifacts/processor-20261114/core-current-csc-cwr3-20261123/receipt.json), SHA-256 `3203806b41c2e6e89ed6ae1bea7a0aa84af5382714e87cbdc80f1e84039fd3f7`. SDK was `11.0.100`; CW-R3 explicitly reports native CIRCT, Golden attestation and P06 acceptance NotRun, and no RTL verification is claimed.

Hosted status refresh (2026-11-23): Bridge remote master `0d18ae1acc34a582cc8c3b93d01394bc68f598b1` is one commit after local `e0fdfde`; the commit removes 142 `TempEnv` files (21,921 deletions), all outside the authorized subtree. GitHub reports the branch is unprotected. The newest three visible workflow runs are historical failures on `e0fdfde` and `66e7455`, with no run on the remote head. Core Actions API returned 404 and Core `ls-remote` did not return within 30.2 seconds; Core remote remains unconfirmed. [Run/job snapshot](../../artifacts/processor-20261114/hosted-ci-recheck-20261123/runs.json), SHA-256 `47b2ed64061ad615d3660865d29c03529e10b41708424ee8b8596e7e2c8c1627`. These metadata do not qualify local dirty bytes.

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

### 2026-11-22 — bounded Roslyn profile cardinality

Core V2 now accepts up to 2,048 source paths, 2,048 reference paths and 4,096 ordered Csc arguments, retaining the existing aggregate source/reference byte ceilings and exact option allowlist. The CW-INT-04 synthetic executable passed 187 checks, independently re-emitting exact PE/PDB bytes and passing P02 resolution/locking for two roots from a 129-source/129-reference profile; reordered references were refused. Emitted PE/PDB hashes: `8f21608896927f80c2a7c4a31ecd80e6eb567b25f38ad4334015faa49640e456` / `20ca0ab14bbb3812fa37a340d9a9084e2d723f0c137d4ec4db0ef1c67d3ca529`. Evidence: `artifacts/processor-20261114/core-csc-profile-capacity-20261122/receipt.json`, SHA-256 `5417b3b2b390118c006da0658467c9d5d0cbee1d3b8085daebe0fc896363ec70`. Analyzer/generator/generated-source inputs remain rejected, so full Golden replay/admission is still blocked.

The CW-R3 candidate composition regression also passed (exit 0) after this change. Its staged Csc closure profile is `CandidateOnly`, and tampered pins/options/bytes remain refused. The synthetic backend is deliberately rejected at RTL emission (`CWO0807`); independent verification and promotion are `NotRun`. [Receipt](../../artifacts/processor-20261114/core-cwr3-composition-regression-20261122/receipt.json), SHA-256 `bce8ad66e9e014aeaae19eecc332acd468d46d8fb72993f92fdf82a2add1f6f4`. This is a regression result, not HWIR/RTL or trust qualification.

Hosted evidence refresh: Core local master moved to `714e5c939bb1817481cf4970e3e343aa92bfa23b` (parent `0fff6850b83991fa423f72b0616f67804e41130e`), two commits ahead of last observed remote `90df71728ba84fe008f3755cf6e64aa818914202`. A fresh `git ls-remote` attempt hung and was interrupted, and the Actions API returned 404; current remote Core tip and hosted run evidence are unconfirmed. Current backlog/master-plan docs remain dirty. Bridge remote `master` was observed at `0d18ae1acc34a582cc8c3b93d01394bc68f598b1`, one commit ahead of local `e0fdfde`; compare showed only `TempEnv` removals outside the permitted subtree and zero Actions runs for that tip. The latest relevant `e0fdfde` push runs remain failures: HB-INT-06 `44896587092` and R0-01 `44896587044`. Their step summaries and 403 job-log access are recorded in `CW_INT_Backlog.v1.json`. Do not infer hosted success for local bytes.

### 2026-11-22 — Csc source bytes reconstructed from process reads

The exact main response file names 1,104 distinct `.cs` inputs. A bounded audit of the Csc process/thread tree (`PID 676`, 67 trace files) reconstructed complete `read`/`pread64` buffers for all 1,104 paths: 8,978,960 bytes total. Each reconstructed digest matches the corresponding post-build byte in the clean pinned clone. The normalized response-file source path set equals the captured manifest set (1,104/1,104); the source archive and 67-thread trace archive were independently rechecked. [Receipt, source manifest, raw traces, reconstructed source archive, and validation](../../../artifacts/processor-20261114/golden-linux-csc-source-read-observation-20261122/receipt.json).

This is still unqualified Linux evidence. It does not capture/reference-hash the 180 references, analyzers/configs, embedded inputs, or in-memory analyzer/generator outputs, and it is not a Core independent admission or trusted handoff. Windows production execution and all hardware/Processor gates remain open.

### 2026-11-22 — Generated-output replay join candidate

Core `CscFullClosureCandidate` joined the pinned Csc preflight/inventory/generated-set/response with the isolated replay receipt and rehashed 50 generated files (583,941 bytes) across sealed, raw capture and replay roots. Build succeeded and 14 negative mutations were refused. [Candidate run evidence](../../../artifacts/processor-20261114/csc-full-closure-candidate-20261122-current/receipt.json). This narrows generated-output byte-identity uncertainty but does not establish complete input closure, analyzer execution or ownership, receipt authenticity, historical execution, independent Core admission, or trusted handoff. Result remains `CandidateOnly`.

### 2026-11-22 — Isolated Csc replay receipt recheck

The bounded Core verifier accepted the current replay receipt and rehashed 1,296 declared and 1,299 clone input paths, including 191 external-input digests unchanged before/after the recorded replay; it also verified PE/PDB/refout and 50 generated outputs. Build passed; eight negative cases rejected. [Receipt](../../../artifacts/processor-20261114/csc-replay-receipt-verifier-20261122-current/receipt.json). This is a current-byte recheck of an existing replay receipt, not an invocation of Csc or authenticated provenance. Analyzer side effects, original execution and trusted admission remain unestablished.

### 2026-11-22 — Windows task observation and cross-runtime source/IL comparison

The pinned Golden Windows Release build succeeded; five Csc task events succeeded and tracked tree hash remained `243a67c8ef462c1da2d1f06df9bee2c31508cb40`. The main command projection has 1,104 source, 180 reference, 10 analyzer, 2 analyzer-config and 3 embedded arguments, with no response-file token. Windows/Linux source path sets match; 1,102 source bytes match exactly and two generated sources differ only by CRLF/LF. All normalized source text matches. A same-commit Linux rebuild passed. PEReader found 30,561 matching method keys, raw signature blobs, raw IL byte streams, and method/implementation flags. Custom attributes, body headers, local signatures, exception regions, type/assembly metadata, and full PE/PDB semantics were not compared. [Windows/software parity receipt](../../../artifacts/processor-20261114/golden-windows-csc-task-observation-20261122/attempt-03/receipt.json).

Full PE/PDB bytes and SDK Csc DLL hashes differ. This remains task-level unqualified evidence: no Windows process/read-buffer witness, no Csc cwd, no complete Windows external-input byte package, no trusted admission, and no hardware/Processor equivalence.

### 2026-11-22 — Windows Csc OS-process observation

The local Windows run now has an OS-process observation in addition to the prior MSBuild task projection: five `csc.exe` processes, five captured response files, five successful task events, build exit 0, pinned Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`, tracked tree unchanged. Evidence remains `ObservedLocalUnqualified`; sampled WMI can miss short-lived processes, response bytes are not read-buffer evidence, and full input closure, trusted handoff, independent Core admission and hardware/Processor verification are still open; Csc read buffers remain unobserved. See the current receipt and hashes in `CW_INT_Backlog.v1.json` → `currentExecutionEvidence.latestLocalObservation.windowsCscTaskObservation.windowsCscProcessCapture`.

### 2026-11-22 — Linux Csc non-source input read buffers

Extended the existing pinned Linux Csc thread-trace reconstruction using the exact main response (`0c4cae5a…d0d17b74`) and trace archive. The response parser identified 196 distinct non-source filesystem inputs; all 196 were observed opened in the 67-thread Csc trace tree. Full `read`/`pread64` buffers matched post-build pinned bytes for 180 inputs totaling 5,338,258 bytes: 178 references, one analyzer config, and one embedded generated source. The other 16 were incomplete: all 10 analyzers, one analyzer config, two embedded sources, two references, and SourceLink. [Receipt, detailed audit and captured bytes](../../artifacts/processor-20261114/golden-linux-csc-input-read-closure-20261122/receipt.json).

This advances but does not close compiler-input evidence. Analyzer DLLs and remaining inputs were not fully reconstructed from read buffers; mapped or truncated content is not claimed. No generator side-effect closure, Windows parity for reads, independent Core admission, trusted handoff, or hardware/Processor result is established.

Verifier `verify-closure-capture.ps1` passed 207 checks over pinned identity, response/trace hashes, all 196 current input paths, the 180 staged read captures and receipt-pinned artifact files; see `verification.json`.

### 2026-11-22 — Linux Csc analyzer mapping observation

A fresh clean pinned Golden Linux Release build succeeded (Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`, tree `243a67c8ef462c1da2d1f06df9bee2c31508cb40`, Ubuntu WSL SDK `11.0.100-rc.2.26504.105`), with five successful Csc tasks and unchanged tracked state. The 196 input paths in the retained-response/current-task crosswalk were all opened. Read buffers for 186 inputs / 6,802,994 bytes matched pinned post-build bytes (all 180 references, three embeds, two analyzer configs, SourceLink). Each of 10 analyzer DLLs had a successful full-length offset-zero `PROT_READ` mapping; mapping does not prove contents/page faults, and no analyzer read buffer is complete. The original current response was subsequently reconstructed from 33 `pread64` buffers (124,246 bytes, SHA-256 `0c4cae5ac1aca2cdb6b6df1c7e7ab55fe98a773927760b568c563db3d0d17b74`); exact ordered task arguments and the 196-path open set match. [Response capture](../../../artifacts/processor-20261114/golden-linux-csc-response-read-capture-20261122/receipt.json), receipt SHA-256 `611ef88544589e016dd7a2ae00a7fcf592ff62c08a7ce7516fb122b36fe8c10a`. Parent mmap receipt: [capture](../../../artifacts/processor-20261114/golden-linux-csc-input-mmap-observation-20261122/receipt.json), SHA-256 `a2a995888080e1351e44fed6102d38f4d7eb06f2bdd6c819fe415c576d3200d9`; verifier passed 218 checks. Linux-only unqualified evidence; analyzer side effects, Windows read parity, Core admission, trust and hardware/Processor acceptance remain open.

### 2026-11-22 — analyzer file image snapshot

Ten analyzer DLL images from the pinned Linux Csc PID 705 mmap paths were copied to `artifacts/processor-20261114/golden-linux-csc-analyzer-images-20261122/`. Each image matches the post-build path SHA in the mmap report; the dedicated verifier cross-checks report order, path, size and hash and passes 10/10. Receipt SHA-256 `c3b4a3527b24cd686d560a7a665e8fc08f8d4cad884b31e6efe2e68af95fe859`. The copies do not prove mmap page faults, analyzer outputs or side-effect closure; independent admission and trust remain open.


### 2026-11-22 — Bridge fixture regression and Windows response crosswalk

The current authorized Bridge worktree passed `python -m unittest discover -s HWIR/EvaluatedProjectGraph -p 'test_*.py' -v`: 148 tests, 6 platform-dependent symlink skips, exit 0 on Bridge HEAD `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae`. The pinned log SHA-256 is `4ad9b67fe605abe068becb431fc1df2de405962ee1cde54507f33a7969682ca4`; receipt SHA-256 is `d7c868f28cd78065af230066975d03bdfdd5f8741d0a9117f1035a8399cb24c3`. The test scope is fixture-only, including synthetic 1,001-source transport bounds. Windows attempt-05 independently crosswalks five successful task events to five sampled Csc PIDs and five copied response files, with five ordered-argument matches; copied files do not prove compiler consumption. A Windows response-bundle adapter, complete Windows read evidence, Core admission/trust, and processor hardware qualification remain open.


### 2026-11-22 — local CW-INT-01 regression

Command `python -m unittest discover -s tests/CircuitWeave.CWINT01.CI -p 'test_*.py' -v` on local Core HEAD `714e5c939bb1817481cf4970e3e343aa92bfa23b` passed 24 tests with 2 platform-dependent symlink skips under Python 3.15.2. Local only; master branch protection and hosted clean-checkout qualification remain unconfirmed.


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

### Integration evidence refresh — 2026-11-23

Exact pinned RC2 local Bridge opt-in now passes against clean Core clone `714e5c939bb1817481cf4970e3e343aa92bfa23b` (exit 0, 0 errors, 1,021 warnings). Evidence: `artifacts/processor-20261114/bridge-optin-rc2-20261123/receipt.json`. This closes only the local SDK-pin compile check. Integration remains INCOMPLETE: R0 tracked compiler contracts are absent; hosted protected-ref/trusted receipt, approved Golden selectors, independent V2 import, source-scoped HWIR/RTL, and stateful replay remain unproven. See additive `recheck20261123` in the integration matrix.

### CW-INT-03/04/R3 pinned-SDK recheck — 2026-11-23

Using SDK `11.0.100-rc.2.26504.105`, CW-INT-04 passed 187 synthetic checks, CW-INT-03 passed 61 synthetic assertions, and CW-R3 composition fixtures returned exit 0. Receipt: `artifacts/processor-20261114/core-handoff-recheck-20261123/rc2/receipt.json`. CW-R3 status remains CandidateOnly/NotEstablished/NotAdmitted and native CIRCT/Golden admission remain NotRun; the integration matrix remains INCOMPLETE.

### Golden compiler-input closure recheck — 2026-11-23

Independent Core-side byte rehash passed against the retained HB-INT-02 pins: 2,218 entries / 86,594,404 bytes, 2,241 chunks and all five argv hashes; wrong-index-pin negative refused. The observed primary Csc includes 1,104 source operands, 180 references, 10 analyzer operands, two analyzer-config operands and three embedded inputs. Across the captured graph are 50 analyzer binaries (42,682,720 bytes) and 50 generated-source snapshots (583,941 bytes). Current profile V2 refuses those analyzers/generator paths and the actual additional Csc switches. Receipt `artifacts/processor-20261114/golden-csc-inputs-recheck-20261123/receipt.json`; this remains byte consistency, not consumed-buffer, root-policy, Core-import or hardware proof.

### Roslyn captured-byte SourceText API subcheck — 2026-11-23

Using SDK `11.0.100-rc.2.26504.105`, direct `SourceText.From(byte[], length, UTF8, Sha256, throwIfBinaryDetected:true, canBeEmbedded:true)` preserved the indexed SHA-256 and allowed `EmbeddedText.FromSource` for all 15 actual embedded rows (7,733 bytes; zero mismatches). The API log is `CircuitWeave-main/artifacts/processor-20261114/golden-csc-inputs-recheck-20261123/sourcetext-embedded-api-probe.log`, SHA-256 `d6a536a372825c3f0aa8bb147478b30b842649502a30b4581998e75df5bee78a`. This corrects the earlier probe failure mode; it does not qualify a full replay. The next required evidence is an isolated Roslyn replay from captured byte operands with the actual generator-output ordering independently established, exact PE/PDB comparison, and no use of the Golden PDB as an ordering oracle. Integration remains INCOMPLETE.

### Bridge producer mutation suite — 2026-11-23

On dirty Bridge worktree at `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae`, `python -m unittest discover -s HWIR/EvaluatedProjectGraph -p 'test_*.py' -v` passed 177 tests with 12 platform-dependent skips (exit 0; 196.549 s). [Receipt](../../../artifacts/processor-20261114/bridge-producer-suite-20261123.receipt.json), SHA-256 `070ca3cbc4b17d9453f565a07f6ee47c6081ac4a284b0e13a93011c2fdd121eb`; [log](../../../artifacts/processor-20261114/bridge-producer-suite-20261123.log), SHA-256 `f61a2e568dcf94c807b6c533eb4a8afd6ce4bc749e4619666baa11fad05ec318`. This exercises Bridge producer/synthetic fixture refusal paths only. R1-01 task-execution attestation, owner-approved roots, trusted Core admission, hosted CI and hardware verification remain open.

### Portable default and current pinned opt-in build — 2026-11-23

With SDK `11.0.100-rc.2.26504.105`, the default `HardwareBridge.Hwir.csproj` Release build passed with zero warnings/errors; evaluated `ProjectReference` items were empty. Explicit legacy-fixture opt-in rebuilt successfully against a clean TEMP clone of current Core `65c3b961c084039f43b5dc1a9df158d99d2b5844` (zero errors, 1,021 XML documentation warnings). A deliberately wrong Core SHA was refused with `HBINT0103 WrongCoreRevision` (exit 1). [Receipt and logs](../../../artifacts/processor-20261114/bridge-build-recheck-20261123/receipt.json), receipt SHA-256 `95f33e41f39aede16e2894d2cf70ff3e83f6d619b79f6f090d79f220e7f9f98a`. This validates local build isolation and pin guard behavior only; companion compiler contracts, trusted Core admission and Processor hardware remain open.

### R0 Companion tracked-contract recheck — exact pinned SDK, 2026-11-23

A clean TEMP clone of the tracked parent repository at `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae` was checked with SDK `11.0.100-rc.2.26504.105`. `git ls-files Compilers/HybridCPU_Compiler/Core/IR/Artifacts/**` returned zero files; `git check-ignore -v` attributes `CompilerEmissionPackage.cs` to root `.gitignore:64` (`artifacts/`). `HardwareBridge.Companion.csproj` failed Debug and Release with 20 compiler errors in each configuration for missing `HybridCPU.Compiler.Core.IR.Artifacts` and associated contracts. [Proof, logs, and receipt](../../../artifacts/processor-20261114/bridge-r0-current-tracked-recheck-20261123/receipt.json), SHA-256 `2c5d3a60454a5ebfbe3847379a2b00820d5a9b7e2f088a5a9f0b39de5300a26c`. Resolution owner: Core compiler owner must publish the complete compatible artifact/sideband/descriptor/typed-slot/evidence contract set as tracked files in an allowed Core-owned location. Then rerun clean pinned Companion Debug/Release and independent handoff. This is an owner blocker; no ignored file was copied into the clone and no out-of-scope path was edited.

### Full Golden Roslyn replay differential — 2026-11-23

An isolated Core-side Roslyn API replay consumed the pinned capture rows: 1,104 source operands, 180 reference byte images and 50 generated-source snapshots. Direct byte `SourceText` construction reproduced all 1,154 PDB document paths and SHA-256 values; adding captured generator snapshots as embedded text reproduced all 53 decompressed EmbeddedSource payloads. The captured logical generator-row order does not match PDB document order. A diagnostic variant used actual Golden PDB ordering, and a second diagnostic injected VERSIONINFO `.res` extracted from the actual PE. Neither variant matched full PE/PDB hashes. With the output-derived resource the `.rsrc` section matched exactly, while `.text` still differed; method IL bodies matched, but the native PDB id/hash still differed. These two oracle-guided inputs make the runs diagnostic only. [Receipt/report/harness and logs](../../../artifacts/processor-20261114/golden-full-replay-diagnostic-v4-20261123/receipt.json), receipt SHA-256 `2ddd023fa84f47adc6b8174f70f92faa900da545c71ace8adca190d22ad79290`. Resolved local substep: an independent generator-driver witness now derives and byte/order-checks all 50 outputs and their order. Remaining: bind MSBuild-generated VERSIONINFO/native-resource bytes to the actual Csc task or postprocessor and close the full PDB serialization comparison. No profile widening or PE/PDB equivalence is claimed; integration remains INCOMPLETE.


### Independent Roslyn generator-driver witness — 2026-11-23

Executed all 10 generators from the captured primary Csc analyzer binaries using the pinned RC2 Roslyn APIs, 1,104 captured source operands, 180 metadata images and two analyzer configs. The driver emitted 50 sources without load or generator diagnostics; each captured text matched exactly after stripping only the captured UTF-8 BOM, and the independently produced order matched the 50 Golden PDB document paths. The PDB was read only as a comparison oracle; no PDB ordering was fed into the driver. [Harness, log and receipt](../../../artifacts/processor-20261114/golden-generator-driver-witness-20261123/receipt.json), receipt SHA-256 `ed855b014a1b964fd50a4215e389af1180d780edda672e78b2ec8fa8ffb47703`. This closes the local generator-output/order witness only. It does not prove production Csc execution, capture completeness/ownership, trusted Core admission, or full PE/PDB equivalence. Next: bind the actual VERSIONINFO/native resource bytes to the observed Csc task/postprocessor, then continue the PE/PDB differential and independent handoff. Integration remains INCOMPLETE.


### Historical generator-derived-order differential (superseded below) — 2026-11-23

The full replay was rerun with all 50 generated-source rows ordered from the independent pinned-analyzer GeneratorDriver manifest, without feeding PDB order into that mode. The emitted PDB document order matched all 1,154 Golden document paths, and PE/PDB hashes matched the separate PDB-guided diagnostic output (`861292cb…` / `1319ba65…`) byte-for-byte. Against Golden PE/PDB, hashes still differ (`1ed30367…` / `164f6a91…`). This run supplied no Win32 VERSIONINFO resource and remains diagnostic. [Harness, manifest, log and receipt](../../../artifacts/processor-20261114/golden-generator-order-replay-20261123/receipt.json), receipt SHA-256 `21bb9bf5f1a5fa9f5d67eb6a487fe6e6f0726dfb8b3bc2d5094ab5db3adcb95d`. Next: capture and bind the exact resource bytes to observed MSBuild/Csc execution, then continue PE/PDB differential and independent Core admission. Integration remains INCOMPLETE.


### Historical captured-metadata VERSIONINFO differential (superseded below) — 2026-11-23

Historical replay-delta analysis (superseded 2026-11-23): pinned Roslyn synthesized VERSIONINFO from captured compilation metadata. The original differential and semantic comparison remain linked in the execution package; the exact replay below resolves the generated document-checksum mismatch.

### Exact local Roslyn replay update — 2026-11-23

Pinned Roslyn GeneratorDriver independently emitted the 50 generated sources/order from captured analyzers. Applying the captured `/checksumalgorithm:SHA256` to each generated `SourceText` produced exact Golden PE/PDB bytes from the retained input capture. See `artifacts/processor-20261114/golden-generator-direct-source-checksum-replay-20261123/receipt.json`. This closes local deterministic replay parity only. Original Csc reads, capture completeness, Core import/admission, hosted trust and Processor RTL/cycle qualification remain open; integration is INCOMPLETE.
# 2026-11-23 exact captured Roslyn replay update

The CW-INT-04 local replay now matches the pinned Golden PE/PDB byte-for-byte from the retained capture using pinned Roslyn `11.0.100-rc.2.26504.105`. The captured analyzer generators independently derive all 50 generated texts/order; applying the captured primary Csc SHA-256 source-checksum option resolves the final PDB document/EmbeddedSource delta. Evidence: `artifacts/processor-20261114/golden-generator-direct-source-checksum-replay-20261123/receipt.json`. This updates the local replay milestone only. Original Csc read attestation, owner-approved roots, complete tracked compiler contracts, protected trusted handoff, hosted no-write, independent Core admission, and Processor RTL/cycle qualification remain open; overall integration is INCOMPLETE.

### Processor combinational helper scope — SignExtendWord

Pinned Golden MethodDef `0x0600180d` matched the candidate RTL's sign-extension expression over all `2^32` UInt32 inputs (zero mismatches); at `0x80000000` the zero-extension alternative differs. The candidate was produced at Core HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`. [Evidence](../../artifacts/processor-20261114/integration-20261121/sign-extend-full-domain-20261123/receipt.json), SHA-256 `96356ace545662e1816b2fd72d25909ea091e7d1d302bc47a12a420408055280`. Existing native RTL comparison remains 196,608 finite cases and contains the actual RTL mutant result. Source admission, Studio load, all-domain RTL execution and Processor/stateful scope remain open.

The bounded projection was rerun on current Core HEAD `9d0b4b9f50ab30bba3bea5eb2d59a4509cf0f435` and remained `Admitted`; HWIR/MLIR/vector outputs match the older projection byte-for-byte. [Receipt](../../artifacts/processor-20261114/integration-20261121/sign-extend-generic-current-core-20261123/receipt.json), SHA-256 `2a303689fe98b25e4657f099b3bc5c0e44b74bb2e90a663f886ad13928cc6d2f`. CIRCT was not rerun, and this method projection is not full Bridge/Csc source admission.

### Current Bridge build recheck against current Core — 2026-11-23

A fresh clean clone of Core HEAD `9d0b4b9f50ab30bba3bea5eb2d59a4509cf0f435` passed Release build for Frontend.Roslyn and the current dirty Bridge HWIR working bytes passed both portable-default and explicit pinned opt-in builds on SDK `11.0.100`. Evaluated portable default has zero ProjectReferences; wrong SDK pin `9.0.321` is refused as `HBINT0104 WrongSdk`. Receipt: `artifacts/processor-20261114/bridge-build-current-core-20261123/receipt.json`, SHA-256 `9dd5363e27957dcdf048a26ddc341e49ef2b1d1387294d91985cd574890f1f2a`. This is local qualification only. The Bridge HEAD is not a published reviewed pin, and hosted CI/trusted import remain unconfirmed; R0 and overall integration remain open.


### CW-INT-14 local Linux isolation mechanism — 2026-11-23

Ubuntu 26.04 WSL2 probe with bubblewrap 0.11.1 passed a Python adversarial fixture in user/PID/network/IPC/UTS/mount namespaces, UID 65534, zero effective capabilities, closed host mounts, read-only input, and declared output-only persistence. cgroup v2 CPU (20%), memory (128 MiB), and PID (12) limits were observed; a 512 MiB allocation was killed and a fork probe stopped at nine children. Evidence: `../../../artifacts/processor-20261114/cw-int14-bwrap-probe-20261123/receipt.json` (SHA-256 `e422608eef895b861fd011c6326ae6c3dc771fae6bcefbb54421abe291eaf30c`). This is mechanism-only evidence: no Core ToolBridge integration, Roslyn generator, Windows isolation, or hosted run. CW-INT-14 remains Open.


### CW-INT-14 Roslyn generator sandbox fixture — 2026-11-23

The local WSL2 isolation probe now runs an actual Roslyn `GeneratorDriver` and a hostile C# generator under bubblewrap plus cgroup v2. The exact generator byte array is SHA-256 checked against the fixture pin and passed to `Assembly.Load(byte[])`; two positive runs produced byte-identical output. Wrong/altered generator pins and altered AdditionalText refuse; managed memory, CPU-timeout and process-limit attacks are contained. Receipt: `../../../artifacts/processor-20261114/roslyn-generator-isolation-20261123/receipt.json` (SHA-256 `451a55035e5132687bd798993e1eb394e3080e1a97eda429c93930b847f9b17e`). This remains fixture-level evidence: Core ToolBridge is not integrated, and no production Csc profile, Bridge package, Windows/hosted run or trusted Core receipt was exercised. CW-INT-14 remains Open; overall integration remains INCOMPLETE.

Follow-up source audit found no safe direct launch seam for generators in Core.
EXT01 binds absolute workspace paths and still refuses after approved
preflight; `IHardwareToolBridge` has no sandbox contract or isolation receipt.
Keep the refusal. The next code slice is a separate Core-owned Roslyn replay
contract over frozen bytes and exact toolchain/runtime pins, backed by an
OS-specific sandbox host, bounded outputs, and validated isolation receipt.
Required controls and negative cases are in
`docs/implementation/CW_INT_14_Approved_Isolation_Audit.md`. Fixture evidence
does not close CW-INT-14, Core admission, or R0-R3.

The immutable request/result API is now implemented in
`src/CircuitWeave.RoslynSandbox` and its 22-assertion contract suite passed on
Windows and WSL2; receipt:
`artifacts/processor-20261114/roslyn-sandbox-contract-20261123/receipt.json`,
SHA-256 `2e1c3c754891063881ef3cd8e91807863c9fb3920109cefe119e55de55c64849`.
The follow-on Core-owned Linux process host passed root-WSL containment checks,
including cancellation cleanup. An adversarial fixture then forged a valid
worker-output frame and exited before `GeneratorDriver` completed; the current
host accepted the frame. Evidence and pins:
`artifacts/processor-20261114/roslyn-sandbox-linux-host-20261123/receipt.json`.
The receipt cannot attest execution. The host remains unintegrated with
EXT01/Csc composition and unqualified on unprivileged/hosted/Windows hosts;
generator output is not admitted. Keep CW-INT-14 and CW-INT-03 open.

### 2026-11-23 — exact raw Bridge Csc capture byte import

Core's `HardwareBridgeCscCaptureImporterV2` independently consumed the exact
Golden raw capture (index SHA-256
`6cb4dc2e4fb15cebb8a3a629ec6521c5535423c9970ea88fe34f7fccdfda6f4e`, capture
root `0046f8dde1a242beb95e2c587c4f7d96e54ee20b17d2b33ae9d9415bddc271dc`). It
recomputed five command argv hashes and all 2,241 chunk / 2,218 input hashes,
then rechecked current bytes. Four negative pin/schema/chunk cases refused.
Receipt:
`artifacts/processor-20261114/csc-capture-core-import-20261123/receipt.json`
(SHA-256 `ff84e8c7f41f5a613e2f6d6cd911d10361b5db87683e7c2b8773c3370d5d6dba`).
This is `UnqualifiedByteInventory` only. It supplies no owner-approved
Processor roots, source admission, production execution truth, HWIR, RTL or
Studio publication. Keep CW-INT-03/06/14 open and integration INCOMPLETE.


### 2026-11-23 — Processor selector remains owner-gated

One bounded scalar root candidate is now documented against an exact Debug PE/PDB pair. The named method resolves to different MethodDef tokens in a separate Release PE, and at the time of this 2026-11-23 note the current full-replay PE/PDB token had not yet been inspected; see the 2026-11-24 correction below. No selector set is owner approved or complete for Processor; the candidate record is `CandidateOnly`. Required owner action: choose one exact PE/PDB pair and approve the complete selector list plus intended source/contract scope. Then Core can independently revalidate selectors and attempt sealed-capture V2 admission. Raw Csc byte inventory and bounded replay do not close this gate. Global integration remains INCOMPLETE.

### 2026-11-24 — Raw capture to Core staged V2 transport

Core now has `HardwareBridgeRawCaptureStagerV2`, an explicit adapter between the raw `hybridcpu.hardwarebridge.csc-closure-index/v2` byte importer and the distinct `circuitweave.bridge-source-closure-index/v2` reader. It first reimports raw pins, then copies and rehashes every row/chunk into a fresh sibling workspace, emits a deterministic Core V2 index and a separate raw-path crosswalk, independently verifies the staged closure through both Core reader layers, and atomically publishes only to an absent destination. The exact capture passed ten positive/negative fixture checks on Windows and Ubuntu 26.04.1 WSL2 with identical staged index, closure and map hashes. Receipt: `../../artifacts/processor-20261114/csc-capture-core-stage-20261124/receipt.json` (SHA-256 `8d7fa612fc1ce0e88b86c152c964f1c7686719828713696295535c1dbb4f10ad`).

The output remains `CandidateOnly` / `NotAdmitted`: test roots are mechanics inputs, not owner approval, and the stage receipt itself does not establish PE/PDB identity; subsequent PEReader candidate review v2 now binds AddWord to the full-replay pair, but does not establish owner approval or complete Processor scope. It does not create the unsupported Roslyn Csc profile or run CWR3 composition; analyzers/generators/generated-source execution still needs a separate isolated profile. It also does not establish an atomic snapshot of mutable raw inputs, production Csc read/execution, trusted handoff, HWIR/RTL, simulation, or Processor equivalence. Integration remains INCOMPLETE.


### 2026-11-24 — Full-replay AddWord selector identity

A pinned metadata-only PEReader probe verifies `YAKSys_Hybrid_CPU.Core.ScalarAluOps.AddWord` as MethodDef `0x06001834` in the byte-identical full-replay PE/PDB pair (`1ed303674a94b65276ae56e57d877647d7e28400ac8c9b4d7ea6a4371d7b2859` / `164f6a911f94715ead588e843c6fcb2a6c77ebc5ae920fbedafa32fb80af718a`; MVID `ff458091-35ad-4db1-8458-a00fa367ffce`). See candidate review v2 at `../../artifacts/processor-20261114/processor-root-candidate-review-20261124/candidate-review.json` (SHA-256 `7701ac986c0f2d4613befa3d11c02667592d1fe8a9ac86f88d8bcf0dbf073b1e`) and its reproducible metadata probe. This corrects the prior note that this replay token had not been inspected.

Only this individual method identity is now bound to the exact replay output. It is still not owner-approved and does not define the complete Processor scope. The candidate root used for transport mechanics is not a source-admission receipt. Owner approval, full roots, CWR3 profile compatibility, trusted handoff, and Processor verification remain open; integration remains INCOMPLETE.


### 2026-11-24 — Raw Csc closure-profile sidecar

The raw-to-staged Core adapter now emits and independently audits `CscClosureProfileV1` alongside Core V2. The candidate sidecar binds five commands, all 2,218 file rows, 2,153 file-valued argv operands, per-command compiler/project/assets hashes, and all 50 captured generated-source rows to the raw capture and staged Core index/closure. The exact same staged index, transport map and profile hashes were produced on Windows and Ubuntu 26.04.1 WSL2. Eleven checks passed, including wrong raw pins, altered schema/chunk, argv mismatch, wrong external root and wrong profile pin. [Receipt](../../artifacts/processor-20261114/csc-capture-core-stage-20261124/receipt-profile-v2.json), SHA-256 `507902222f749b250e651cad7c01b0be7cecd0d829693768a8d067a5d9bc1da1`.

This profile records closure/path/ordinal facts only (`CandidateOnly`, `NotAdmitted`; execution and provenance `NotEstablished`). It is distinct from Roslyn re-emission profile V2, which still refuses the captured analyzer/generator/generated-source pipeline. No CWR3 source composition, owner-approved Processor source admission, trusted handoff, or hardware verification is claimed. Overall integration remains INCOMPLETE.

### 2026-11-24 source-join correction

The AddWord candidate's pinned source SHA was reconciled with the Core-staged Csc row: the raw hashes differ because the captured Windows source has 543 CRLF pairs; CRLF-to-LF normalization alone yields the exact pinned source SHA. See `artifacts/processor-20261114/processor-root-source-capture-join-20261124/receipt-v2.json (SHA-256 `afa4c3e4565fb91330fe3fd1a83c8e7474bd76e9fe5f87eacfca8b807221379f). This corrects the initial raw-hash mismatch report; owner-approved complete roots and source admission remain open.


### Core generated-source order audit — 2026-11-23

The staged Core V2 contract now keeps `generator-source` rows distinct from Csc `source` operands. A separately pinned Core audit joins all 50 captured generated rows to GeneratorDriver output ordinals using full syntax-tree paths/hints, verifies captured bytes and BOM-aware SourceText hashes, and compares all 1,154 document paths in the actual pinned primary PDB; the 50 generated paths match driver order. Four fail-closed mutations (wrong PDB pin, row reorder, altered byte hash, missing row) were refused. The CWR3 synthetic fixture also confirms a generated-source row with a valid sidecar is rejected at the explicit guard before stage publication. The fixture passed 13 checks on Windows and Ubuntu 26.04.1 WSL2 with identical staged hashes. Core CLI Release build: 0 errors, 2,865 existing CS1591 warnings. [Receipt](../golden-generated-order-audit-20261123/receipt.json) (SHA-256 `bdd339ab27240b4383e1a23c078e81b899f8f09c668795516e576112315ee468`); [updated evidence matrix](integration-matrix.json) (SHA-256 `f3017c3e9c4f4abeb0b60533e1d24eb5a2744885b5e5d6b5578803b770e41023`).

This is a byte/order/PDB-path consistency audit only. It does not establish production GeneratorDriver execution, provenance, source admission, PE/PDB CWR3 composition, trusted handoff, owner-approved Processor roots, HWIR/RTL/simulation, or Processor equivalence. Integration remains INCOMPLETE.


### HB-INT-01 current portable/pin recheck — 2026-11-23

Current Bridge bytes preserve portable HWIR as source-snapshot-only with no default ProjectReference. Fresh .NET 11.0.100 Release default build passed with zero warnings/errors; `PortableDependencyBoundary.Tests.py` and `HWIR/Tests/test_parity_guard.py` passed. Empty and mismatched SDK pins refuse with `HBINT0104`; missing Core root/frontend refuses with `HBINT0101`. Positive pinned opt-in is carried by the existing current-Core build receipt: the clean Core clone is HEAD `9d0b4b9f50ab30bba3bea5eb2d59a4509cf0f435`, and the current project/pin-test bytes match the recorded Bridge input inventory. [Recheck receipt/logs](C:/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/bridge-portable-gate-20261123/receipt.json), SHA-256 `7dc52b9f4b8abd439fe46de27bf2e860b641dda62be126847b85f6e0c65c9299`.

This closes local portable/pinned build mechanics only. Hosted CI, protected branch/trusted handoff, Golden execution, CWR3 complete Processor scope, RTL/simulation, and Processor equivalence remain open.


### Supplemental PE/PDB candidate closure — 2026-11-23

A new Core V2 candidate workspace now appends the exact recorded isolated-capture PE/PDB bytes to the 2,218-row staged input package as `compiler-pe` and `compiler-pdb`, preserving the original raw capture and old immutable stage. Core independently imported and audited the resulting 2,220 rows, output-role/profile joins, 50 generated-source entries, and all 1,154 actual PDB document paths; four malformed order/pin mutations were refused. Index SHA-256 `1c12a236664a283486cfd550c2d82b254e8b69bb9897fad17df8a04faabea4b2`, closure `cdd75ea5d434649976599d85323ada86bfe99899fa6cade5fc8b46ee9581b7c1`, closure profile `3af238e6fa6c9b2ed2d975c8f92cf596d21bf2890aa59aba1b93917be8a5ec02`. [Receipt and retained pair](../../artifacts/processor-20261114/csc-output-pair-stage-20261123/receipt-v1/receipt.json), SHA-256 `368d5538245a540b08a2fed4299149d86274641bba85901c62b3e7cdec639da3`.

This closes candidate output-byte availability only. Producer execution/provenance remain unestablished, the recorded independent Roslyn replay remains `UnqualifiedReplayMismatch`, and generated-source CWR3 composition, trusted handoff, owner-approved roots and all hardware/Processor verification remain open.


### Follow-up: staged Core V2 independent GeneratorDriver-order replay — 2026-11-23

The replay was repeated from the output-inclusive staged V2 closure, with 50 generated rows ordered only by the separately captured GeneratorDriver ordinals and generated document paths rooted at the separately observed driver output location. It emitted successfully with 0 parser diagnostics; its 1,154 PDB document paths and order match the captured Golden PDB, and its PDB SHA-256 `1319ba65368953d0d82c248de87dd21f9e1a8fda5d1ba8d069ea785d639475b6` matches the earlier independent-order replay. The PE does **not** match that earlier replay: `72ae3e4d9415e2707fd24707a10a5904642ab5848ed38b87adb0c468357dc7e2` vs `861292cb9d8d61aa977cd9f57cc30f344d979a87484c6ba1b55b083a9721730b`; neither matches captured Golden PE `1ed303674a94b65276ae56e57d877647d7e28400ac8c9b4d7ea6a4371d7b2859`. This inconsistent PE result despite an identical replay PDB is unresolved and supersedes the earlier statement that both PE and PDB matched the separate diagnostic replay. No Win32 resource was supplied. [Receipt, harness and output](../../../../../CircuitWeave-main/artifacts/processor-20261114/golden-driver-order-replay-20261123/receipt.json); receipt SHA-256 `1e0833a810686397dce10cbfb67fbd47d5b5b4879aeb7694580b3f6cba0cc39e`.

Follow-up: compare the exact effective staged inputs and emit options between the two independent-order runs, then bind task-time VERSIONINFO/native-resource bytes to observed MSBuild/Csc execution. This remains a diagnostic ordering/path consistency result only; execution, provenance, PE/PDB equivalence, Core admission, trusted handoff and hardware verification remain open. Integration remains INCOMPLETE.


### Replay differential follow-up — 2026-11-23

A row-by-row audit compared the earlier role-separated Core profile (SHA-256 `a8f23695…`) with output-inclusive V2 (`3af238e6…`): all 1,352 non-output file keys, byte counts and SHA-256 values match; all 1,323 primary Csc argv tokens match (`e9efe337…`), as do working directory, generator output directory, compiler (`8b7a5476…`), project and assets pins. The previous replay harness (`d90667ea…`) was rerun against reconstructed indexes over both old and new staged chunks; both emitted PE `72ae3e4d…` and PDB `1319ba65…`. A second run of the new harness produced the same pair. Thus the earlier recorded PE `861292cb…` has not been reproduced from either retained staged closure, even though the PDB hash and document order are stable. Its original exact replay input bundle is not retained alongside the earlier receipt, so this does not prove which historical input varied.

A PEReader comparison of the two replay PEs found 2,725 types and 30,315 method definitions; method keys, signatures, IL bodies and method flags all match. Their MVIDs differ (`58183e89-e93d-4313-80c5-aa2fbfddd015` vs `32f04379-70b1-4da0-9a0f-7f5e4cabe391`), and metadata-level PE bytes remain different. This narrows the discrepancy to PE identity/metadata outside the compared method bodies but does not establish equivalence or explain the prior artifact. [Follow-up receipt and PE diff tool](../../../../../CircuitWeave-main/artifacts/processor-20261114/golden-driver-order-replay-20261123/receipt-v2.json); receipt SHA-256 `57cd30a24d3ac3d045be7a9f5e37e76f0d73a083d77dbb87f185400e39a4e27a`.

Next owner/action condition: retain and hash the exact replay input index/bundle, Roslyn/runtime binaries and harness for every replay; reproduce the `861292cb…` result or supersede it with a fully pinned deterministic replay; then bind task-time resource production and rerun independent Core verification. No `Verified`, admission, execution/provenance or hardware-equivalence claim is made. Integration remains INCOMPLETE.


### PE metadata differential — 2026-11-23

The PE comparison narrowed the replay mismatch: the prior and current replay images have 2,725 types and 30,315 method definitions, with no missing methods, signature differences, IL-body differences or method-flag differences. All 35,147 custom-attribute semantic keys match. Metadata heaps `#Strings`, `#US` and `#Blob` are byte-identical; differences are 38 bytes in `#~`, 16 bytes in `#GUID` (the MVID), plus `.text`/`.reloc` section bytes. Therefore method-body parity is stronger than a smoke result, but it does not explain the PE identity/table delta, reproduce the earlier PE, or satisfy full PE/PDB equivalence. The comparison source and repeatability/input audit are retained in [receipt v2](../../../../../CircuitWeave-main/artifacts/processor-20261114/golden-driver-order-replay-20261123/receipt-v2.json) (SHA-256 `1dac2e8701c21e8c25b4b424827227843bad8ddec64344f83bf9ebcb1912ebee`).

Next: identify the affected `#~` table/rows and map changed metadata tokens to their owning symbols, then reproduce or supersede the older PE using a fully retained input package and pinned runtime. Continue task-time VERSIONINFO binding and independent Core admission afterward. Integration remains INCOMPLETE.


### FieldRVA layout follow-up — 2026-11-23

The 38 changed `#~` bytes were mapped to all 33 `FieldRVA` rows. Every row points to the same FieldDef token in both replay PEs, every RVA moves by exactly `−40`, and all owners are in `<PrivateImplementationDetails>`. Method RVAs remain identical. The corresponding 536-byte static-data window is byte-identical after applying that relocation (SHA-256 `d0c81f92…`). This explains the table and relocation-section differences as an address-layout delta, but not what caused the 40-byte placement shift or the different MVID. [Field map and receipt v3](../../../../../CircuitWeave-main/artifacts/processor-20261114/golden-driver-order-replay-20261123/receipt-v3.json); receipt SHA-256 `dfb4586473a2b7fa3b6e73dc2f6cf1ef6390738c13d371c694d72a2eba89923a`.

Next: identify which emit/layout input or Roslyn writer decision shifts the `<PrivateImplementationDetails>` data base by 40 bytes while source/argv/profile hashes remain fixed; reproduce the prior PE under a retained exact runtime and harness. Full PE/PDB identity and trusted Core admission remain open; integration remains INCOMPLETE.
