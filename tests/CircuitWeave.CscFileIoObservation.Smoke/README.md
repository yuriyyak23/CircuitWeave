# Csc FileIO observation reducer and opt-in ETW adapter

The default executable path is a synthetic, pure reducer/mapping smoke. It does not create an ETW source/session. It includes a normalized identity rendezvous test proving that a process-start event can be correlated with a host's suspended-child callback in either arrival order using PID and creation FILETIME; the ETW process key is available only after that match. These vectors do not invoke the host or establish live correlation. A Windows real-time kernel ETW observer exists behind the explicit `--observe-csc-child` flag described below. It directly starts a child process under the current process and is an **unisolated, disposable feasibility fixture only**. Never use it as the fresh 8080 capture, M0 evidence, a production observer, or a qualification gate. Do not invoke it until a separately verified isolation host integration exists.

The adapter does not write an ETL or persist raw system-wide events. It disables TraceEvent's built-in file-name tracking and uses a bounded in-memory FileKey map that retains only allowlisted paths plus keys for mapped non-allowlisted files; raw names are discarded in the callback. Process events are filtered to the expected child. The only success output is a bounded receipt containing process keys, allowlisted paths, input pins and completed read ranges. Refusal output contains only a bounded reason code. Kernel session creation is explicit, uses `NoRestartOnCreate`, and refuses to replace an existing kernel logger. The collector has a two-minute maximum, a 32 MiB ETW buffer, at most 256 input files/128 MiB total (64 MiB per file), and at most 65,536 file keys and tracked IRPs.

The input set is opened read-only with write/delete sharing denied, hashed/sized/timestamped before capture, then rechecked afterward. This bounds detectable changes but cannot prove the contents returned by the kernel read operations. The receipt therefore states `inputBytesAtReadContentIdentity=NotEstablishedByEtw`. A successful `FileIORead` initiation is correlated one-to-one with `FileIOOperationEnd` by IRP; only `NTSTATUS_SUCCESS` and `ExtraInfo` actual byte counts within the requested range are admitted. The completed read itself is used as evidence that the file had an open handle. Missing, duplicate, reused or ambiguous tracked IRPs, missing path mapping, incomplete coverage, process mismatch, failed I/O, event loss, changed input pins or missing lifecycle events refuse the receipt. Memory-mapped reads that do not yield complete observed ranges refuse through incomplete coverage. This is still only OS-level read evidence, not proof the compiler semantically consumed the returned bytes.

The reducer discards events whose PID is outside the expected Csc child. It accepts a receipt only when the child is linked to the expected parent, exits successfully, and every allowlisted response/source input has a matching file-name mapping, open and complete byte-range read coverage. Duplicate or overlapping reads do not conceal a gap. Mapped non-allowlisted compiler/runtime files are ignored and never persisted; an unmapped key still refuses because it cannot be classified. It refuses event loss, input range overflow, incomplete input coverage and invalid lifecycle. Refusal results have no serializable receipt, and accepted output contains only expected normalized paths and pins plus child identity and read counts. Expected file SHA/size must be measured and bound by the eventual host collector before and after the Csc process; the pure reducer does not hash files or authenticate ETW.

Run the synthetic vectors with:

```powershell
dotnet run --project tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release
```

The reducer and opt-in adapter are test-only prototypes, not a producer contract or qualification evidence. TraceEvent delivers callbacks from the host kernel session, but this fixture does not establish a trusted collector identity or tamper-resistant host. The adapter rejects incomplete/lost callbacks and keeps no raw host-wide trace output; live ETW/Csc execution and authenticated capture remain `NotRun`. OS read coverage is not proof of semantic Csc consumption.

On Windows, the focused host hook wiring smoke can be run with:

```powershell
dotnet run --project tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release -- --hosted-host-check
```

This invokes `WindowsAppContainerProcessHostV1.Run` for a harmless copy of the smoke assembly's identity probe. It binds the actual suspended-child callback and checks the actual host result and cleanup fields. A fake normalized event source injects process-start/read/stop observations; it does not create ETW and does not run Csc. This verifies adapter wiring only. The older `--observe-csc-child` entry point remains an unisolated test-only unsafe fixture and must not be used for fresh 8080 capture.

