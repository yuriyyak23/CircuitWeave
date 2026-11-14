# External tool capability and action contracts

**Назначение:** Общий read-only каталог возможностей и планы разрешённых вызовов. Будущая реализация может использовать действующий `IHardwareToolBridge`; новый registry запуска процессов не создавать.

Все C#-файлы в каталоге — **только контрактные объявления** (interfaces, immutable DTO, abstract classes); реализации провайдеров, registration/DI, загрузка бинарников и принятие evidence в этом PR отсутствуют. Это расширения существующих проектов, а не альтернативные ToolBridge, IP registry или verification authority.
