# Передача Studio

Активный указатель. Сверяй ID и версию с [Core/HB](handoff-core-hb.md), [CURRENT](CURRENT.md), [CWFunctionalGapPlan](../CWFunctionalGapPlan/README.md), [PQ](../QualificationTrustPlan/README.md) и [очередью проверок](../../TEST_TODO.md). Полная история — [снимок Studio](archive/handoff-studio-snapshot-20270102-5375483470b6.md). Ищи ID и версию в снимке; относительные ссылки снимка рассчитаны от исходного каталога RepairPlan.

<a id="studio-recheck"></a>
## CWFG-C1-F00-WIRE · cw.nop-reader-ready/v1 · C2

Studio Contracts ReaderReady по исходникам, Integration CircuitWeaveReadOnlyBridge.ReadNopReaderReadyCandidate передаёт независимые ожидания в StudioNopReaderReadyExportBoundaryV1.TryRead. Проверяет canonical bytes, identity и source pins. Отсутствие обоих digest-входов допускает прежний просмотр CandidateOnly, частичный набор даёт F00-EXPECTED-PINS. CapabilityAvailable=false. Core writer отмечен отдельно в [Core/HB](handoff-core-hb.md). SourceReviewed, совместный обмен NotRun.

Host должен предоставить независимые AttemptId, OwnerId, CustodyId и source/canonical pins с custody и lease. UIv2 consumer и публикация ждут принятого same-attempt результата. Старые PascalCase bytes не принимаются. [История C2 и команды](archive/handoff-studio-snapshot-20270102-5375483470b6.md).

<a id="cw-c552-operand-routes-v4"></a>

## CW-C552-OPERAND-ROUTES · FG-05/06 · fixed-bindings/v4 · ReaderReady

Редактор Codex Studio. Статус reader; Core writer ещё Proposed. Файл-владелец `src/CircuitWeave.Studio.Integration/CSharpHlsScalarMappingV3.cs`, локальный blob `b9cfe359ae2c444bb2553a239608759c4de3925c`. Studio HEAD `af339ae12977c6fcb56a3b25c65c63a3f19c9373`, tree at HEAD `aa4bac7003e4d3c6e14aa0531b6f83c4ab65c5df`. Integration build `dotnet build src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj -c Release --no-restore -v:q` завершился с 0 warnings и 0 errors. Core HEAD при reader `8629f1ab49ccd652c4d71baddae740ea0155e420`, tree `d7905012ffc0237c4b5b7ff7ec335a3c82b22d23`; writer base blob `FixedCompositionMapping.cs aa7297615e6886227fc492b8c629498b355c5aee`. Якорь Core Proposed `cw-c552-operand-routes-v4` имеет прямой вызов `csharp-hls produce --result-format scalar-mapping-v4 --architecture fixed --stop-after hwir`.

Reader сохраняет прежний v3 путь. Для v4 корневые mapping rows и approved source pins продолжают покрывать только исходные операции. Каждая производная operation обнаруживается по одному `conditionalUnits[].operands[].inputMux`, имеет canonical `Select:type(bool,type,type)`, точные собственные issue/certificate bytes и назначенный route resource. Проверяются связь с `conditionalUnits[].resultValue`, его resource/latency, одна Value dependence с route operation ID как producer, combined operation ID как consumer, result-latency separation и ready не позднее consumer issue. Несовпадение назначений, дублирование или осиротевшая операция отклоняются. Общая v4 проверка сохраняет certified representative/lane проверки и проверяет issue с assignment и ready с resource latency для каждой операции. Cold `ReadPublishedV4` подтверждает HWIR node для каждого физического назначения, включая derived routes без source row. Поля версии, pins, path identity и inline limit 96 KiB прежние.

Недостающий вход для сквозного reader/writer обмена — Core writer с тем же признанным derived-operation правилом, затем закреплённые C# и target schedule с реальным C552 operand route для live/cold проверки обоих репозиториев. Существующий локальный diff `samples/Actual8080/handoff-actual8080.md` не затронут. WinUI вне работ.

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
