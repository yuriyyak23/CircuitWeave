# RepairPlan · текущая очередь

Этот файл задаёт активный межпроектный статус RepairPlan. Функциональный CPU backlog ведётся отдельно в [CWFunctionalGapPlan](../CWFunctionalGapPlan/README.md). Порядок задач и внешние блокеры уточняет [RepairPlanErrorsTask](../RepairPlanErrorsTask/README.md). Handoff [Core/HB](handoff-core-hb.md) и [Studio](handoff-studio.md) — append-only журналы. Проверяй запись с тем же ID и точной ревизией.

## Актуальный baseline

### Ревизии, просмотренные для этой сводки

- Core HEAD: `89c129a0e31b3f93640a57da5a307a76ee474f37`.
- HybridCPU Compilers HEAD: `4668d3c5d703f5174e45fc088645304fa18f500d`.
- Оба репозитория имеют локальные изменения. HEAD не включает незакоммиченные правки и не подтверждает их сборку или интеграцию.
- Последний Studio baseline следует читать только из принадлежащего Studio handoff. Эта сводка не переутверждает его на текущей ревизии.
- CircuitWeave.Studio.WinUI исключён из чтения, правок, сборки, тестирования и запуска.

## Открытые направления и ближайший проверяемый результат

| Пул | Владелец | Ближайший результат |
|---|---|---|
| G0 · Clean checkout | Core CI + владельцы входных артефактов | Внешний аудит относится к Core `4f98fb665e23a83643de14e77a405119edae4321`: P06 и net11-scaffold отказали на отсутствующем binding input, P15 использовал устаревший путь. Это исторический audit, локальный повтор не выполнен. Сверить актуальные inputs и повторить адресные jobs. [P06](https://github.com/yuriyyak23/CircuitWeave/actions/runs/52973931636) · [net11-scaffold](https://github.com/yuriyyak23/CircuitWeave/actions/runs/52973931634) · [P15](https://github.com/yuriyyak23/CircuitWeave/actions/runs/52973931653) |
| F00/FW · Host custody | HB/Host + Deployment | OwnerId, CustodyId, LeaseId, deadline, source/canonical artifacts и независимые pins одной попытки. Полный Host bundle не подтверждён. |
| P2 · Studio admission | Studio + Core/HB | Live ExpectedContext, approved bridge DLL/SHA и durable ACK для одного attempt. Reader остаётся CandidateOnly до same-attempt подтверждения. |
| R1/R2/U3 · retention/recovery | HB/Core/Studio | fresh/resumed comparison и CAS/ACK evidence одной попытки |
| SEM1/SEM2 · semantic replay | Core | bounded CFG/alias/effects и production replay одной версии BIR |
| A1–A3 · architecture/Source→RTL | Core/HB | authoritative hardwareBindings, exact HWIR profile и независимый verdict |
| V1–V3 · variants/replay | Core/Deployment | pinned archive/replay и отдельный semantic verdict |
| ST09/10, COST1/2 | HB/Studio/Deployment | diagnostic sink и paired pinned cohort после admission |
| PQ-01…20 | Qualification owner | независимые expected pins, observer, receipts и verdict; не смешивать с Standard/ExtendedLocal |

## Правила статусов

`ReaderReady` предшествует `WriterReady`, а `Integrated` требует проверенного комплекта ревизий, конфигурации и границ проверки. `BuildConfirmed` означает только фактически подтверждённую сборку. При отсутствии обязательного входа сохраняются `Blocked`, `EvidenceUnavailable` или `NotRun`; production admission нельзя ослаблять ради снятия блокера. Обычный Local, CandidateOnly, runtime и PQ — отдельные scopes.

## История

Append-only очередь сохранена в [CURRENT-legacy-20261230.md](archive/CURRENT-legacy-20261230.md). Её статусы и pins относятся к указанным попыткам. Не переносить их на HEAD или локальный diff без сверки исходных bytes и handoff.
