# RepairPlan · открытые направления

[Реестр ошибок и блокеров](../RepairPlanErrorsTask/README.md) содержит подробности. [Индекс](README.md) задаёт критерии приёмки. Сверяй статус конкретного ID с исходниками и свежими записями [Core/HB](handoff-core-hb.md) и [Studio](handoff-studio.md).

| Направление | Владелец и ближайший результат |
|---|---|
| X2 → R1/R2 → U3 | HB/Host, Core, Studio и Deployment. Получить утверждённые SDK DLL и независимый SHA, исходные attempt/lease, scalar approval, ExpectedContext и условия durable ACK. Затем сравнить fresh/resumed и проверить один CAS с восстановлением. |
| H1–H3 | Studio Integration и HB Capture. Проверить bounds JSON до выделения памяти, согласовать packed v3 SourceLink/embedded и проверить потребление Roslyn при наличии Host inputs. |
| A1–A3 | Core Orchestration, Host и Studio. Довести bounded journal codec. Для ST03 нужны root resolver, шесть pins и same-commit receipt. Для Source→RTL нужны authoritative hardwareBindings и независимый verdict. |
| SEM1/SEM2 | Core Verification. Закрыть подтверждённые дефекты bounded serialization и cancellation. Для RAM нужны независимый graph с provenance, binding policy и oracle/stage gates. |
| V1–V3 | Core CLI, Deployment и Physical. Исправить локальные дефекты reconciliation. Для recovery нужны authority, pointer inventory, FS/ACL и retention. Для promotion нужны отдельные semantic verdicts и physical evidence. |
| P1/P2 и ST03/05/06/07 | Host, Studio и producers. Привязать refusal и immutable receipts к исходной попытке, согласовать callback outcome, transport и lifetime. |
| ST09/10 и COST1/COST2 | Host/HB, Studio и Deployment. Согласовать packed admission и диагностический sink, затем измерить закреплённую baseline/follow-up cohort. |
| AUD-N15–18 | Physical, Host, Studio, DRC/G5, Release и CPU owner. Согласовать ST07 raw length/SHA, chunks, budgets и receipt. Получить routed evidence и независимые verdicts. |

Обычный Local, CandidateOnly, независимая верификация, publication и PQ подтверждаются отдельно. Исторический результат применим к зафиксированному контракту и набору pins.

F41 traceability audit: текущую cross-project границу читать по этой очереди, нижнему срезу `RepairPlanErrorsTask/README.md` и последним записям Core/HB и Studio handoff по ID. P2 ordinary Local `WriterReady`/`Integrated` в `02-policy.md` — исторический attempt-scoped report; последняя сверка не подтверждает его для текущих ревизий. Архивный `INDEX.md` и исходные ID→artifact pins в checkout отсутствуют; не восстанавливать mapping до передачи и проверки точного архива Core RepairPlan owner-ом.
