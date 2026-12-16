# Стратегия 4.0 · общий компилятор CircuitWeave

Рабочий план по предложению [ChatGPT_ПредлагаемаяСтрат_20261216-1002.md](<C:/Users/Yuriy/Downloads/ChatGPT_ПредлагаемаяСтрат_20261216-1002.md>). Состояние исполнения ведётся в [STATUS](../../current/STATUS.md), последовательность работ в [TODO](../../TODO.md), проверки в [TEST_TODO](../../TEST_TODO.md). Исторические пакеты v3.0 сохранены в [Текущее состояние](../../current/STATUS.md).

| Решение | Цель |
|---|---|
| AD-01 | Один версионированный CompilationResult для всех аппаратных профилей. Studio проверяет pins запроса, toolchain, манифеста и артефактов и применяет действующие правила допуска. |
| AD-02 | Переиспользуемые сервисы Core и единый маршрут Orchestration. CLI и Host делят стадии admission, extraction, synthesis и publication. |
| AD-03 | Один исполняемый Behavioral IR для значений, состояния и памяти. Сохраняются порядок эффектов C#, def-use, типы, версии и происхождение. |
| AD-04 | Общая Architecture Model для storage, memory, ресурсов, интерфейсов и иерархии. |
| AD-05 | Планирование с учётом latency, occupancy, II и capacity. Назначение преобразуется в реальные разделяемые функциональные блоки с проверяемым управлением. |
| AD-06 | Постоянный content-addressed workspace для compiler inputs и compilation graph, с проверкой хешей, lease и лимитами. |
| AD-07 | Инкрементальный CompilePipeline с зависимостями стадий и инвалидацией по содержимому. |

AD-01–07 идентифицируют решения предложения. Статус внедрения определяется production-вызовом и проверкой соответствующего маршрута. В Core уже выделен `CSharpHlsCompileService.CompileAsync` в CLI: для каждого вызова он ожидает bounded request read, обе ветви pipeline, изоляцию и publication; CLI сохраняет v1 scalar `producerReceipt`. Это базовая интеграция, но ещё не общий Core API и не единый Host/CLI маршрут. In-process Roslyn .NET 11 emit прошёл: 78 frontend и 84 CLI случаев; `CompilationReuseChecks` и `CompileServiceChecks` прошли. Это не `dotnet build` и не проверка ADC, Studio или RTL.

## Параллельные пакеты

1. DEV-04/05 и DEV-24. CLI packed, RAM, explicit-clocked и scheduled consumers открывают typed `CompilationResult` через `OpenClockedPublication`, проверяя outcome, request/snapshot pins и HWIR/artifact digests. Publication остаётся отдельной операцией для допустимого immutable domain result; внешнее admission и runtime lifecycle не подтверждены.
2. DEV-01–03, DEV-09 и DEV-19. Для bounded RAM/FSM один BIR задаёт входы scalar и Memory Phi, порядок эффектов и пошаговое исполнение через `ReferenceState`. Сверить с C# на закреплённых входах. Следующий срез охватывает общий граф логических объектов, alias и межпроцедурные эффекты.
3. DEV-10–12 и DEV-21/23. Сверить dedicated и temporal по общему BIR, физическим FU и mux, проверить сертификат `ram-loop-bound.json` на совпадение с CFG, SSA и HWIR. Расширять модель FU до multi-cycle с учётом зависимостей памяти и управления. ARCH-01 требует разных входных сигнатур roots, ARCH-02 требует модели готовности операций на общем фронте.
4. DEV-06/07/15/20 и DEV-24. Ввести сохраняемый граф и workspace с адресацией по содержимому. Повторно использовать неизменные compiler inputs и результаты стадий с проверкой ключей, политики и toolchain.
5. DEV-14–18 и DEV-22. Связать аппаратные экземпляры и интерфейсы с расписанием и навигацией от исходного метода до HWIR и RTL.

### Semantic Core · upd6 §§17, 34

