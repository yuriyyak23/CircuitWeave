> **CURRENT STATUS (2026-12-30).** This file is reference-only. Current authority is [CWFunctionalGapPlan](../roadmap/CWFunctionalGapPlan/README.md), [RepairPlan](../roadmap/RepairPlan/CURRENT.md), and the Core/HB and Studio handoffs. Core `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2`, Studio Integration `0376e142a9f7635104bd4014ded0eb942082192e`, HB `c603dabee94d6968bdd13f5d2a788d882c6e8bcf`. Historical hashes and statuses below do not establish current `WriterReady`, `Integrated`, runtime or qualification.`n`n# CircuitWeave · текущее состояние

Статическая сверка исходников Core `aea65eaf`, Studio `dee90ccb` и HardwareBridge `0eb2dc2d`.

| Область | Действующий контракт |
|---|---|
| Semantic Core | Typed BIR связывает Roslyn, interpreter и materializers. Допускаются ограниченные state/helper effects, disjoint banks, bounded RAM/FSM и views `Span<byte>` / `ReadOnlySpan<byte>` с доказуемыми backing и bounds. |
| RAM/FSM | Dedicated, temporal и staged варианты используют общий BIR и сохранённый план ресурсов. SDK допускает глубину до 64 в поддерживаемых формах, cyclic CLI/publication — до 16. Writeback overlap перекрывает запись с заголовком следующей итерации при одном токене и прежнем II. |
| CLI и SDK | Structural v3, ranked v1 и temporal structural v1 возвращают структурные показатели. Для staged RAM доступны exact checkpoint replay и opt-in `ram-ranked-publication-v1` с digest утверждённого отчёта. |
| Workspace | Stage DAG хранит BIR, Architecture, Schedule и HWIR. Fixed scalar поддерживает совместимый resume по ключам Semantic/Bir и текущим constraints с отказом при неоднозначности. CLI требует сборку Capture Host и authoritative retention. |
| Studio и HB | Studio читает structural/ranked/temporal и открывает принятые публикации. Подключение новых форматов ranked publication и scalar resume требует изменений consumer. HB предоставляет API получения новой аренды для закреплённого контекста после перезапуска. |
| Policy и evidence | Явные Prototype, Engineering и Qualification блокируются CWHLS2010. Scoped evidence v2 требует утверждённую authority, свежий challenge, погашение nonce и независимое isolation evidence. Actual8080 ADC остаётся заблокирован до замыкания входов и свежего исполнения. |

RTL-кандидаты имеют статус CandidateOnly. Эквивалентность RTL, target PPA, квалификация и сквозной запуск на указанных ревизиях имеют статус NotRun. Выборочная компиляция отдельных компонентов относится к локальным снимкам, указанным в журналах проверки.

[Контракты Core, Studio и HB](CORE_ARCHITECTURE_SEARCH_HANDOFF.md) · [Compiler Domain](COMPILER_DOMAIN.md) · [Открытая работа](../TODO.md) · [Очередь проверок](../TEST_TODO.md)
