# External verification report contracts

**Назначение:** Verilator/cocotb, SBY, EQY, MCY, Yosys/SMT возвращают только наблюдения/свидетельства; эти интерфейсы не наследуют и не заменяют `IHardwareVerificationLadder`. Нет автоматического `Passed` из строки tool output.

Все C#-файлы в каталоге — **только контрактные объявления** (interfaces, immutable DTO, abstract classes); реализации провайдеров, registration/DI, загрузка бинарников и принятие evidence в этом PR отсутствуют. Это расширения существующих проектов, а не альтернативные ToolBridge, IP registry или verification authority.
