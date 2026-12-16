# HardwareBridge в стратегии 4.0

HardwareBridge владеет захватом compiler inputs, Csc evidence, неизменяемыми snapshot и request envelope. Семантика C# и admission принадлежат Core. Единый workspace связывает HB capture с Core CompilePipeline и Studio publication по content identity.

## Подтверждённая основа

- `CoreHlsCaptureEngineV1` связывает успешный запуск Csc с response snapshot, evaluated project capture и semantic request.
- `CoreHlsSnapshotStoreV1` ограничивает число snapshot и retained bytes, учитывает pending imports, поддерживает leases и создаёт root-specific request из сохранённого snapshot. `Release`/`Dispose` немедленно отзывают lease, сохраняя учёт retained bytes до выхода уже выполняющегося `CreateRequest`.
- Request writer использует 64 KiB chunks, SHA-256 и cancellation. Итоговый wire envelope пока materializes в один byte array.
- Адаптер проверяет внешний capture pin, затем разбирает тот же owned buffer. Текущая локальная правка выполняет cancellable chunked copy+hash при snapshotting caller-owned bytes.
- Наблюдение file I/O связывает supplied observation с процессом и input inventory, но имеет статус `DiagnosticOnly/NotAdmitted`.

Эти механизмы реализуют ограниченное переиспользование в памяти. Persistent content-addressed workspace и stage-level reuse пока не подтверждены.

## Приоритеты AD-06/07

1. Ввести content-addressed хранение неизменяемых compiler inputs и project graph. Ключи должны включать все семантически влияющие inputs, configuration, TFM и toolchain.
2. Сохранять graph identity отдельно от execution/run identity. Fresh Csc запуск создаёт новое evidence binding, не подменяя семантический snapshot.
3. Передавать lease через Host и Core CompilePipeline для нескольких roots и стадий. При отмене, отказе и новом запуске корректно освобождать ссылки и инвалидировать только зависящие результаты.
4. Удалять полный request byte array только после появления совместимого streaming transport с теми же строгими schema, budgets, cancellation и digest guarantees.
5. Не продвигать incomplete file-I/O observation до semantic-consumption proof без подтверждения actual reads и process identity.

## Межпроектные границы

- AD-01: передавать versioned CompilationResult и проверять request, snapshot, toolchain, manifest и artifact pins до publication admission.
- AD-02: Host вызывает общий Core compiler service, HB отвечает за immutable compiler inputs.
- AD-07: stage dependency graph использует content identities и инвалидирует descendants при изменении inputs.
- Изменения packed/RAM semantics принадлежат Core. UIv2 потребляет result и сохраняет действующие fail-closed gates.

Текущий API умеет создать несколько requests из одной in-memory lease, но production маршрут нескольких roots через один shared compilation ещё не подтверждён. Actual8080 ADC end-to-end replay, accepted UIv2 publication и complete compiler-consumption evidence остаются открытыми.

Исторические capture/recheck receipts и прежние ревизии описаны в [STATUS](../../current/STATUS.md) и [очереди проверок](../../TEST_TODO.md). Они не подтверждают текущую production ревизию.

## Проверка локального изменения

In-process Roslyn emit проверил production source list CSharpCapture (9 файлов и implicit usings) с net11 reference pack. Emit успешен для 10 syntax trees, 444416 байт. Concurrent replay остаётся `NotRun`. Полная SDK-сборка и runtime ADC не запускались.

