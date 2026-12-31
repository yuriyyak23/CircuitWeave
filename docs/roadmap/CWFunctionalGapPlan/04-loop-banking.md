# Фаза 04 · Циклическое планирование и размещение RAM

## FG-07 · GAP-07 · cyclic loop pipeline

Core Scheduling проверяет ограниченный периодический календарь с фиксированным II, зависимостями между итерациями и отдельными issue, capture, forwarding и commit. Чтение ждёт все потенциально видимые записи. При совпадении адресов сохраняется исходный порядок. Недоказанная дистанция требует консервативного календаря либо отказа.

## FG-11 · GAP-11 · RAM partitioning, banking и reshaping

Текущий профиль ограничен закреплёнными byte-memory областями и 1D bank plan. `RamInductionAddress` распознаёт поддержанные кольцевые индексы, включая точные узкие truncate/reinterpret/extend и маску. `RamScheduleProjection` проверяет видимость записи и назначение физического порта. Общая разбивка банков и арбитраж остаются открытыми.

Core и владелец цели подтверждают раскладку, число портов, latency и collision policy. Следующий результат — независимая сверка BIR/HWIR/RTL на совпадающих адресах, wrap и повторном commit, с отказом при неизвестном alias или подмене сертификата. Full-BIR остаётся `CandidateOnly`. [Фаза 03](03-cpu-schedule.md) · [Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)
<a id="c212--fg-03-04-07-11--m13a17--finite-low-mask-induction-rings"></a>