В RAM extraction `RoslynMemoryIndexDataflow` строит консервативный reaching-mask для int index locals по CFG, включая merge и backedge flow. При валидации BIR `CheckTransactionAddresses` независимо перепроверяет допустимость каждого memory index по typed SSA, в том числе после восстановления checkpoint. Transaction reference interpreter проверяет typed block frames и exact predecessor/phi bindings. `CompilationResult.OpenPartialHwir` открывает pinned validated HWIR при `BackendFailed`, если RTL отсутствует, после сверки request/snapshot и canonical digest. Срез повышает fail-closed admission и сохраняет диагностический intermediate; runtime semantics, RTL correctness и независимая проверка остаются отдельными критериями.

## Сверка внешнего аудита

- §§3–4. В CLI действует асинхронный сервис на один запрос. DEV-24A/B закрывают типизированные границы стадий и вызов существующего Orchestration из штатных entry points. Scalar Host уже запрашивает v1, а Core публикует receipt и указатели артефактов. Приём в UIv2 и подключение остальных профилей проверяются отдельно.
- §§5–8. Packed lowering сохраняет общий receiver path, порядок эффектов и SSA для нескольких параметров одного объекта. Guarded RAM использует ограниченный Memory SSA. Следующий срез DEV-09/10 должен переносить типизированные memory effects в общий исполняемый граф. В DEV-11A/B сертификат должен приводить к общим физическим блокам и управлению. DEV-12A связывает loop-carried SSA с FSM.
- §7. Для ARCH-01/02 Core уже публикует bindings отдельных roots, timing и назначения в `scheduledArchitecture`. Открыта миграция scheduled consumer на эти данные с проверкой pins. Приём должен сохранять отдельные сигнатуры и учитывать ready cycle на общей границе фиксации выходов.
- §§9–10. Snapshot leases HardwareBridge и повторное использование Roslyn подтверждены выборочными проверками. DEV-15A определяет идентичность стадий и точную инвалидацию. DEV-15B подключает постоянное хранение результатов. Например, изменение timing constraints инвалидирует scheduling и зависимые стадии, а изменение compiler inputs также инвалидирует семантику.
- §§13–17. Приоритет API и публикации сохраняется параллельно с семантикой, memory/control и аппаратным синтезом. Идентификаторы DEV сохраняются. AD-01–07 обозначают решения стратегии. Степень внедрения фиксируется по production-маршрутам и выполненным проверкам.

Целевой сквозной сценарий использует неизменённый Actual8080 ADC, штатное подписанное наблюдение генераторов, общий pipeline и принятую публикацию UIv2. Для отказа и отмены проверяется сохранение последней корректной публикации. Независимая эквивалентность RTL требует отдельного свидетельства. Наличие кода, production интеграция и фактический запуск учитываются раздельно в STATUS.

## upd6 · Stateful RAM architecture и evidence

В CLI stage-only `temporal`/`fsm` RAM path требует одновременно `--stop-after` и `--stage-store`; complete publication требует `compilation-v1`. Cyclic Architecture checkpoint v3 сохраняет выбранный `RamAllocationPlan` поверх общего BIR. Legacy cyclic Architecture v2 нельзя продолжать как готовую архитектуру, его нужно переоткрыть от v2 Bir и повторно построить allocation. Dedicated cyclic v3 и temporal сохраняют общий Bir, legacy dedicated schema v1 остаётся отдельной.

Allocation содержит фазовые bindings, банки и FU uses с исходными operation/result, operand mux и consumers. `RamArchitectureMetrics` сверяет план с candidate HWIR и пинит количества операций, FU, парных mux и регистров. Для новых cyclic publication production path требует allocation, metrics и `RamControlBinding`; legacy evidence остаётся ограниченным. Эти данные связывают BIR с физическим candidate, но не доказывают исполнения, завершения транзакции или RTL equivalence. Поддержка остаётся bounded и одно-opcode. Пакеты DEV-04/05/24, DEV-10/11/13/19/21/23 и DEV-06/07/15/20 остаются открытыми.
