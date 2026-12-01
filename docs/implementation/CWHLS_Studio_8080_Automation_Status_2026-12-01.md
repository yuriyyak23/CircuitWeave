# C# HLS producer и Studio: прогресс и путь к 8080

**Срез состояния: 2026-12-01.** Отчет составлен по текущим HEAD, рабочим деревьям и самым поздним доступным записям. Новые сборки, прогоны и запуск проекта 8080 в рамках подготовки отчета не выполнялись. `CircuitWeave.Studio.WinUI` не рассматривался. Для HardwareBridge учитывается только универсальный `HardwareBridge`; `HardwareBridge_intel8080` исключен как legacy.

## Краткий вывод

Сквозной механизм C# HLS уже существует для ограниченного набора входов: typed request и снимок компиляции → bounded Roslyn frontend → canonical HWIR → RTL-кандидат → manifest/receipt → чтение публикации обычным Studio loader. Наиболее весомое новое свидетельство — записи Core и Studio от 2026-12-01 о публикации Core, проверке receipt и открытии ее штатным non-WinUI loader. Это подтверждает конкретные артефакты и границы текущего producer, но не широкое покрытие C# и не компиляцию 8080.

Автоматический путь для `emu8080.Core.csproj` пока не подтвержден. Последняя запись об успешной Studio-публикации использует ограниченный producer fixture, не 8080. Универсальный HardwareBridge ранее отказал до оценки проекта с `CWHLS3001`; требуется согласовать точный import/build-effects contract и заново провести capture именно для 8080. Даже после capture текущий frontend/HWIR не выражает CPU целиком: нужны утвержденные семантики состояния, памяти, циклов и эффектов.

## Репозитории и сохранность изменений

| Репозиторий | HEAD на момент проверки | Рабочее дерево |
|---|---|---|
| Core `CircuitWeave-main` | `87d4a39b2b7f95d2e934e048f8724129c2449195` | Dirty: исходники producer/frontend, схемы, тесты, runtime tools и документация уже изменены или добавлены. |
| Studio `CircuitWeave-Studio-main` | `b656e245c495695e927e569533f0e9fef3a077c5` | Dirty: non-WinUI ToolProviders/Integration/readers/smokes и документация; присутствует `TempEnv`. |
| HardwareBridge, универсальный путь | `1af98deaa52f94ef784d732c9f55ceb7bac568d3` | Dirty: `HardwareBridge/Directory.Build.props` и два assembler test suite. |

Эти изменения существовали до создания отчета и сохранены. Отчет — единственный новый файл этой итерации. Команды сборки и тестов не запускались.

## Что уже подтверждено

### Core producer и handoff

- Core связывает байты capture и внешний SHA с типизированным context, root selector, companions и canonical request; сохраняет project graph и compiler/generator lineage. Для analyzer input требуется generated output либо подтвержденное zero-output observation. При отсутствии доказательства применяется `CWHLS1017`; нулевой output сам по себе не доказывает аппаратную семантику.
- Frontend ограничен описанными в текущем контракте scalar-операциями, деревьями прямого возврата и `if/else` глубиной до пяти. В последней записи Core от 1 декабря добавлено straight-line scalar `const`; signed `sbyte.MaxValue` проверен как 8-битное значение `01111111`, а несcalar const остается отказом. Это не означает поддержку произвольного C#.
- Core сформировал publication с canonical HWIR digest, отдельным preview SHA и RTL SHA. Atomic receipt v3 связывает request, producer, capture и артефакты; Studio loader принимал публикацию и отказывал на указанных mutation/unsupported mapping негативных случаях.
- Независимая проверка конкретного unsigned-add RTL прошла 263 вектора и отвергла мутант `a + b` → `a ^ b` на векторе 3. Это ограниченная проверка HWIR→RTL, а не доказательство семантической эквивалентности исходному C# или общего RTL correctness.

### Studio и runtime

