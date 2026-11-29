# Core C# HLS Linux runtime bundle

`tools/linux/publish-csharp-hls-runtime.py` builds the Core CLI as a self-contained `linux-x64` application and emits the file lock consumed by Studio ToolProviders. Run from the Core checkout with Python 3 and the .NET 11 SDK:

```text
python tools/linux/publish-csharp-hls-runtime.py --bundle-dir <absolute-new-directory-outside-core-checkout>
```

The command uses `dotnet publish src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release -r linux-x64 --self-contained true`, disables trimming and single-file bundling, and rejects source changes while publishing. The resulting directory contains:

```text
<bundle>/runtime/                         # complete Core apphost and dependency closure
<bundle>/csharp-hls-runtime-lock.json     # SHA-256 and byte length for each runtime file
```

The lock follows `circuitweave.csharp-hls-runtime-lock/v1` with `producer`, `rid=linux-x64`, `selfContained=true`, `sourceHead`, `sourceSnapshotSha256`, `fileCount`, `totalBytes`, and sorted `files[]` entries (`path`, `bytes`, `sha256`). The source snapshot hash commits to the canonical sorted path/length/content-SHA/executable-bit inventory of the checkout's tracked and non-ignored untracked files at publish time. The command prints the lock file SHA-256; pin that value in Studio's machine-local producer profile alongside the exact `sourceHead`, runtime directory, and lock file path. Core runtime bundle limits match the Studio reader (1,024 files, 128 MiB per file, 512 MiB aggregate).

Studio stages the locked runtime at `/runtime/core` and invokes its apphost with the frozen request:

```text
/runtime/core/CircuitWeave.Cli csharp-hls produce --request /input/request.json --request-sha256 <external-request-sha256> --workspace /output/workspace --producer-image-sha256 <locked-producer-image-sha256> --producer-source-snapshot-sha256 <locked-source-snapshot-sha256>
```

For requests with signed generator execution attestations, Studio appends the pinned `--generator-attestation-public-key`, `--generator-attestation-public-key-sha256`, and `--generator-attestation-key-id` arguments. The Core bundle contains the producer only; firtool, WSL system libraries and bubblewrap remain separately locked runtime inputs in Studio's host profile.

The Studio host validates the lock file's external SHA and every runtime file; its profile pins the source snapshot identity and the host receipt carries the staged producer image and source snapshot digests. The separately versioned SDK/MSBuild/reference-pack package used by `capture-project` is described in [capture runtime bundle](csharp-hls-capture-runtime-bundle.md).
