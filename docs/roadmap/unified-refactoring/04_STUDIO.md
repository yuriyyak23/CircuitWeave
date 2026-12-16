# План интеграции Studio и Host

Приоритет задаёт [Стратегия 4.0](STRATEGY_V4.md). Актуальное состояние UIv2 и план Studio ведутся в соседней рабочей копии. [Roadmap Studio](../../../../CircuitWeave-Studio-main/docs/roadmap/STUDIO_CORE_REFACTORING_ROADMAP.md) · [STATUS Studio](../../../../CircuitWeave-Studio-main/docs/current/STATUS.md).

1. Scalar Host уже запрашивает `--result-format compilation-v1`; Core возвращает `producerReceipt`, `atomicReceipt` v5 и `publicationEvidence` v3, Studio проверяет их. Остаются полное прохождение admission по всем профилям и штатный запуск сценария.
2. Передавать из Core раздельные input/output bindings roots, effective latency с учётом ready cycle, II и resource assignments. ARCH-01/02 отслеживают расхождения старого scheduled consumer с Core.
3. Провести scalar, clocked, packed, RAM и scheduled через общую admission-последовательность. Для explicit Prototype требуется связанный isolation receipt. При отказе или отмене сохраняется прежняя публикация.
4. Связать Host constraints с scheduler и общим workspace, затем показать иерархию и происхождение HWIR/RTL в Catalog.
5. Подтвердить штатную компиляцию неизменённого Actual8080 ADC через подписанное наблюдение генераторов до RTL и принятой публикации UIv2.

Исторические срезы и результаты отдельных проверок сохранены в [предыдущем плане](04_STUDIO-HISTORY-2026-12-16.md).
