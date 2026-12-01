# Core C# HLS runtime bundles

## Core runtime

`tools/linux/publish-csharp-hls-runtime.py` publishes the Core CLI as self-contained `linux-x64` and creates `csharp-hls-runtime-lock.json`. The current publisher emits lock v4. The lock binds runtime file paths, lengths, SHA-256 values, executable bits, the source snapshot, and producer image. Older lock versions remain supported by the corresponding readers. The contract is defined in `schemas/csharp-hls-runtime-lock.v4.schema.json`.

Publish into a new directory outside the checkout:

```text
python tools/linux/publish-csharp-hls-runtime.py --repo <core-checkout> --bundle-dir <new-absolute-directory> --dotnet <pinned-dotnet-11.0.100>
```

When publishing a capture-linked route, supply the verified capture runtime bundle and its external lock SHA as documented by the publisher's `--help`. Record the emitted Core lock SHA, source snapshot SHA, producer image SHA, SDK/toolchain identity, file count, and total bytes alongside the artifact. Do not treat expected archive pins as proof that extracted bytes came from that archive.

## Current route handoff

The current machine-local candidate is in `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main\TempEnv\Relocated-AppData\CircuitWeaveStudio\CSharpHlsGeneratorRoute-finalhandoff10-2026-12-01`.

- Core lock SHA-256 `3c67631b5c0b317c40b0a6e405968db6c39bb055dd3b57bc59547ec96652ec57`
- Core source snapshot SHA-256 `773375d422faa20511aa512667894d29849c280e952f117847a5ef0b52cdd63c`
- Producer image SHA-256 `40ee58254c6c03bdeac628b9e7e862d244e4d61094a91f11d9852b9e8903ec34`
- Route lock SHA-256 `d69b509f838105ada7c85b71275fe953ae4d62f792891a655081aad4ab0d75f6`
- Route inventory 7,423 files / 998,613,600 bytes
- Installed host pins SHA-256 `d56d2525b5ade58efd21d711cefa105b84d0e551ef594d04e9df5b4ea0c6fd45`
- Route lock contract `circuitweave.studio.csharp-hls-generator-route-runtime-lock/v9`
- Generated route profile `artifacts/csharp-hls-generator-route-handoff-20261201/csharp-hls-generator-route-profile.v10.json`, SHA-256 `4f0a1eef4ccf971ac06cdc3a52921041166aa2add8f608a509b97947d63e18da`

The route-profile generator completed in WSL Ubuntu 26.04 after verifying the installed route lock against the external SHA, all 7,423 installed files, host pins against the installed runtime and current Ubuntu host tree, and the trusted public-key pin. Studio's non-WinUI runtime and route-profile gates passed for the installed `runtime` directory with 7,423 files / 998,613,600 bytes and runtime identity `80F454D3718692508060BCBA08F5A74B5F5FA130740B3BC6C8E13DAF6BAED590`; logs are `CircuitWeave-Studio-main/artifacts/csharp-hls-finalhandoff10/runtime-gate.log` and `route-profile-gate.log`. Studio's outer host-profile gate also passed for the v10 candidate local profile and request SHA `03571c0f405cf7a93119266a0c24fd1715b9d23bf38c10cf521d2c2c68e0055a`; it verified Core runtime, WSL runtime, the 118-file firtool closure and cgroup-v2/bubblewrap profile (`host-profile-gate.log`). Route→producer admission/live route remains pending; fresh host budget attestation remains `NotRun`. The active machine-local producer profile still references the previous v9 installation. Keep v10 as `CandidateOnly` until route→producer admission and the separate provenance/deployment prerequisites pass.

The bundle uses locally acquired component bytes. Its lock proves byte identity against the supplied lock SHA. Authenticated upstream provenance and redistribution approval remain unestablished. Do not describe this machine-local candidate as a reproducible public distribution.

## Host prerequisites

The v10 profile targets registered WSL alias `Ubuntu` and canonical release `Ubuntu-26.04`. Host preflight returned `HostPrerequisitesValidated` for systemd, delegated cgroup limits, WSL global limits, and the existing signing/trusted-key pair. The previously missing `/run/cw-roslyn-budget-attestations` directory was created root-owned with mode `0700`. A fresh budget attestation is short-lived and must be issued immediately before a host run. Host preflight and profile generation do not establish successful generator execution.

For capture, see [capture runtime bundle](csharp-hls-capture-runtime-bundle.md). For installation and profile generation, see [generator-route runtime installation](csharp-hls-generator-route-runtime-install.md).