- Non-WinUI Studio читатель/loader прошел описанные в записях от 1 декабря проверки atomic receipt и pin consistency; отрицательные контроли отказали для downgrade mapping, измененного location-map digest и malformed map fields.
- Более поздняя Studio запись сообщает об успешном admission локального route profile v9, host profile и публикации через обычный loader. Более раннее краткое описание, где profile отсутствовал, этим superseded для v9. Это локальный handoff, не переносимый runtime installer.
- На 1 декабря v10 описывался как установленный machine-local bundle с lock SHA `d69b509f838105ada7c85b71275fe953ae4d62f792891a655081aad4ab0d75f6`, но без созданного профиля и выполненного Studio gate. Для принятия v10 нужен новый проверенный профиль и полный повтор соответствующих Studio gates; статус v9 нельзя переносить на v10.
- Местный route/runtime bundle не доказывает upstream provenance, права распространения или воспроизводимость чистой установки. Provisioned WSL/cgroup и signing-key prerequisites должны проверяться и фиксироваться отдельно.
- RTL остается `CandidateOnly`; source→HWIR→RTL mapping — `Unmapped`; независимая проверка относится только к зафиксированному add fixture; target qualification — `NotEstablished`.

### Universal HardwareBridge и граница M0

Текущая Core запись о последнем live capture сообщает отказ `CWHLS3001` до MSBuild evaluation: `Directory.Build.props` наблюдался с SHA-256 `6663c9a5341b25cf874702d17dda96b363bc6652bd11f864dc32e8150e605048`, тогда как разрешенный pin — `71571d1d9e049febfd0d7b025984b566bc6b19ab13b4a86fbf4850279f221fa9`. Static import review охватывал шесть проектов и оставил шесть неразрешенных implicit SDK edges; результат `Unreviewed / NotAdmitted`, это не capture. Точная точка передачи: владелец HardwareBridge должен согласовать controlled capture lane или версионированный контракт imports и child-global build effects; Core после этого привязывает inputs и повторяет capture.

Это свидетельство относится к описанному в Core progress report входу и состоянию pin. Оно само по себе не доказывает текущий результат capture для 8080. `HardwareBridge_intel8080` не использовался и в этом маршруте участвовать не должен.

## Путь для `emu8080.Core.csproj`

Целевой вход: `C:\Users\Yuriy\Desktop\8080-emulator-net-master\emu8080.Core\emu8080.Core.csproj`.

| Этап | Текущее состояние для 8080 | Что требуется для автоматизации |
|---|---|---|
| 1. Выбор solution/project и read root | Путь известен; свежая сессия импорта не выполнялась | В Studio явно выбрать проект, утвердить read root и зафиксировать конфигурацию/TFM. Пассивный inventory — только предварительный просмотр. |
| 2. Оцененный compiler snapshot | `NotEstablished` для данного проекта | Через универсальный HardwareBridge получить exact evaluated capture: project graph, imports, TFM, configuration, defines, references, compile items/order, SDK/MSBuild/compiler identity, analyzer/generator inputs/outputs и captured bytes. Сохранить SHA и отказные причины. Не подменять это одним списком `.cs` файлов. |
| 3. Typed аппаратный request | `NotRun` для 8080 | Выбрать root symbols и companions, явно задать аппаратное намерение и параметры через Core-owned request. Сохранить неизменный request SHA и связь с capture. |
| 4. C# frontend admission | Успех для 8080 не подтвержден | Сначала снять inventory типов/методов и построить admission/refusal matrix. Начать с независимого малого среза, а не всего проекта: определить width, signedness, overflow, effects и отказ для главного неподдержанного риска. |
| 5. Canonical HWIR | `NotRun` для 8080 | Получить и валидировать только представимую часть. Текущая bounded модель не покрывает полный CPU с произвольной памятью и временной/циклной семантикой; неподдержанное оставлять с точной диагностикой или `NeedsContract`. |
| 6. RTL candidate и независимая проверка | `NotRun` для 8080 | Сгенерировать RTL для зафиксированного HWIR slice; проверить его независимым reference/testbench и негативным мутантом. Producer success не является equivalence. |
| 7. Единая публикация в Studio | Пройдено для конкретных Core fixtures, не для 8080 | В одной публикации связать captured Sources/inventory, canonical HWIR, реально созданный RTL candidate, manifest и bounded receipt с request SHA и producer identity. Открыть ее штатным loader; неоднозначные lineage endpoints оставить `Unmapped`. |
| 8. Physical Design | C# producer результата 8080 нет; `NotRun` | Сначала получить подтвержденный RTL candidate и отдельно определить target, constraints, toolchain/PDK и stage evidence. Студийные sample/physical experiments не являются результатом синтеза 8080 и не дают signoff. |

