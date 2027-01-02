# Передача Studio

Активный указатель. Сверяй ID и версию с [Core/HB](handoff-core-hb.md), [CURRENT](CURRENT.md), [CWFunctionalGapPlan](../CWFunctionalGapPlan/README.md), [PQ](../QualificationTrustPlan/README.md) и [очередью проверок](../../TEST_TODO.md). Полная история — [снимок Studio](archive/handoff-studio-snapshot-20270102-5375483470b6.md). Ищи ID и версию в снимке; относительные ссылки снимка рассчитаны от исходного каталога RepairPlan.

<a id="studio-recheck"></a>
## CWFG-C1-F00-WIRE · cw.nop-reader-ready/v1 · C2

Studio Contracts ReaderReady по исходникам, Integration CircuitWeaveReadOnlyBridge.ReadNopReaderReadyCandidate передаёт независимые ожидания в StudioNopReaderReadyExportBoundaryV1.TryRead. Проверяет canonical bytes, identity и source pins. Отсутствие обоих digest-входов допускает прежний просмотр CandidateOnly, частичный набор даёт F00-EXPECTED-PINS. CapabilityAvailable=false. Core writer отмечен отдельно в [Core/HB](handoff-core-hb.md). SourceReviewed, совместный обмен NotRun.

Host должен предоставить независимые AttemptId, OwnerId, CustodyId и source/canonical pins с custody и lease. UIv2 consumer и публикация ждут принятого same-attempt результата. Старые PascalCase bytes не принимаются. [История C2 и команды](archive/handoff-studio-snapshot-20270102-5375483470b6.md).

<a id="h3-x2-v4"></a>
## H3/X2 · capture и reopen

Studio Integration проверяет bounded reader. Host/Deployment поставляют approved BridgeCaptureAssembly и независимый SHA, SDK/runtime/RID/flags и original lease; HB поставляет typed retained-stage receipt. Без исходного scope live reopen блокируется. Reader/source checks не подтверждают Integrated.

<a id="p2-v1"></a>
## P2 · applied-run/v1

CSharpHlsRunPolicyCompatibility.TryReadAppliedRunV1 сверяет independent pins, session/result и лимиты. Core Policy/Publishing поставляет atomic applied-run и authority receipt. Explicit unavailable route остаётся отказом; LegacyStrict сохраняется. Квалификация отдельно по [PQ](../QualificationTrustPlan/README.md).

<a id="u3-g4"></a>
## U1–U3/G4 · публикация

Studio проверяет workspace identity, generation, pinned HWIR и last-good. Для same-attempt durable ACK нужны Host-owned key custody, независимый ExpectedContext и approved deployment tuple. CommitUnknown сохраняет исходный контекст без второго CAS. Recovery, конкуренция и restart/GC требуют отдельного evidence. Integrated не подтверждён.

<a id="a3-export"></a>
## SEM2/A3 · BIR и hierarchy

Graph v2 reader сверяет exact occurrence paths, соединения, типы и clock/reset. Для расширения Core Export и IP owner поставляют versioned intent, InstancePathId, protocol и независимые provenance pins. FG-06 v0.2 остаётся CandidateOnly до accepted-design serializer/digest и approved dependency. [Фаза 05](../CWFunctionalGapPlan/05-hierarchy-channels.md).

<a id="v1-v3-verdict"></a>
## V1–V3 · comparison/v1

StudioRamSearchPrefixV1.Read и SavedRamVariants.RevalidateAsync сохраняют bounded prefix и replay identity. Structural comparison остаётся CandidateOnly/Partial; TargetMeasurements=EvidenceUnavailable. Core/Host поставляют exact replay и approved EDA runs для одинакового target. Независимые correctness и physical verdict требуют отдельных receipts.

<a id="cost1-baseline"></a>
## COST1/2 · измерение

Локальная цепочка RetainObserved/ReplaceObserved → CommitObserved → StudioBridgeCommitMeasurement → UIv2 показывает подтверждённый commit и длительность при совпадении lease и generation. Общий baseline ждёт pinned paired workload, original correlation UUID и R1/R2. COST2 ждёт measured baseline.

## FG-S01…S08 · потребление

Studio Integration/UIv2 ведёт ограниченные reader seams и честные CandidateOnly/Unsupported/NotRun состояния. Host поставляет независимый same-attempt ExpectedContext и applied receipt; Core — approved HWIR/export и source pins. Для T34/RW52 нужны custody и authority runtime receipt. Для Whole CPU требуются согласованные source/ROM/SEM и физический target. [Очередь](../../TEST_TODO.md) хранит фактические команды и границы.

Последняя Studio ревизия, указанная в записи C2, `55ca667c7471c46ce039b0616ba4e1605466f904`; локальные изменения и последующие ревизии сверять отдельно. Для C2 выполнен `git diff --check -- src/CircuitWeave.Studio.Contracts/NopReaderReadyExportBoundaryV1.cs`, код 0. Сборка, restore, runtime и обмен NotRun для этой записи. WinUI исключён.
