# Architecture 4.0 · выбор, публикация и возобновление

Статическая сверка Core `aea65eaf`, Studio `dee90ccb`, HB `0eb2dc2d`. Нормативные условия приёмки описаны в [пакетах Architecture 4.0](../roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md).

## Discovery и контракты CLI

Общий вход — `csharp-hls produce` с request и его pin, workspace, producer image/source pins и применимыми capture attestations. `csharp-hls architecture-capabilities` возвращает закрытый `circuitweave.architecture-capabilities/v1`. Для новых форматов указывать `--result-format` отдельно и проверять точную схему ответа.

| Формат | Вход и выход |
|---|---|
| `ram-ranked-v1` | `--architecture ram-variants`, policies/capacity, ordered priorities, `--stage-store`, `--resume-stage <BIR pin>`, `--clocked-rtl CandidateOnly --stop-after rtl`. Отчёт `circuitweave.ram-ranked/v1` содержит Pareto и выбранный вариант с BIR/Architecture/HWIR pins. RTL digest выбранного replay находится на верхнем уровне. |
| `temporal-structural-v1` | `--architecture temporal --temporal-max-edges <4…18> --stop-after hwir`, закреплённый interface schedule одного scalar root, period 0, без timing/resources и certificate. Отчёт содержит фактический HWIR digest, binding, reservations и причины отказа. Checkpoint replay через этот формат имеет статус Unsupported. |
| `ram-ranked-publication-v1` | Exact StagedFsm HWIR checkpoint, исходные утверждённые bytes `--ranked-report` и `--ranked-report-sha256`. Publisher сверяет request, snapshot, producer, selection, objectives, constraints, BIR/architecture/schedule/HWIR/RTL lineage и структурную строку replay. Возвращает `circuitweave.ram-ranking-lineage/v1` в результате публикации. |
| `scalar-resume-v1` | Discovery объявляет наличие Capture Host. При `available=true` передать `--resume-compatible <semanticStageSha256>,<birStageSha256>`, закреплённый `--schedule`, `--stage-store`, живой HB workspace и `--stop-after schedule\|hwir\|rtl`. Выход `circuitweave.compiler-stage-result/v1`, publication `NotRun`. |

Ranked и temporal отчёты ограничены 8 МиБ. Preview возвращает exit 0 при CandidateOnly, 2 при отказе и 130 при отмене. Admission может вернуть отдельную диагностику. При BackendFailed сохраняются invocation и доступный partial HWIR. Отчёт поиска сохраняет прежний указатель публикации. Ранжирование действует в пределах заданных ограничений и бюджета. Показатели HWIR структурные, оценки modulo scheduling аналитические, target PPA требует независимого измерения.

## Точки реализации и границы

- **AD-01/02/05.** `CSharpHlsCompileService.Search.cs` вызывает `CompileRankedRamAsync`. Путь RAM проходит от BIR через allocation/schedule к `TransactionFsmMaterializer`, затем выполняет exact selected replay и подаёт результат существующему publisher. Проверки approved report выполняют `RamExploration.ValidateRankedSelection` и `CSharpHlsCompileService.RankedPublication.cs`. Studio пока использует отдельное согласие и `ram-compilation-v2`.
- **AD-03.** `TransactionLocalReceivers.Spans.cs` сохраняет backing, offset, длину и readonly для поддержанных framework-конструкторов, Slice и преобразования в ReadOnlySpan. `RoslynMemoryAccessAnalysis` и `TransactionHelperComposer.SpanAddress` используют общую память BIR. Неизвестные alias и недоказанные диапазоны отклоняются.
- **AD-04/05.** `TemporalAllocation.Bind` проверяет зависимости и готовность, `TemporalHardwareMaterializer.Build` выпускает FU, mux и регистры результатов. Поддержанные mixed arithmetic selections доступны в SDK. `PipelineRamWritebackAsync` применяет точный план dedicated или combinational shared RAM к HWIR и перекрывает writeback с заголовком следующей итерации. Один токен, прежний II. Elastic lowering fixed scalar поддерживает backpressure через выходной буфер. Общий физический modulo pipeline для loop-carried RAM остаётся открытым. SDK поддерживает степени двух 2–64 для bounded RAM, cyclic publication ограничена 16.
- **AD-07.** `ScalarResumePrefix.FromStages` формирует ключи DAG. `HardwareCompiler.FindScalarBir` восстанавливает scalar BIR по этим ключам без повторного Roslyn extraction. `HardwareVariantCompiler.CompileCompatibleAsync` ищет совместимый Schedule/HWIR по текущим constraints, certificate и target. Проверки store authority, integrity и physical replay обязательны. Неоднозначность требует certificate либо exact pin. RAM semantic revision 5, scalar revision 1. Несовместимые pins требуют fresh admission.
- **AD-06, ADR-0023.** HB договаривается о capture v1–v11, request v2–v17 и scoped evidence v2 отдельно. Host привязывает evidence к attempt/session/selection/request/snapshot, утверждённому ключу, SID и challenge. Требуются совместимость raw output roles, атомарное погашение nonce и независимое isolation evidence. Explicit Prototype, Engineering и Qualification блокируются CWHLS2010.

## Интеграция и проверка

Studio подключает новые форматы после discovery на закреплённом образе. При ranked publication следует хранить точные байты одобрения и проверять lineage. При scalar resume следует использовать ключи из stage DAG. HB предоставляет `ReopenProjectRequest` для получения новой lease по retention pins и `ReacquirePhysicalVariant` для физического результата. При отказе authority нужен явный исход с сохранением last-good.

На предыдущем локальном снимке выборочный Roslyn Emit с .NET 11.0.1 reference assemblies завершился для Frontend.Abstractions, Frontend.Roslyn, Orchestration и Cli. MSBuild, конфигурация HB Capture Host, E2E, RTL equivalence и qualification имеют статус NotRun. См. [очередь проверок](../TEST_TODO.md).