## Приоритет оставшейся работы

1. **M0: получить пригодный точный capture 8080.** Сверить текущие pins универсального HardwareBridge с фактическим import set 8080; устранить `CWHLS3001` на уровне согласованного HB/Core контракта. Затем повторить evaluation и сохранить воспроизводимый capture/refusal receipt. Это первая внешняя зависимость.
2. **M6/M8: закрыть актуальный воспроизводимый handoff.** Завершить версионированное получение/проверку компонентов и установку, создать профиль для текущего runtime lock, прогнать Studio non-WinUI gates и штатный loader; отдельно зафиксировать источник, SHA, размер, ревизии, команды и окружение. Разделить machine-local установку, WSL/cgroup provisioning и signing prerequisites.
3. **M1/M5/M7: составить фактическую матрицу языка и сделать узкий срез 8080.** После snapshot выбрать отдельную функцию/операцию; для каждого расширения определить типы, ширины, signedness, overflow и эффекты; добавить независимый positive case и отказ на ключевом риске. Не менять Golden исходники.
4. **До CPU-wide lowering — решение по семантике.** Проверить текущие ADR и принять решение о state, memory, read/write effects и циклах/тайминге. Для M2–M4 и M10–M14 не внедрять новую модель или IR без ADR с invariants, совместимостью, отказами и критериями проверки.
5. **M6: точность публикационной lineage.** Подтвердить только реальные связи Source→HWIR→RTL отдельным evidence contract; пока proof отсутствует или неоднозначен — `Unmapped`. Canonical HWIR digest и preview SHA остаются разными доменами.
6. **После RTL slice: квалификация отдельно.** Проверить RTL независимо от producer и отдельно привязать target/constraints/tool versions и физические результаты. Успешная генерация или запуск Studio Stage 8 не равны target qualification/signoff.

## Точные точки передачи

- **HardwareBridge → Core:** универсальный HB владеет evaluated compiler capture и provenance; согласует import/build-effects approval и передает exact captured bytes, graph, compiler settings, analyzer/generator evidence и digests. Core проверяет binding, создает typed request и producer output. Текущий `CWHLS3001` и неразрешенные import effects — входной блокер.
- **Core → Studio:** Core публикует одну атомарную версионированную публикацию с manifest/receipt, captured inventory, canonical HWIR, RTL candidate и digest domains. Studio владеет host invocation и ordinary loader; принимает только контрактно согласованные schema/pins, не повышая `CandidateOnly`, `Unmapped` или `NotEstablished` без отдельного свидетельства.
- **Studio → Physical Design:** передавать только принятую публикацию и явно выбранный target flow. Для 8080 нет подтвержденного producer RTL, поэтому пока нет доказанной точки входа Stage 8 от C# проекта.

## Оставшиеся статусы

- **CandidateOnly:** созданный RTL и машинально установленный runtime handoff.
- **NotRun:** capture/producer/publication/physical flow именно для `emu8080.Core.csproj`; создание и admission v10 profile/gates (по состоянию приведенной v10 записи).
- **NotEstablished:** широкая семантическая поддержка C#, эквивалентность произвольного RTL исходному C#, пригодность полного 8080 CPU к target и physical qualification.
- **Unmapped:** отсутствующие или неоднозначные Source→HWIR→RTL связи.

## Источники состояния

- Core: [текущий статус](../current/STATUS.md), [прогресс и пробелы HLS](CW_HLS_Progress_and_Gaps_2026-11-29.md), [контракт producer](../csharp-hls-producer.md), [runtime bundle](../csharp-hls-runtime-bundle.md), [capture runtime](../csharp-hls-capture-runtime-bundle.md), [ADR index](../adr/README.md).
- Studio: [текущий статус и записи 2026-12-01](../../../CircuitWeave-Studio-main/docs/current/STATUS.md), [актуальные owner blockers](../../../CircuitWeave-Studio-main/docs/current/BLOCKERS.md), [общий C# HLS import](../../../CircuitWeave-Studio-main/docs/roadmap/general-csharp-hls-import/README.md).
- HardwareBridge: `C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge` — universal capture owner/path; сведения об `HardwareBridge_intel8080` в этом отчете не используются.
