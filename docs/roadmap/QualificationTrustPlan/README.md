# QualificationTrustPlan · после RepairPlan

[ADR-0031](../../adr/ADR-0031-optional-qualification.md) принят по [отчёту](../CircuitWeave_RepairPlanTrustChanges.md). Здесь собраны оставшиеся задачи строгой квалификации. Квалификационная приёмка опирается на функциональный [RepairPlan](../RepairPlan/README.md); подготовка требований, поставок и провайдеров ведётся отдельным направлением. Готовые защищённые компоненты сохраняются. Ни одна запись плана не выдаёт полномочия.

| Фаза | Владелец и работа | Выход |
|---|---|---|
| [01 · UIv2](01-ui-v2.md) | Studio, UI-RP-01…24. Settings → Qualification & Trust, выбор и проверка готовности | Настройки, отдельный выбор для запуска, reader, история и явное отсутствие недоступных возможностей |
| [02 · Authority](02-authority.md) | Deployment, CA, Core и Studio. PQ-01, 02, 05, 06, 18 | Модель угроз, разделение ролей, выдача, независимые pins, отзыв и ротация |
| [03 · Deployment и capture](03-deployment-capture.md) | HB, governance и observer. PQ-03, 04, 09, 10, 11 | G1, G2, подписанный комплект и непрерывное наблюдение |
| [04 · Host](04-protected-host.md) | Linux Host, HB, Studio. PQ-07, 08, 12, 19 | G3, защищённый запуск, транспорт, подписанная доставка и отдельно remote |
| [05 · IP и EDA](05-physical.md) | Architecture, IP и EDA supplier. PQ-13…16 | Независимый intent, поставка и физические свидетельства |
| [06 · Решение](06-verdict.md) | Независимый verifier, Publishing и Studio. PQ-17, 20 | G4 protected, G5 и отдельная приёмка серии COST |

Фазы задают порядок подключения. После PQ-01/02 подготовка поставки и CA возможна параллельно. Сначала определить требования и подготовить наблюдателей, затем провести единую защищённую попытку с уже готовыми G1 и G3. Получить G2 из её интервала. Для PQ-12 подписывать фактическое исполнение после его завершения. Подготовка supplier документов не требует запуска. Квалификация конкретной реализации требует связанной попытки.

## Правила передачи

- Версии, лимиты, роли, ключи корреляции и отказы согласовать в [Core/HB](../RepairPlan/handoff-core-hb.md) и [Studio](../RepairPlan/handoff-studio.md). Один редактор файла. Proposed → ReaderReady → WriterReady → Integrated либо Blocked с владельцем и недостающим входом.
- [Границы сборок](../RepairPlan/README.md#build) сохраняются. Сверить HEAD, локальные изменения, references, assets, SDK, RID и flags. Сборка без требуемого define не покрывает соответствующий код. [Сценарии](../../TEST_TODO.md) пока NotRun.
- При отказе отключать только недоступную capability, сохранять историю и ограничения исходной политики. Никакой автоматической замены StrictIndependent на Standard. Независимость выводится из проверенной поставки и решения, а не из названия режима.

## Что должно быть готово раньше

В RepairPlan остаются CW-RP-01…13, 18, 19 в [P1/P2](../RepairPlan/02-policy.md) и фазах 03–07, CW-RP-14 в [A3](../RepairPlan/07-architecture.md), CW-RP-15/16 в [V1/V2](../RepairPlan/08-variants.md), CW-RP-17 в [COST](../RepairPlan/09-cost.md), CW-RP-20 в индексе и ADR. [HB-RP-01…18](../RepairPlan/01-capture.md) отделяют ordinary capture от witness. Реальное независимое наблюдение выполняется здесь. Минимальный reader и честная проекция статусов нужны до UI настроек. Для applied-run/v2 draft 1 согласован ReaderReady Integration. Live writer, ExpectedContext и CAS остаются открыты. Защищённая приёмка требует собственных PQ-входов.

## Граница с функциональной разработкой

UI-RP-01…24 в фазе 01 описывают потребление политик и настроек Studio. Минимальный Local reader, честные статусы и workspace admission относятся к RepairPlan P2/U1–U3. Trust resolver, credentials, независимые pins и квалификационный verdict относятся к PQ. Наличие Settings, reader или локальной истории не подтверждает доступность provider.

Архивы датированных UI-изменений и прежних срезов находятся [вне рабочего плана](../archive/RepairPlan-20261223/QualificationTrustPlan/README.md). Сохраняются PQ-01…20 и требования фаз 02–06. Их перенос не считается исполнением. Нет новых заявлений о deployment, runtime или квалификационной приёмке.

## Current handoff status · 2026-12-23

The functional RepairPlan ordinary Local Standard slice has reached `WriterReady` and `Integrated`, including one live applied-run/v2 reader acceptance, capability publication, lost-ACK recovery and restart recovery. This does not satisfy PQ-01…20. Protected deployment, independent pins, CA/mTLS, G1/G2/G3 observers, supplier evidence and independent verdict remain `Blocked` or `NotRun` under their named owners. No qualification status is inferred from the ordinary Local capability.
