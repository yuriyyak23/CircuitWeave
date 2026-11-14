# External tool results for Studio publication

**Назначение:** Компилятор может публиковать Yosys JSON, SBY/EQY/MCY reports, waveform и CSR map как immutable candidate artifacts; Studio никогда не присваивает им authority на основе имени файла.

Все C#-файлы в каталоге — **только контрактные объявления** (interfaces, immutable DTO, abstract classes); реализации провайдеров, registration/DI, загрузка бинарников и принятие evidence в этом PR отсутствуют. Это расширения существующих проектов, а не альтернативные ToolBridge, IP registry или verification authority.
