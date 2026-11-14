# EDA flow and physical target planning

**Назначение:** Edalize/FuseSoC/Bender plan data and nextpnr/OpenROAD/OpenSTA outputs are non-authoritative candidate artifacts. Nested Python/shell tools require a separately reviewed isolated runner; no execution implementation added.

Все C#-файлы в каталоге — **только контрактные объявления** (interfaces, immutable DTO, abstract classes); реализации провайдеров, registration/DI, загрузка бинарников и принятие evidence в этом PR отсутствуют. Это расширения существующих проектов, а не альтернативные ToolBridge, IP registry или verification authority.
