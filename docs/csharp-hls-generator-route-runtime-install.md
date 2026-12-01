# Installing a composed C# HLS generator-route runtime

The route lock binds the complete runtime inventory. Installation requires the exact lock bytes and an independently supplied SHA-256. The installer verifies the nested Core, capture, acquisition, system-runtime, and cgroup-helper links supported by the lock schema, then verifies every listed file's size and SHA-256, executable marker, inventory totals, and absence of unlisted files. It stages the bundle and publishes it with an atomic no-replace directory move. A successful install proves closure integrity against the supplied pin. It does not authenticate the upstream origin or establish redistribution rights.

## Install

For a Windows Studio host, use `tools/windows/Install-CSharpHlsGeneratorRouteRuntime.ps1`. It verifies route and component locks, copies and rehashes the bundle, restores POSIX mode bits through the selected WSL distribution, and publishes with `Directory.Move`:

```powershell
& .\tools\windows\Install-CSharpHlsGeneratorRouteRuntime.ps1 `
  -BundleDirectory <composed-bundle> `
  -LockSha256 <external-route-lock-sha256> `
  -InstallDirectory <new-Windows-directory> `
  -WslDistributionName Ubuntu `
  -CoreRuntimeLockFile <core-lock> `
  -CaptureRuntimeLockFile <capture-lock> `
  -CaptureRuntimeAcquisitionReceiptFile <capture-acquisition-receipt>
```

The Linux installer is `tools/linux/install-csharp-hls-generator-route-runtime.py`. For a DrvFs destination it uses `renameat2(RENAME_NOREPLACE)` and falls back to Windows PowerShell `Directory.Move` only when DrvFs lacks that primitive. WSL must expose `wslpath` and executable Windows interop. This host's `/etc/wsl.conf` sets DrvFs `fmask=0111`, which prevents direct execution of mounted Windows binaries. The v10 install used a temporary executable DrvFs mount and PowerShell path shim. The temporary mount and shim were removed afterward.

## Host pins and route profile

Generate host pins from the installed bytes with the installed Core CLI on the qualified Linux host:

```text
<installed>/runtime/capture/dotnet/dotnet \
  <installed>/runtime/core/CircuitWeave.Cli.dll csharp-hls generator-host-pins \
  --runtime-root <installed>/runtime/capture/dotnet \
  --driver-root <installed>/runtime/core \
  --bwrap <installed>/runtime/usr/bin/bwrap \
  --cpu-quota-micros <n> --cpu-period-micros <n> \
  --memory-bytes <n> --processes <n> --wall-ms <n> \
  --max-generated-sources <n> --max-generated-bytes <n> \
  --max-output-bytes <n> --output <new-host-pins.json>
```

Generate the Studio route-profile v3 fragment with `tools/linux/generate-csharp-hls-generator-route-profile.py`. Supply the installed runtime, lock and external lock SHA, host pins, trusted public key, signing key ID, canonical distro release, registered WSL alias, and provisioned cgroup/work/budget/signing-key paths. The four `--profile-*` arguments must contain Windows absolute paths because Studio opens the runtime, lock, host pins, and public key through Windows file APIs. The generated profile is a separate artifact and must be admitted by the current non-WinUI Studio route-profile gate before the outer producer host profile is updated.

The v10 route-profile v3 fragment was generated and verified in WSL Ubuntu 26.04 from the installed bytes. It is at `artifacts/csharp-hls-generator-route-handoff-20261201/csharp-hls-generator-route-profile.v10.json`, SHA-256 `4f0a1eef4ccf971ac06cdc3a52921041166aa2add8f608a509b97947d63e18da`. The generator checked the external route-lock pin `d69b509f838105ada7c85b71275fe953ae4d62f792891a655081aad4ab0d75f6`, all 7,423 files / 998,613,600 bytes, the recomputed host pins `d56d2525b5ade58efd21d711cefa105b84d0e551ef594d04e9df5b4ea0c6fd45`, and trusted public-key pin `41c4a4e9e1636e4223d1e5eb76d87062fea4025fec90e6f843498a3651fdaa47`. The profile names registered WSL alias `Ubuntu` and canonical release `Ubuntu-26.04`.

Studio's direct non-WinUI runtime gate passed for the installed `runtime` directory, reporting identity `80F454D3718692508060BCBA08F5A74B5F5FA130740B3BC6C8E13DAF6BAED590`; its log is `CircuitWeave-Studio-main/artifacts/csharp-hls-finalhandoff10/runtime-gate.log`. The route-profile gate and outer producer host-profile gate remain separate. Keep the candidate inactive until those gates pass.

The host preflight command `tools/linux/provision-csharp-hls-generator-host-v1.py --check` returned `HostPrerequisitesValidated`. The configured systemd service, delegated cgroup limits, WSL global limits, and existing signing/trusted-key pair matched. The missing `/run/cw-roslyn-budget-attestations` directory was created root-owned with mode `0700`. A fresh budget attestation was not part of this check and must be issued immediately before a host execution.

## Compatibility and status labels

Use the lock schemas and readers in the current tree. Route locks v8 and v9 carry capture-acquisition and cgroup-helper provenance links respectively. Route-profile v3 carries `wslDistributionName` separately from the canonical distro release. Keep `CandidateOnly`, `NotRun`, and `NotEstablished` labels where independent evidence is absent. A producer success does not establish RTL correctness or target qualification.
