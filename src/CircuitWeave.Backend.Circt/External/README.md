# External HDL analysis and quality

**Назначение:** slang, Surelog, Verible подключаются как внешние инструменты для анализа/диагностики; текущий CIRCT lowering и canonical HWIR остаются собственными. Позже — PIN версий, exact filelist и negative fixtures.

Все C#-файлы в каталоге — **только контрактные объявления** (interfaces, immutable DTO, abstract classes); реализации провайдеров, registration/DI, загрузка бинарников и принятие evidence в этом PR отсутствуют. Это расширения существующих проектов, а не альтернативные ToolBridge, IP registry или verification authority.
