# 05 · Независимое подтверждение IP и физической реализации

После функциональных [A1–A3](../RepairPlan/07-architecture.md) и [V1–V3](../RepairPlan/08-variants.md) квалифицировать только точные реализации. Отсутствие поставки или независимого подтверждения оставляет локальные данные доступными с CandidateOnly. Подготовка supplier документов возможна заранее.

| ID | Владелец и требуемая работа | Критерий |
|---|---|---|
| PQ-13 | IP owner и Architecture подписывают исходный sequential intent с BIR, snapshot, HWIR, implementation и mapping. Studio показывает происхождение и scope | Несовпадение экземпляра, протокола или mapping исключает перенос решения |
| PQ-14 | EDA supplier передаёт release digest, происхождение, лицензии, SBOM, inventory и подписанный состав collateral | Для каждого фактического компонента установлена связь с поставкой |
| PQ-15 | Release owner сопоставляет OpenROAD runtime lock и все зависимости с установленными bytes и активным профилем | Обновление или отзыв пакета требует проверки нового tuple |
| PQ-16 | Независимый наблюдатель связывает исходный attempt, фактическую policy, входы, лимиты и выходы с физическими отчётами | Полнота и метрики проверены отдельно от слов провайдера. Повторный запуск не подменяет исходный |

Статус Blocked для независимых входов, проверки NotRun.

## Последовательность изменений в коде

1. После [A3](../RepairPlan/07-architecture.md) передавать independent intent pin вне sidecar. Сопоставлять raw SHA, доменный HWIR SHA, implementation ID и mapping. Независимый IP owner подтверждает version, ports, latency, reset, protocol, provenance и права на конкретный IP. Отклонить перенос подписи между экземплярами.
2. В [OpenRoadWslPhysicalRun](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/OpenRoadWslPhysicalRun.cs) сопоставить CaptureAsync с release manifest поставщика. Для Actual8080 [локальный tuple](../RepairPlan/08-variants.md) содержит 458 файлов и отдельные collateral. Нужна проверяемая связь package → installed files → selected runtime → reports. Сверять также зависимости, Yosys, PDK, LEF/Liberty, SDC и corner. Не смешивать apt и experiment-only комплекты.
3. Для каждого отчёта записать implementation, stage, attempt, input/output SHA, версию parser, units, corner, ограничения и предупреждения. Независимый evaluator сверяет исходные отчёты, применённые constraints и полноту стадий. При отсутствии обязательного отчёта не подставлять нулевую метрику. Передать отдельное решение в [PQ-17](06-verdict.md).
