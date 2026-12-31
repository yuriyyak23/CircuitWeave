# RepairPlan · текущая очередь

Активный источник истины для функционального ремонта — этот файл, [Core/HB handoff](handoff-core-hb.md), [Studio handoff](handoff-studio.md) и [RepairPlanErrorsTask](../RepairPlanErrorsTask/README.md). Старый append-only текст сохранён в [архиве](archive/CURRENT-legacy-20261230.md); его claims считаются историческими.

## Актуальный baseline

- Core `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2`: semantic reader, BIR/export и typed refusals.
- Studio Integration `0376e142a9f7635104bd4014ded0eb942082192e`: consumer boundary `CandidateOnly`.
- HybridCPU/HB `c603dabee94d6968bdd13f5d2a788d882c6e8bcf`: raw reader/refusal path; полного Host custody bundle нет.
- `CircuitWeave.Studio.WinUI` исключён из чтения, правок, сборки и запуска.

## Открытые направления и ближайший проверяемый результат

| Пул | Владелец | Ближайший результат |
|---|---|---|
| G0 · Проверки чистого checkout | Core CI + владельцы входных артефактов | По внешнему аудиту на Core `4f98fb665e23a83643de14e77a405119edae4321` P06 и architecture job net11-scaffold отказали из-за отсутствующего `samples/HybridCPU/bindings.v0.2.json`. P15 отказал по старому пути `07_EXECUTION_PACKAGES.md`, документ теперь в архиве. Согласовать источники входов и проверить чистый checkout. Локальный повтор NotRun. [P06](https://github.com/yuriyyak23/CircuitWeave/actions/runs/52973931636) · [net11-scaffold](https://github.com/yuriyyak23/CircuitWeave/actions/runs/52973931634) · [P15](https://github.com/yuriyyak23/CircuitWeave/actions/runs/52973931653) |
| F00/FW · Host custody | HB/Host + Deployment | same-AttemptId bundle с OwnerId, CustodyId, LeaseId, DeadlineUtc, source/canonical artifacts и pins; до этого `Blocked` |
| P2 · Studio admission | Studio + Core/HB | live ExpectedContext, approved bridge DLL/SHA и durable ACK; reader остаётся CandidateOnly |
| R1/R2/U3 · retention/recovery | HB/Core/Studio | fresh/resumed comparison и CAS/ACK evidence одной попытки |
| SEM1/SEM2 · semantic replay | Core | bounded CFG/alias/effects и production replay одной версии BIR |
| A1–A3 · architecture/Source→RTL | Core/HB | authoritative hardwareBindings, exact HWIR profile и независимый verdict |
| V1–V3 · variants/replay | Core/Deployment | pinned archive/replay и отдельный semantic verdict |
| ST09/10, COST1/2 | HB/Studio/Deployment | diagnostic sink и paired pinned cohort после admission |
| PQ-01…20 | Qualification owner | независимые expected pins, observer, receipts и verdict; не смешивать с Standard/ExtendedLocal |

## Правила статусов

`ReaderReady` предшествует `WriterReady`, а `Integrated` требует проверенного комплекта ревизий, конфигурации и границ проверки. `BuildConfirmed` означает только фактически подтверждённую сборку. При отсутствии обязательного входа сохраняются `Blocked`, `EvidenceUnavailable` или `NotRun`; production admission нельзя ослаблять ради снятия блокера. Обычный Local, CandidateOnly, runtime и PQ — отдельные scopes.

## История

Подробные старые очереди и отчёты оставлены в `archive/` и в тематических разделах RepairPlan. Перед переносом historical pins в текущую запись сверяй их с исходниками и handoff.
