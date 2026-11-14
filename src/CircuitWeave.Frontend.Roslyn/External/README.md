# Alternative C# / ROHD frontend interoperability

**Назначение:** SharpHDL, SME, Quokka и ROHD рассматриваются как чужие языковые экосистемы. Предусмотрен только candidate HDL export; никакого обхода Roslyn admission и независимой проверки.

Все C#-файлы в каталоге — **только контрактные объявления** (interfaces, immutable DTO, abstract classes); реализации провайдеров, registration/DI, загрузка бинарников и принятие evidence в этом PR отсутствуют. Это расширения существующих проектов, а не альтернативные ToolBridge, IP registry или verification authority.
