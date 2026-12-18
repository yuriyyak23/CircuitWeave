# CircuitWeave · текущее состояние

Срез 18.12.2026 по Core `dfb6ea5` и связанным локальным рабочим деревьям Studio и HardwareBridge.

| Область | Поддерживаемый срез |
|---|---|
| Semantic Core | Typed Behavioral IR для допущенных форм Roslyn, включая bounded циклический RAM/FSM. CFG, state и Memory SSA связывают interpreter, reference state и materializer. Поддержаны ограниченные receiver/helper и disjoint RAM regions. |
| Orchestration | `HardwareCompiler` формирует typed outcomes. BIR, Architecture и HWIR имеют отдельные content-addressed checkpoints. Для совместимых scheduled-маршрутов доступны retained schedule и forwarding comparison. |
| RAM architecture | Один закреплённый BIR служит основой для dedicated, temporal, явных ADD/MUL capacities и staged вариантов с register banks, зарегистрированным чтением, атомарными линиями записи и ограниченным набором зарегистрированных FU. |
| CLI | Opt-in `ram-structural-v3` выдаёт структурные строки, Pareto, typed refusals и bounds в enabled edges. Opt-in `ram-compilation-v2` публикует CandidateOnly из точного Architecture или HWIR checkpoint. Стандартные `compilation-v1` и structural v1/v2 остаются поддерживаемыми форматами. |
| Evidence | Структурный witness и план описывают ограниченный single-flight TransactionFsm. Эквивалентность RTL и target PPA требуют отдельных доказательств. Native production CIRCT emit закрыт с HWC0709. |
| Интеграция | В локальном Studio реализован consumer v3/v2. В HB есть SDK для закрепления capture и retention closure. Сквозной запуск на согласованных producer, SDK и authority для этого среза имеет статус NotRun. |

ADR-0023. Explicit Prototype, Engineering и Qualification возвращают CWHLS2010. Приёмка Actual8080 ADC зависит от доверенного SDK/package/generator closure и execution-bound evidence.

[Контракты Core → Studio](CORE_STUDIO_HANDOFF_20261217.md) · [Compiler domain](COMPILER_DOMAIN.md) · [Очередь разработки](../TODO.md) · [Проверки и доказательства](../TEST_TODO.md)
