# Csc managed assembly load observer v1

This project builds a diagnostic .NET startup hook whose entry point is the global type `StartupHook.Initialize`, as required by the .NET runtime. It is not part of the production compiler route and does not qualify an analyzer, generator, SDK closure, source revision, or output artifact.

Build it with the repository-pinned SDK:

```powershell
dotnet build tests/CircuitWeave.CscAssemblyLoadStartupHookV1/CircuitWeave.CscAssemblyLoadStartupHookV1.csproj -c Release
```

For a controlled Csc invocation, set these exact variables in the Csc child environment:

- `DOTNET_STARTUP_HOOKS` to the absolute path of the built `CircuitWeave.CscAssemblyLoadStartupHookV1.dll`.
- `CW_CSC_LOAD_OBSERVATION_PATH` to an absolute, new JSON file path whose parent directory already exists and is writable by Csc.

The hook remains inert unless both variables are valid and the process executable or command line names `csc.exe` or `csc.dll`. It subscribes to process-wide `AssemblyLoad` events, captures assemblies already loaded at initialization, and writes one bounded JSON file at process exit through a same-directory temporary file and atomic rename. The JSON includes a terminal `ProcessExit` record with its observation timestamp and `Environment.ExitCode` value at event time. The external process supervisor's observed exit code remains authoritative. It never replaces an existing output file.

The JSON records assembly identity, load-context name, `Assembly.Location`, and, where readable within the 64 MiB image bound, byte length and SHA-256 of bytes read from that path. The observation is explicitly `DiagnosticOnly`. The file hash is a hash of the on-disk file read by the hook, not a cryptographic attestation of the exact bytes mapped into the CLR. Dynamic assemblies, shadow-copy behavior, races between load and file read, and inaccessible paths can leave fields unavailable. A missing file, a nonzero Csc exit, or a truncated record set must not be interpreted as a complete observation.

The hook does not run generators, decide which analyzer entries Csc consumed, capture generated source bytes, sign or authenticate its output, establish trusted key custody, or prove that Csc used the observed files. Correlate any future observation with a separately pinned Csc launch, response-file digest, project snapshot, build receipt, and process exit before drawing same-run conclusions. Do not use a manually replayed Csc invocation as proof of the original MSBuild invocation.

## Synthetic startup smoke

On 2026-12-08 the project built with exit 0 and zero warnings/errors. A synthetic `dotnet C:\Program Files\dotnet\sdk\11.0.100\Roslyn\bincore\csc.dll -help` invocation with the two variables above exited 0 and emitted a valid trace with 22 loaded-assembly rows, a `Microsoft.CodeAnalysis.CSharp` row, and terminal `ProcessExit` (environment exit code 0). The 9,085-byte trace SHA-256 is `c809132db726ed46e4813b7f52fdad6fa02d2fd83622035adfb6b6a7a7cb8f9d`. The bound smoke receipt is in `TempEnv/csc-startup-hook-smoke-eb52576e9924485c941b1f36acb0aac5/smoke-receipt.json`. This verifies startup-hook discovery and the bounded trace writer only. It did not build a project or run analyzers/generators.

## Binder-event observation v2 · 2026-12-08

The diagnostic output schema is now `circuitweave.csc-managed-assembly-load-observation/v2`. In addition to the v1 assembly-location inventory, the startup hook enables the .NET runtime Binder keyword (`Microsoft-Windows-DotNETRuntime`, keyword `0x4`) and retains the ordered raw payloads for binder events 290 (`AssemblyLoadStart`), 291 (`AssemblyLoadStop`) and 292 (`ResolutionAttempted`). It caps these at 8,192 events and sets `binderEventsTruncated=true` if the limit is reached; the entire document remains bounded by 4 MiB. The writer does not infer event pairing. Successful stop events can directly name the requested identity, requesting assembly/context, resolved identity/context and result path. This can diagnose individual runtime edges without kernel ETW privilege.

This observation is still emitted by code inside the observed process and is unsigned. It does not authenticate its own completeness, prove mapped bytes, prove generator callbacks, or close all analyzer/runtime dependencies. Do not feed a single successful binder row into production closure or producer admission. Core readers accept v2 unchanged and validate the additive v3 row shape; every version remains diagnostic-only and cannot be admitted as a producer input.

Fresh AppContainer run `20261208T135056703Z-3108c7684ad5480b90d37dff18d60730` captured 666 binder events without truncation. One `System.Memory 4.0.1.2` request by `Microsoft.CodeAnalysis.NetAnalyzers 11.0.100.0` succeeded with result `System.Memory 11.0.0.0` and a shared-runtime result path. The binder event reports the analyzer `DirectoryLoadContext`; a separate matching `Assembly.Load` inventory row reports the resolved image in `Default` ALC with the same path and SHA-256. These are distinct observations. The run-bound record is `artifacts/csharp-hls/capture-verifications/20261208T135056703Z-3108c7684ad5480b90d37dff18d60730/csc-binding-event-observation-researchonly-v1.json`. The target project capture and compiled candidate remain `CandidateOnly`; SDK closure, generator callbacks and accepted zero-output remain `NotEstablished`.

## Binder activity-ID observation v3 · 2026-12-09

V3 preserves the ordered v2 payload and adds `activityId` and `relatedActivityId` to each 290/291/292 row from `EventWrittenEventArgs`; nonempty IDs serialize as lowercase GUID `D` strings, and empty values serialize as null. The hook records identifiers without inference. Core's runtime diagnostic correlates a failed 292 stage only when the same ID has exactly one start and one successful stop, and requested identity plus ALC fields agree; otherwise the stage remains incomplete. This does not promote runtime closure or change admission.

Fresh AppContainer run `20261208T224447719Z-913066e4390c4d0ba4128b16705b67a3` captured 666 nontruncated binder rows, all with activity IDs. All 202 start IDs had exactly one same-ID stop; the 262 resolution rows had no request-identity or ALC mismatch. The report remains `Incomplete`/`DiagnosticOnly`/`NotAdmitted`, with SDK closure false. The exact load observation SHA-256 is `a575791fbbb0ea27c38bd8a90d15fdc2fda1c3deb465227d72da03bc6fc5adf9`; detailed counts and limitations are in the [research-only activity correlation record](../../artifacts/csharp-hls/capture-verifications/20261208T224447719Z-913066e4390c4d0ba4128b16705b67a3/csc-binding-event-activity-correlation-researchonly-v1.json).
