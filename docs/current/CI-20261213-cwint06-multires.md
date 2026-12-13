# CW-INT-06 multi-result CI registration, 2026-12-13

## Scope and status

- Package: CW-INT-06 bounded Roslyn semantic replay.
- Owner: CI workflow slice.
- Status: CI registration and static workflow checks passed. The managed target itself was not run in this task because it is being tested locally by the primary agent.
- Core HEAD observed: `16f331b35d6f5b8c05c40ae37def6fd9588c18f0`.
- The workflow now registers `BehavioralMultiResultPrototype` for pull requests and runs its normal .NET 11 restore, Release build, and execution sequence after the existing scalar `BehavioralPrototype`.
- Pull request path filters include the target project, linked `ScalarCirctMlirLowerer.cs`, `Backend.Abstractions`, the Roslyn behavioral sources and HWIR project dependencies.

## Validation

- Existing SDK pin is .NET 11.0.101. The workflow retains its existing `actions/setup-dotnet@v4` pin and Linux runner.
- `dotnet eng/CircuitWeave.R0Receipt/bin/Release/net11.0/CircuitWeave.R0Receipt.dll audit` — exit 0. The workflow passes the existing structural audit for jobs and nonempty steps.
- `bash -n` on the added shell body — exit 0.
- Workflow SHA-256 after edit: `9f082fdb9dd1b38ccbaffc281f50d4298c29df450a5bbc4f7695797b979616c1`.
- The workflow target was not restored, built, or executed here. The primary agent is running its local test.
- A YAML parser and `actionlint` are unavailable in this environment. Validation used the repository's workflow structural audit and Bash parser, so full GitHub Actions schema validation remains unestablished.

## Trust boundary and retry condition

The new step labels the result SyntheticOnly/NotAdmitted. This registration gives no production admission, actual Golden capture, RTL proof, source-to-RTL mapping, or Studio result. Re-run the workflow after the primary agent's local test changes settle. Retry CI if edits to any newly listed source path should trigger the workflow and confirm the pull-request filter matches the changed paths.
