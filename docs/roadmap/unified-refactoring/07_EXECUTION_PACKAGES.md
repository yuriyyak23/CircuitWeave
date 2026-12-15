# Пакеты реализации и зависимости
| Пакет | Задачи | Условие завершения |
|---|---|---|
| A Stateful compiler | CW-AUD-37/50/53, F02c | Полные logical locations, alias и return/state через общий BIR |
| B Contracts/Host | CW-AUD-51/40/41/42 | Один согласованный production маршрут v1/v2/v3, clocked, packed, RAM и scheduled |
| C Capture | CW-AUD-38/39 | Actual run, immutable inputs, observation, generated outputs и request в общем контексте |
| D Publication | F06, RF6-F03, F11 | Проверяемый receipt, штатный isolation receipt и Catalog admission |
| E Scheduling/memory | CW-AUD-25/28/44/47 | Typed dependencies materialize в HWIR с согласованной семантикой |
| F Studio lifecycle | F12, CW-AUD-52, S06–S08 | Единое ownership, pinned EDA runtime и design identity |

A и B предшествуют stateful E2E. C и D обеспечивают доказуемую provenance и принятие публикации. E расширяет поддержанные программы. Исполнение и независимая проверка учитываются отдельными результатами, привязанными к revision и входам.

[Приоритеты](../../TODO.md) · [Правила](01_POLICY.md)

## CW-AUD-48/50 · logical storage recheck · 2026-12-16

Full bindings distinguish independent instances sharing a leaf field. PairStep exercises two Cell structs through two CFG joins, helper and return. Candidate only. Aliasing remains unsupported. See [packed interoperability receipt](../../current/PACKED-INTEROP-2026-12-16.md).
