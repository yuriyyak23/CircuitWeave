# Csc response audit tool

This separate Core-owned executable links the SDK Roslyn parser without replacing Core CLI's NuGet Roslyn dependency. Build with the exact SDK `11.0.100-rc.2.26504.105`; the project refuses another SDK version. Runtime caller must supply independent SHA-256 pins for the manifest, mapping, and the loaded Roslyn assemblies. The tool performs a bounded candidate-only inventory and response group check; it does not execute analyzers, establish actual Csc execution or input completeness, infer ownership, or grant binding admission. The Core CLI is not wired to this tool.

```text
dotnet CscResponseAudit.dll <workspace> <manifest> <manifest-sha256> <origin-map> <origin-map-sha256> <roslyn-sha256> <csharp-sha256>
```

On the original capture host, the reproducible fixture and negative checks are at `artifacts/processor-20261114/csc-response-tool-20261122/run.py`. Fixture manifest and mapping are derived from local capture, not independent approval. Paths are Windows-only; no atomic snapshot is claimed.
