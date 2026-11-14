# Integration and acceptance gates

**Назначение:** условия будущих PR по интеграции внешних инструментов; не заменяет существующие G0–G8 и P15.

| Gate | Требование | Отказ |
|---|---|---|
| E-C00 | Сборка текущей полной solution на .NET 11 | Красный CI / отсутствует SDK → NO-GO |
| E-C01 | API/CLI версии tools и артефактные форматы точно зафиксированы | Несовпадающий pin → Blocked |
| E-C02 | Проверка используемого source closure/defines/target | Unknown or malformed inputs → Blocked |
| E-C03 | Непрозрачные Python/Edalize scripts изолированы | Нет sandbox policy → No execution |
| E-C04 | Реальный Verilator/cocotb плюс negative mutation | Exit=0 alone → never Verified |
| E-C05 | SBY/EQY/MCY scope/assumptions/witness | Утерян property или stale digest → Blocked |
| E-C06 | PULP/PeakRDL pin, licensing, ports, timing | Discovery ≠ qualified IP |
| E-C07 | Target and PPA/STA reports с exact constraints | Timing unavailable → NotRun |
| E-C08 | Studio consumer accepts exact published artifact without trust elevation | Unknown schema → Blocked |

**Правило:** интерфейсы этого PR не инстанцируются и не регистрируются; любая интеграция — отдельный PR с реальными positive/negative/mutation tests и использованием существующего security runner.
