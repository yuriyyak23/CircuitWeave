# Пакеты реализации и зависимости

Содержание пакетов следует [Стратегии 4.0](STRATEGY_V4.md). Текущий статус и доказательства ведутся в [STATUS](../../current/STATUS.md) и [TEST_TODO](../../TEST_TODO.md).

| Пакет | Зависимость | Критерий выхода |
|---|---|---|
| DEV-04/05/24 · AD-01/02 | CLI Compile Service уже исполняет полный per-request pipeline; остаются общий Core/Orchestration API, Host/Studio consumer и publication identity | Host и CLI публикуют результат через одну цепочку. UIv2 принимает версионированный результат с теми же правилами допуска и сохраняет последнюю корректную публикацию при отказе. |
| DEV-01–03/08/09/19 · AD-03/04 | Общие типизированные операции, identity storage paths, SSA и порядок эффектов | Один BIR используется interpreter и materializer для value, state и memory. Alias и side effects учитываются в межпроцедурной последовательности. |
| DEV-10–13/19B/21/23 · AD-04/05 | Behavioral IR, Architecture Model и проверка сертификата | Constraints Host доходят до корректного расписания и HWIR. Разделяемые ресурсы, циклы, stalls и готовность всех результатов отражены в реализации. |
| DEV-06/07/15/20 · AD-06/07 | Идентичность графа, compiler inputs, toolchain, policy и ключи стадий | Один постоянный workspace поддерживает разные roots, bounded leases и повторное использование стадий при точной инвалидации. |
| DEV-14–18/22 | Общие interfaces, hierarchy и provenance | Catalog различает экземпляры и показывает проверяемые связи Source→BIR→HWIR→RTL. |

По §15 аудита группы работ 1–2 (результат и Compile Service), 3–5 (BIR, Architecture Model и память) и 6–8 (functional units, sharing и FSM) развиваются параллельно при согласованных контрактах. Выход каждого пакета требует production call chain и связанного receipt; наличие API или in-process emit само по себе критерию не соответствует. Сквозная проверка связывает неизменённый Actual8080 ADC, подписанное наблюдение, общий pipeline и принятую публикацию UIv2. Исторические таблицы M1–M5, прежние идентификаторы и датированные receipts доступны в [архиве пакетов](07_EXECUTION_PACKAGES-HISTORY-2026-12-16.md).
