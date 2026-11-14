# External IP and register generation adapters

**Назначение:** FuseSoC/Edalize/Bender, PeakRDL/RgGen и PULP/Common Cells/AXI/OpenTitan подключаются к `IpLocalManifestCodec` и `FailClosedIpCompatibilityChecker`, не заменяя evidence gate. Не скачивать IP автоматически.

Все C#-файлы в каталоге — **только контрактные объявления** (interfaces, immutable DTO, abstract classes); реализации провайдеров, registration/DI, загрузка бинарников и принятие evidence в этом PR отсутствуют. Это расширения существующих проектов, а не альтернативные ToolBridge, IP registry или verification authority.
