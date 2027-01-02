# 05 · Независимое подтверждение IP и физической реализации

После функциональных [A1–A3](../RepairPlan/07-architecture.md) и [V1–V3](../RepairPlan/08-variants.md) квалифицировать только точные реализации. Отсутствие поставки или независимого подтверждения оставляет локальные данные доступными с CandidateOnly. Подготовка supplier документов возможна заранее.

| ID | Владелец и требуемая работа | Критерий |
|---|---|---|
| PQ-13 | IP owner и Architecture подписывают исходный sequential intent с BIR, snapshot, HWIR, implementation и mapping. Studio показывает происхождение и scope | Несовпадение экземпляра, протокола или mapping исключает перенос решения |
| PQ-14 | EDA supplier передаёт release digest, происхождение, лицензии, SBOM, inventory и подписанный состав collateral | Для каждого фактического компонента установлена связь с поставкой |
| PQ-15 | Release owner сопоставляет OpenROAD runtime lock и все зависимости с установленными bytes и активным профилем | Обновление или отзыв пакета требует проверки нового tuple |
| PQ-16 | Независимый наблюдатель связывает исходный attempt, фактическую policy, входы, лимиты и выходы с физическими отчётами | Полнота и метрики проверены отдельно от слов провайдера. Повторный запуск не подменяет исходный |

Статус Blocked для независимых входов, проверки NotRun.

Заполняемый reader-first шаблон intake находится в [PQ-13–16 evidence template](PQ-13-16-evidence-template.md). Он фиксирует subject digest, sequential intent, supplier package, runtime lock, constraints, reports и independent observer receipt, а также раздельный scope Standard/ExtendedLocal. Шаблон не создаёт provenance, approval или verdict; текущая запись остаётся `EvidenceUnavailable`.

Reader validation/refusal gates:

| PQ | Проверка | Отказ |
|---|---|---|
| PQ-13 | Один canonical subject digest связывает snapshot, BIR, HWIR, implementation, mapping и signed intent | Любой отсутствующий или межпопыточный pin, неясный mapping, истёкшие права или неподписанный transfer; `Blocked` |
| PQ-14 | Signed release manifest покрывает установленные bytes, license, SBOM, inventory и collateral | Неперечисленный компонент, detached collateral, непроверяемый signer или вывод provenance по локальному hash; `EvidenceUnavailable` |
| PQ-15 | Runtime lock и constraints разрешаются в точные tool/PDK/image bytes того же subject и supplier release | Update/revocation/expiry, изменённый flag/path, неполный corner/constraint или tuple mismatch; `Blocked` |
| PQ-16 | Independent receipt связывает исходный attempt, policy, manifests, limits, reports, gaps и completeness | Provider-only observation, повторная попытка, отсутствующий raw report или незафиксированный gap; `EvidenceUnavailable` |

Правила fail-closed применяются отдельно для Standard и ExtendedLocal. Reader не синтезирует значения, не превращает mismatch в warning и не повышает локальный scope до Physical.

Отдельные acceptance checklists по каждому ID находятся в разделе 8 [PQ-13–16 evidence template](PQ-13-16-evidence-template.md). Внешний handoff обязателен для перехода от шаблона к evidence; локальные hashes, build или replay его не заменяют.

Перед передачей в PQ-17/20 применяются cross-scope bindings из раздела 9 шаблона: evidence/receipt, attempt, invocation, claim, challenge, subject/candidate/manifest/snapshot/input, policy, scope и limits должны совпадать побайтно по SHA-256. Standard и ExtendedLocal не объединяются в одну verdict row.

Handoff readiness matrix PQ-02 → PQ-09 → PQ-17/20 находится в разделе 10 шаблона. Она не является evidence: отсутствие issuer pins, capture trace или signed receipt сохраняет соответствующий ID в `Blocked`/`EvidenceUnavailable`.

Issuer-backed handoff checklist и transfer gate находятся в разделе 11 шаблона. До получения подписанных issuer bytes переход к PQ-17/20 запрещён; supplier/physical данные не выводятся из локальных hashes или build.

Correction appendix раздела 12 шаблона закрепляет владельца каждого issuer field, каноническое соответствие `challenge_nonce`/`challenge`, проверки expiry/revocation и запрет cross-scope transfer при несовпадении `scope_digest`.

Transfer-time audit и refusal codes из того же appendix обязательны непосредственно перед PQ-17/20 admission; nullable `claim_id` после pre-admission границы запрещён.

Final transfer readiness summary по каждому ID находится в разделе 13 шаблона. В текущем workspace ни один ID не достиг transfer-ready: внешние issuer, supplier и observer inputs отсутствуют.

External evidence input register находится в разделе 14 шаблона и остаётся пустым intake: ни один внешний набор не отмечен `received`.

Closure summary по каждому ID находится в разделе 15 шаблона; все четыре строки сохраняют fail-closed статусы из-за отсутствующих внешних artifacts.

## Последовательность изменений в коде

1. После [A3](../RepairPlan/07-architecture.md) передавать independent intent pin вне sidecar. Сопоставлять raw SHA, доменный HWIR SHA, implementation ID и mapping. Независимый IP owner подтверждает version, ports, latency, reset, protocol, provenance и права на конкретный IP. Отклонить перенос подписи между экземплярами.
2. В [OpenRoadWslPhysicalRun](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/OpenRoadWslPhysicalRun.cs) сопоставить CaptureAsync с release manifest поставщика. Для каждой поставки сверять точный [runtime tuple](../RepairPlan/08-variants.md) и collateral из approved manifest. Нужна проверяемая связь package → installed files → selected runtime → reports. Сверять также зависимости, Yosys, PDK, LEF/Liberty, SDC и corner. Не смешивать apt и experiment-only комплекты.
3. Для каждого отчёта записать implementation, stage, attempt, input/output SHA, версию parser, units, corner, ограничения и предупреждения. Независимый evaluator сверяет исходные отчёты, применённые constraints и полноту стадий. При отсутствии обязательного отчёта не подставлять нулевую метрику. Передать отдельное решение в [PQ-17](06-verdict.md).