The pure TraceEvent mapping boundary now requires a canonical full image path and a process creation FILETIME obtained from the live process object for start observations; stop observations do not query an exited process. Stop mapping also requires the bound child PID/key, expected parent PID, and exact staged executable path. Synthetic vectors reject child identity, parent PID, and image path mismatches. The parent process key supplied to stop mapping is capture context, not independently carried by the stop payload. This mapping smoke does not prove that a live ETW event's process object was bound to the AppContainer callback: the existing observer's direct-launch route remains unsafe/test-only, and the callback-to-real-ETW integration remains `NotRun`.

## Opt-in hosted ETW file-read wiring smoke

On Windows, `--hosted-etw-file-read-check` uses the real `WindowsAppContainerProcessHostV1.Run` API and a real-time kernel ETW session. The ETW session is armed first. The observer rendezvous buffers the one expected full-path process-start observation and the host's suspended-child callback in either arrival order; it binds only after PID and creation FILETIME match, with the expected host parent and staged `dotnet.exe` path, before admitting any file events. A harmless staged probe reads only a pinned response fixture and source fixture under its sandbox read grants. The host result must report successful isolation, exit 0, closed Job, deleted profile, restored ACLs and removed aliases; ETW must report complete allowlisted read ranges without loss, and pre/post input pins must match. Any mismatch emits only a bounded refusal and no receipt.

Run only as an explicit opt-in on a disposable Windows test host:

```powershell
dotnet run --project tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release -- --hosted-etw-file-read-check
```

The test uses the system-wide kernel logger but retains no ETL or unrelated paths; it requires ETW session creation privileges and never replaces an existing kernel logger. A successful receipt is `CandidateOnly` and establishes OS-level reads of fixture paths, not the contents returned by the reads, semantic Csc consumption, an authenticated collector, a production evidence contract, or Qualification. This probe does not run Csc. Keep the existing `--observe-csc-child` direct `Process.Start` route unsafe/test-only; do not use it for the fresh 8080 capture.

The live observer accepts an absolute compiler executable, working directory, response file, every allowed source path, and an argument vector that explicitly references that response file:

```powershell
dotnet run --project tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj -c Release -- --observe-csc-child <timeout-ms> <compiler-exe> <working-directory> <response-file> <input-file> [<input-file> ...] -- @<response-file>
```

The command above documents the explicit live entrypoint; it is not part of the default synthetic smoke. No live ETW session or Csc process is included in adapter verification. Live observation remains `NotRun` and `CandidateOnly` at most. The exact TraceEvent dependency is 3.2.5.

## Test-only bounded root/descendant lineage slice

The pure smoke now also reduces a synthetic `suspended host root → MSBuild child → pinned Csc descendant` process lineage. The root must match the host callback's exact PID and creation FILETIME plus its expected parent PID/key, full image path, and SHA-256. Every descendant must join an already observed live parent by both PID and unique process key; the tree is bounded by the policy's process-count and depth limits. The selected Csc descendant must match the exact full image path and SHA-256, and the final FileIO receipt must name that same Csc PID/key and its exact parent PID/key. The fixture writes temporary synthetic image bytes and hashes those exact staged files before replay; `ImageSha256` is caller-supplied and **is not present in the ETW process-start payload**. A live observer would have to hash and pin the exact staged executable separately. Unsupported/lost/truncated identities, wrong PID/parent keys, PID/key reuse, duplicate Csc descendants, changed image pins, incomplete reads, input mutation, unfinished lifecycle, and exceeded bounds refuse the candidate receipt.

This remains a **synthetic test-only feasibility slice**. It does not connect TraceEvent to the host's suspended-child callback, start a kernel session, claim Csc byte-buffer contents, or change any producer/consumer schema, admission rule, or status. The existing `--observe-csc-child` path still directly launches an unisolated child and remains `CandidateOnly` at most and explicitly unusable for fresh 8080/M0 evidence. Live ETW/Csc stays `NotRun`; no elevation was requested or attempted.
