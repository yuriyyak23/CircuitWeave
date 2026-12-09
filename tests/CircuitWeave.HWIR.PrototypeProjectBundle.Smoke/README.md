# Proposed Prototype project-bundle reader smoke

This focused synthetic smoke exercises only the proposed, unconnected, read-only
`circuitweave.hwir-prototype-project-bundle/v1` reader. It does not create a
production bundle, start a host or emitter, publish RTL, or integrate the Studio
loader. ADR-0023 is still Proposed; this fixture does not imply owner acceptance.

The positive fixture binds a synthetic Prototype candidate to explicit external
run/request/Csc/handoff/producer/source/symbol pins. It includes a bounded source
inventory and exact `hwir/v0.1` bytes, while requiring `rtl.status=NotRun`, an empty
RTL inventory, `sourceRevision=NotEstablished`, and `sourceToRtl=Unmapped`.
The reader returns `HwPrototypeValidatedDesign` only; no conversion to
`HwValidatedDesign` or strict admission is possible through this API.

Run from a directory whose .NET SDK resolver selects SDK 11.0.101:

```powershell
dotnet run --project tests/CircuitWeave.HWIR.PrototypeProjectBundle.Smoke/CircuitWeave.HWIR.PrototypeProjectBundle.Smoke.csproj -c Release
```
