# 06 · Независимое решение и сквозная приёмка

## PQ-17 · G5

Ответственный — независимый квалификатор. Core подготавливает immutable candidate со ссылками на точные BIR/snapshot, реализацию, RTL, mapping, target, constraints, runtime, исходную попытку, применённую policy и manifest. [Физическая проверка](05-physical.md) поставляет отчёты только для совпадающего объекта. Внешний verifier определяет набор требуемых семантических, RTL и physical checks до запуска и сверяет каждое обязательство. Отсутствующая проверка даёт Incomplete, выявленное нарушение — Rejected. Результат с нарушением функциональной корректности исключить из допустимых кандидатов.

Ввести отдельный versioned verdict с subject digest, scope, policy digest, verifier identity, списком evidence IDs и digest, решением, датой, сроком и подписью. В [V3](../RepairPlan/08-variants.md) и Studio сначала подключить bounded reader с проверкой доверенного signer, актуальности и полного subject. Запретить присоединение к другой попытке с тем же BIR. Затем включить writer квалификатора. Хранить историю отдельно, не менять исходные байты кандидата. Только действительное положительное решение для Qualification может дать IndependentlyQualified в его scope. Истечение и отзыв снимают актуальную отметку. Политика отображения не повышает CandidateOnly на основании отчёта поставщика.

Нормативная reader-first форма, ограничения и refusal semantics зафиксированы в [PQ-17/20 scoped verdict schema v1](PQ-17-20-scoped-verdict-schema.md). Схема требует отдельный signed receipt для каждой обязательной same-attempt evidence reference и различает `Incomplete`, `Blocked`, `EvidenceUnavailable` и `NotRun`; эта подготовка не выдаёт verdict и не включает writer.

## PQ-20 · приёмка по профилям

| Владелец | Обязательное наблюдение | При отказе |
|---|---|---|
| HB governance и observer | [G1/G2](03-deployment-capture.md), signed deployment/controller, независимые pins, полный интервал оригинальной попытки | Указать отсутствующий документ или разрыв покрытия |
| Host и Studio | [G3](04-protected-host.md), проверенный guest, mTLS, один Consume и завершение, отдельное admission | Отозвать обе lifetime, исключить replay |
| Publishing, HB и Studio | [G4](../RepairPlan/05-workspace.md), approved DLL/SHA, runtime и flags. Раздельно ordinary, protected, resumed. Проверить отмену, stale, concurrent writers, restart, GC, потерю доставки и CommitUnknown | Сохранить last-good, сверить исходный claim без повторного CAS |
| Qualifier | G5 по точным реализациям и соответствующей версии требований | Не присваивать независимый статус по аналогии |
| Владелец измерений | [COST1/2](../RepairPlan/09-cost.md), воспроизводимые исходные samples, pins, correlation и методика. Отдельно измерить overhead strict | Несопоставимую серию отклонить без переписывания локального baseline |

Для каждого заявленного профиля заранее определить применимые строки и обосновать исключения. Распределённый PQ-19 нужен при заявлении удалённого исполнения. Провести полный путь от выбора профиля до reopen, повторить отказ при недоступном обязательном provider и проверку совместимости старого клиента. Разные исполнения имеют разные attempt. Не собирать свидетельство одного интервала из повторных попыток.

Архив закрытия содержит HEAD и diff трёх сторон, фактическую поставку, schema/limits/flags, trusted roots и публичные pins, timestamps, журнал отказов, результаты и scope независимой подписи. Отдельно указать Implemented, ProductionConnected, CrossProjectIntegrated, BuildConfirmed. Пока нет комплекта — EvidenceUnavailable, Native/Race NotRun.
