# 07 · Ресурсы, расписание и mapping

## A1–A3 · приёмка после ADR-0031

CW-RP-14. На production channel-bearing HWIR получить исходный BIR, snapshot и явную ожидаемую спецификацию от проекта. До генерации закрепить digest спецификации в host request. [ReadPinned](../../../src/CircuitWeave.HWIR/HwSequentialIntentReader.cs) и [preflight](../../../src/CircuitWeave.HWIR/SequentialIntentPreflight.cs) проверяют соответствие дизайну. Запретить вывод intent из проверяемого результата. При отсутствии intent оставить protocol unavailable, при противоречии отклонить соответствующий экспорт.

В [PublicationContracts](../../../src/CircuitWeave.Visualization.Publishing/PublicationContracts.cs) проверить семантику WithPinnedChannelIntent. Если она требует независимого источника, выделить typed local binding и общий валидатор без повышения статуса. Сохранить Graph v2 и отдельный bounded sidecar. Передать Studio artifact IDs, SHA исходных байтов, domain-separated HWIR SHA, provenance и scope. Reader проверяет обе привязки и disclosure до отображения protocol. Неизвестный scope скрывает утверждение. Mapping, порты и handshake проверяются функционально. Независимый intent и внешнее IP → [PQ-13](../QualificationTrustPlan/05-physical.md). A1/A2 сохраняют обязательные ограничения корректности.

<a id="a1"></a>
<a id="a2"></a>
<a id="a3"></a>
Приёмка A1/A2 охватывает общий ресурсный календарь scheduler/verifier/materializer, ResourceId, backing pools, alias/effect order, memory dependencies, mixed use, положительные folded/controlled overlap и пределы. Привязать ожидаемый результат к production BIR/snapshot и semantic version.

Для A3 взять production channel-bearing HWIR с BIR/snapshot и project intent. Закрепить raw SHA intent до генерации. ReadPinned и SequentialIntentPreflight сверяют clock/reset, channel mapping и protocol. Сохранить Graph v2 и отдельный bounded sidecar, raw artifact SHA и domain-separated HWIR SHA. Передать Studio IDs, pins и provenance. Отсутствующий intent оставляет protocol unavailable; конфликт отклоняет export. Независимый intent/IP approval относится к PQ-13.


## Исторические записи
Хронология, pins и результаты прошлых попыток сохранены в [архивном приложении](archive/phase-history-legacy-20261230.md). Применяй их только к указанным входам. Текущий статус смотри в [CURRENT.md](CURRENT.md) и handoff по тому же ID.
