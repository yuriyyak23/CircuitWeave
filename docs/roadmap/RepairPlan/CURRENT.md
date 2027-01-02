# RepairPlan · текущая очередь

RepairPlan владеет сквозным обменом Core/HB/Studio, custody, admission, recovery и достоверным представлением результата. Развитие компилятора и CPU ведётся в [CWFunctionalGapPlan](../CWFunctionalGapPlan/README.md), независимая квалификация — в [QualificationTrustPlan](../QualificationTrustPlan/README.md). [TEST_TODO](../../TEST_TODO.md) — единая очередь проверок.

## Срез сверки

| Репозиторий | HEAD при сверке |
|---|---|
| Core | `732119683cea9148eeb76f147ec76dc433c36e6e` |
| HybridCPU Compilers (HB) | `4668d3c5d703f5174e45fc088645304fa18f500d` |
| Studio | `af339ae12977c6fcb56a3b25c65c63a3f19c9373` |

Рабочие деревья содержат параллельные изменения. Это срез документационной сверки, а не утверждённая конфигурация сборки или deployment. Точные доказательства относятся к ревизии и локальному diff в соответствующем handoff.

## Ближайшие открытые пакеты

| Пакет | Владелец и недостающий вход | Следующий проверяемый результат |
|---|---|---|
| F00/FW · [capture и custody](01-capture.md) | Core Export, HB, Host, Studio Contracts; exact export bytes, independently held AttemptId/OwnerId/CustodyId, source/path pins | Core выдаёт `cw.nop-reader-ready/v1`, HB и Studio имеют readers в исходниках; проверить один общий export обоими читателями, затем consumer. Пока CandidateOnly, capability выключена. |
| H1–H3 · X1/X2 | Deployment, HB/Host, project evaluation; approved DLL/SDK/runtime/Csc pins, ordered evaluated inputs, живой scope и lease | Подтвердить фактическое Csc consumption, containment, fresh/reopened exact bytes и отказ при stale/unknown inputs. |
| R1/R2 · U3 | HB store, Host, Core; исходные claim/lease/predecessor, staged pins, approved authority | Проверить admission→commit→readback одной попытки, recovery без второго CAS, expiry/GC. Локальное retention и cold-open не дают Host custody. |
| P1/P2 · U1/U2 · ST03 | Host, Core publishing, Studio; independently held ExpectedContext, выбранный root, exact artifact pins, committed receipt и UI assignment | Принять один реальный workspace при действующей lease, сохранить last-good при отказе. CW-S2 LocalHost остаётся с отказом LOCAL_AUTHORITY_NOT_PRODUCTION до CAS; durable ACK отдельно. |
| ST05–ST10 | Core producer, independent verifier, HB/Host, Studio, Physical; stage receipts, transport/budgets, diagnostic lifetime | Reader-first проверка actual receipt и exact bytes, scope/deadline и корректных отказов. Synthetic F18 framing и F06/F23 bounds — отдельные проверки, не acceptance. |
| SEM1/SEM2, A1–A3, V1–V3 | Владельцы FG и independent oracle | Использовать актуальные пакеты из [FG](../CWFunctionalGapPlan/README.md): T29/RW48 STA-first, C624 mixed, T36/RW54 guarded RAM, elastic native/CIRCT, T34/RW52 runtime receipt. RepairPlan принимает конкретный versioned результат у границы обмена. |
| Physical · COST1/COST2 | Physical/Deployment/Host, Core/HB/Studio | Получить approved collateral и отчёты одной попытки, затем pinned paired cohort, исходный UUID, измерения и parity. Не сравнивать несовместимые цели/единицы. |
| G0 · CWINT09 · traceability | Core CI/Publishing, Deployment, archive owner | Сверить текущие clean-checkout inputs; для CWINT09 согласовать identity-safe cleanup/recovery; повторить адресную проверку через test owner. Для старых артефактов требуется точный inventory. |

Подробные FG-пакеты и критерии находятся в [матрице FG](../CWFunctionalGapPlan/matrix.md), PQ-входы и независимый verdict — в [очереди PQ](../QualificationTrustPlan/README.md). [Реестр ошибок](../RepairPlanErrorsTask/README.md) уточняет блокеры; при расхождении статуса сверять код/ревизии и [Core/HB](handoff-core-hb.md), [Studio](handoff-studio.md), затем исправлять реестр.

## Правила статусов

Proposed → ReaderReady → WriterReady → Integrated. BuildConfirmed относится к фактически собранной конфигурации. Integrated требует выполнения одного контракта на одной попытке с independently held pins. CandidateOnly, обычный Local, synthetic Pass, runtime и PQ фиксируются раздельно. При отсутствии входа — Blocked/EvidenceUnavailable и фактический NotRun; указать владельца, конкретный артефакт и условие продолжения.
