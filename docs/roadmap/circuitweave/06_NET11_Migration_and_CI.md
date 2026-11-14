# .NET 11 host and SDK migration

**CircuitWeave Roadmap v0.2** · engineering plan, not completed functionality.

## Goal and scope

CircuitWeave targets net11.0 C#15. Source Golden HybridCPU currently pins SDK 11.0.100-rc.2.26504.105; initial CircuitWeave pin follows this known version to avoid silent drift. SDK upgrades require explicit compatibility PR and source/IR/proof comparisons.

## Tasks and dependencies

Host C#15 syntax ≠ accepted hardware language. CI must compile the independent .NET11 projects, run contract/negative tests, report dotnet --info, and never claim ISE qualification from scaffold build.

## Acceptance / no-go

Roslyn package pinned after qualification; initial Roslyn .NET SDK assembly reference is an interim host solution.

See [Whitebook](../../whitebook/README.md), [ADRs](../../adr/README.md), [source evidence](../../sources/README.md).
