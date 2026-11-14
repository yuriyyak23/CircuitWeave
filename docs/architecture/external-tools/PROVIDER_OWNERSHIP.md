# Provider ownership and anti-duplication rules

**Назначение:** не создавать параллельные registry и не выдавать tool-output за proof.

- `CircuitWeave.ToolBridge`: единственный security/process authority; планировщики возвращают только данные.
- `CircuitWeave.Verification`: независимая qualification и evidence; внешние scanners производят raw observations.
- `CircuitWeave.IP`: compatibility/temporal/license/target gate; FuseSoC/Bender only enumerate metadata.
- `CircuitWeave.HWIR`: собственный semantic IR; slang AST, Yosys JSON, ROHD structures не заменяют его.
- `CircuitWeave.Visualization.Publishing`: immutable source-mapped artifacts; пользовательский UI принадлежит Studio.
- `Studio`: read-only provenance, controls and explicit launch approval, never hardware proof authority.

Дальнейшие интерфейсы следует расширять additively с версионированными DTO. Без потребителя не создавать преждевременную параллельную abstraction.
