# Installing a composed C# HLS generator-route runtime

The route lock binds the complete runtime inventory. Installation requires the exact lock bytes and an independently supplied SHA-256. The installer verifies the nested Core, capture, acquisition, system-runtime, and cgroup-helper links supported by the lock schema, then verifies every listed file's size and SHA-256, executable marker, inventory totals, and absence of unlisted files. It stages the bundle and publishes it with an atomic no-replace directory move. A successful install proves closure integrity against the supplied pin. It does not authenticate the upstream origin or establish redistribution rights.

## Current selected route and side-by-side replay candidate · 2026-12-03

The selected active Studio route is the attach-hardened Core image `3aab218fc97cb709f3a02602fd398c2ee1f571376acbcb75a2f44fc2e9d46bf`, Core lock `d0bb5545380ae15a8a01b421f1e2290b06d5eca0481a1b97ae0e275409d8ef58`, and route lock `017885d6f2346af7c2d9a139b0f05a0b502aa3bbd8003c02939fc0f15a416175` (7,405 files / 997,910,637 bytes). Installed identity is `F850A8B658BE6193643A76E9F26BC02522FD24D7F756BBA77D086F56272983BB`; host pins SHA `316816a04dd710ef219ade75d82ec238e8456e7d26a287f0442fd0f1b4b12f1d`, route profile SHA `d832ddf0f5c49382b5941b97213b7af800cc4b5c6761d18f80fe61bd8c49dad5`. Runtime, profile, host-profile, non-WinUI Smoke and ordinary loader gates passed for this machine-local route. Its source-to-image repeatability evidence is in [Core runtime handoff](csharp-hls-runtime-bundle.md#selected-attach-hardened-route-image--prior-core-publisher-refresh--2026-12-03).

A separate inactive side-by-side candidate uses image `f5f424f4fb60ccdce5be570444bc6bbe24ea6b2dedf44e4073b65c8a1087983e`, Core lock `48d5546292f5e5f1e32047f6f7440672ddde7d8030d6124d236f608f84877f31`, route lock `a394e5e9090d049bcc4c4e2764b79783032e0fef40dcbb80accbc645077f279d` (7,405 files / 997,917,293 bytes), installed identity `6F48C6F479CC3B582C9545D806F77C344F9B39719AD6D4F7C371C29AFE786740`, host-pins SHA `6441868079486e614b4c17c10df4c523628c23e9beeb82331b38b8abe06bf36b`, and route-profile SHA `c5a96d591721f3f1416852d9244a9d5697aedb2275fd8228f684e61edb46de30`. Its full capture-route → producer → ordinary loader replay passed and retained exact input bytes at [handoff](../artifacts/csharp-hls/route-attach-lineage-replay-20261203/retained-handoff.json); the complete non-WinUI suite also passed (312 assertions). The candidate has not replaced the selected active route.

These are machine-local installation and execution results, not a reproducible public distribution. The origin/provisioning assessment identifies remaining gaps in detached SDK signatures/signed provenance, CIRCT binary source-to-binary attestation, redistribution review, portable WSL/cgroup provisioning, signing-key custody and fresh capture-runtime extraction; see the [assessment](../../CircuitWeave-Studio-main/artifacts/csharp-hls-route-attach-hardened-20261203/origin-evidence/m6-m8-origin-provenance-assessment.v1.json).

## Historical v15 handoff (2026-12-03)

The v15 producer/route candidate was rebuilt from Core TempEnv snapshot SHA `573d430e1a65bf1092d8c34153dab508ac2230c905f2e09f8b35c28dfe4f5ce6`, with LF line endings restored for the two Linux-invoked Python helpers after v14 exposed the `python3\r` shebang failure. Producer image SHA `f18dbf9327c8628c3a6bb007e680e5b3e1265bff9e948993878a12a58da1fca1`; Core lock SHA `d77518a6b948b1d21f041d94a6a597d0f406716ab0fbea908c5d59c0fd804809`. Route lock `9d04bfbd74c94debfa6f98799f500f881eff535204e9b5753b20446017c21d2e`; 7,405 files / 997,847,001 bytes; Studio install identity `F6AA6516B939FEFA2619B51F7571CDCE0743BD167BC6844079B4EBC31C8F485E`. Non-WinUI runtime and route-profile gates passed. Host-pins SHA `16420c856ad1ff8b09238d6bcb52485be9492d0d632c4801d1f2affc8f8d647b`, with `execution: NotRun`; route-profile SHA `423fbe0f73e0b61732d0351bb00113ef1d1b0df8dd88e6900e2469e17ae14641` passed.

Exact raw capture `fb8da335c72210c852ba77c6a7d9d3e5aceb7a7facc46bb3f4688452c7bd171d` and typed context `137ee35e059b6aaf37c7c0388ca5959dd4665c3f922efe3af07fb6b45133d3b1` passed capture → route → request → producer → Studio loader. Attached capture `1ba26f8cbb054dd1bbb41c4dbb3b1ff59c2fcbfaaab548f4963679c1e5766264`, request `4e1dbc0605dfda5066fea855e382ed8de4cb3a0777cb7176db6225a4bcb204b2`, route receipt digest `f1646946c0f3be3e2b822944f16cebae7089f7276654f56b620d701b3afa5968`, manifest `85539beeb2044d842e8eaa5b6c512b7a06aa0594d7752f20ff7a66818a72c814`, snapshot `176ab13b50c4621f2c50fe620b8b4b4208e4c8d755c9c7196a8c2365501957f9`, atomic receipt v4 `7f15d1f72de0c5c2ab098f2b0d89d3dea383557ce4033fd13107653919c1a0a2`. The standard non-WinUI loader and separate tampered/incomplete mapping smoke passed; Core/Studio publication copies are byte-identical. Source→HWIR is `Partial` (6 selected-root-bound `Primary` rows), canonical HWIR SHA `a852ac61966c634458771b950ec641f814903a277b4c42344d4c86faf1b21e6a` is distinct from preview SHA `501f83d4af19c2673bc373777f9abd2ef78c12818bb87c2970014dcbff69918b`; RTL `d5fecbb6070b7dcf2d677f8ff59b89f51e3af2827b4d8064d5b94dcc83b495a` remains `CandidateOnly`, Source→RTL `Unmapped`, target qualification `NotEstablished`. See the [v15 handoff summary](../artifacts/csharp-hls/m0-8080-capture-20261202/live-handoff-v15-summary-20261203.json). Fresh host budget attestation was used for this run and is ephemeral; signing-key custody, provenance, redistribution and reproducible distribution remain `NotEstablished`. M0 remains blocked by universal HardwareBridge `CWHLS3001`.

## Historical v13 handoff (2026-12-02; superseded by v15)

v13 was rebuilt from an isolated snapshot with LF Linux entrypoints, composed and installed atomically. Route lock `57677d9a51083a27528e707324c2f1163b629d3d7743446235d33fbc649d9d27`; 7,405 files / 997,827,545 bytes; Studio install identity `96310FC786E54FF909C5771A689BF6E2071E9FC7FAE7B21B01828360166BD934`. Runtime and route-profile Studio non-WinUI gates passed. Exact capture route and standard loader passed, with atomic receipt v4 SHA `cbd1bd4b1705d28bbd806378228d27b2b151a298010a3127cfbe186ad6f46110`. This is a `CandidateOnly` producer result; Source→HWIR remains `Partial`, Source→RTL `Unmapped`, and target qualification `NotEstablished`. HardwareBridge's `CWHLS3001` import-pin contract still blocks a new approved capture. See the [v13 handoff receipt](../artifacts/csharp-hls/m0-8080-capture-20261202/generator-route-runtime-m6map-handoff-receipt-v13.json).

The non-WinUI runtime and route-profile validators were rerun against the installed v13 bytes; both passed with identity `96310FC786E54FF909C5771A689BF6E2071E9FC7FAE7B21B01828360166BD934`. Host pins matched the profile and live-route receipt at SHA `7d92b6f795199c13048ae4ae3c6df2fa9fec0cbe69ba93bd76468d7e4d2dcf53`. The host-pin command's `execution: NotRun` is expected: it computes pin digests but does not execute generators. The live route consumed those pins and passed. See the [non-WinUI recheck receipt](../../../CircuitWeave-Studio-main/artifacts/csharp-hls-m6map-2026-12-02/nonwinui-runtime-profile-recheck-v1.json); the fresh attestation was ephemeral, signing-key bytes were not read, and reproducible distribution remains `NotEstablished`.

The installed v13 route was reused without changing its runtime/profile pins for additional exact-root `GetHigh(int)` and `GetValue(byte, byte)` contexts. Their separate receipts record successful generator and ordinary Studio loader results; the `GetValue` receipt also records a full 65,536-vector independent Icarus pass with swapped-byte mutation detection. These are additional `CandidateOnly` slices over the existing exact capture and do not clear the fresh HardwareBridge `CWHLS3001` gate.

`GetHigh(ushort)` passed the same installed v13 route/profile and ordinary Studio loader. Its handoff receipt records 65,536 independent Icarus values with shift-offset mutation detection; publication remains `CandidateOnly`, Source→RTL `Unmapped`, and target qualification `NotEstablished`.

The current Ubuntu 26.04 host was rechecked and provisioned with `tools/linux/provision-csharp-hls-generator-host-v1.py --apply`; the [host provisioning receipt](../../../CircuitWeave-Studio-main/TempEnv/csharp-hls-host-provision-20261202/host-provisioning-receipt.json) has SHA-256 `4d237115aa6b96398b59b49dc43d07907ec7c5eb63f772eebb2ad636b4d95a1b`. It records the active systemd delegated service and a fresh host attestation (`6c493d65cbe18950170c5bac9bccc40a6eee1768445d28a19271bf842b914b4d`); the exact route separately minted its own fresh short-lived host budget attestation. The pinned v13 exact `GetParity` route and producer then resolved the corrected root span and refused array access with `HWR0407` ([refusal receipt](../artifacts/csharp-hls/m0-8080-capture-20261202/getparity-exact-root-v1/exact-root-route-producer-refusal-v1.json)). Host provisioning receipt `execution: NotRun` is expected; it provisions prerequisites only. Local key-to-public-pin verification does not establish key custody. Distribution provenance, redistribution and reproducible deployment remain `NotEstablished`.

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

Historical v10 profile evidence, superseded by the selected attach-hardened route above: the v10 route-profile v3 fragment was generated and verified in WSL Ubuntu 26.04 from the installed bytes. It is at `artifacts/csharp-hls-generator-route-handoff-20261201/csharp-hls-generator-route-profile.v10.json`, SHA-256 `4f0a1eef4ccf971ac06cdc3a52921041166aa2add8f608a509b97947d63e18da`. The generator checked the external route-lock pin `d69b509f838105ada7c85b71275fe953ae4d62f792891a655081aad4ab0d75f6`, all 7,423 files / 998,613,600 bytes, the recomputed host pins `d56d2525b5ade58efd21d711cefa105b84d0e551ef594d04e9df5b4ea0c6fd45`, and trusted public-key pin `41c4a4e9e1636e4223d1e5eb76d87062fea4025fec90e6f843498a3651fdaa47`. The profile names registered WSL alias `Ubuntu` and canonical release `Ubuntu-26.04`.

Studio's direct non-WinUI runtime gate passed for the installed `runtime` directory, reporting identity `80F454D3718692508060BCBA08F5A74B5F5FA130740B3BC6C8E13DAF6BAED590`; its log is `CircuitWeave-Studio-main/artifacts/csharp-hls-finalhandoff10/runtime-gate.log`. At v10, the route-profile and outer producer host-profile gates were still separate and the candidate was inactive. Later v15 and attach-hardened route gates supersede that state; use the current route section at the top of this document.

Historical v10 host-preflight observation (not a durable provisioning claim): `tools/linux/provision-csharp-hls-generator-host-v1.py --check` returned `HostPrerequisitesValidated`. The configured systemd service, delegated cgroup limits, WSL global limits, and existing signing/trusted-key pair matched. At that time the missing `/run/cw-roslyn-budget-attestations` directory was created root-owned with mode `0700`; it did not persist across WSL lifetime changes. A later exact GetParity route stopped with `CWHLS4001` when the directory was absent. Provisioning it and issuing a fresh short-lived budget attestation are immediate pre-run host steps, separate from runtime/profile gates and reproducible distribution.

## Compatibility and status labels

## Historical v11 clean reinstall verification (2026-12-02; superseded by v15 above)

The exact v11 bundle was reinstalled to a fresh Studio `TempEnv` location after the older installed copy failed closure verification due to unlisted Python `.pyc` cache files. The clean destination passed the complete-closure gate: 7,405 files / 997,823,580 bytes; route-lock SHA-256 `5342755d58d26b253838e29c5af95dac0c0c512e89fbb0c88796efe726aaed78`; installed identity `C3E89024EC0D28BD9FE2F8F534E945881895CD702245223FF77CB212BA295ECF`. Studio route-profile and outer host-profile gates passed with a firtool-pinned request. Host gate log is `CircuitWeave-Studio-main/TempEnv/v11-reinstall-20261202/host-profile-gate-clean.log` (SHA-256 `2ee14525f38b20efabe74d8438eb1f376feb772cd42605d43c3286efe62ac350`).

The first live attempts refused `CWHLS4001` because `/run/cw-roslyn-budget-attestations` is ephemeral and WSL exited between setup and route launch. A successful retry kept the same Ubuntu instance alive; the route wrapper minted its short-lived budget/pin pair and exact capture → producer → Studio loader completed. The retained log is `CircuitWeave-Studio-main/TempEnv/csharp-hls-live-getlow-clean-20261202/live-host-v4-retry.log` (SHA-256 `d103bf5d6f345d6ee76a5a737aa3ab9708187d1b9ff669199f22fe7eee00abc4`). At v11 the active product profile remained unchanged; v13 above is the current route. This establishes machine-local execution only; archive provenance, redistribution and deployment remain `NotEstablished`.

## Compatibility and status labels

Use the lock schemas and readers in the current tree. Route locks v8 and v9 carry capture-acquisition and cgroup-helper provenance links respectively. Route-profile v3 carries `wslDistributionName` separately from the canonical distro release. Keep `CandidateOnly`, `NotRun`, and `NotEstablished` labels where independent evidence is absent. A producer success does not establish RTL correctness or target qualification.

## v12 historical installed handoff (2026-12-02)

The M6 mapping validator is present in Core producer image `8f8e2b8c5862cd826b3ba112d6fd33bf4a0b37bb2895a7a2869e20afe265610f`, source snapshot `870668911048c4105e0014855e4d1cd5d0d8cc4d0a17133517f8a6bf846bc49b`. The composed v12 route lock is `20e8c1ea692d618685b4d40b57adfc264b9f4827ba214f5fe99dba7147f5feec` (7,405 files / 997,828,169 bytes), installed at `CircuitWeave-Studio-main/TempEnv/CSharpHlsGeneratorRoute-m6map-2026-12-02`. Studio non-WinUI closure gate passed with identity `BE3A66E8EBEF16190BAA025D604E94C6B384AE7E549375EFDF320CC4AC5D9094`; route-profile gate passed for profile SHA `d2c6df220003f158b3dfffc57598068b15ca8246340c39a00b7557904a488e8a`; firtool-pinned outer host-profile gate passed for request SHA `33813e77049bbb754aae38b5ced9ef15cbb0cde8bb2afab406cba8b36c242af9`. Host pins SHA `2164eef72008109ead82dba49b3c1cbb316b3b94fda9fb3e3b7379eef812c89b`.

The v12 exact-capture producer/loader replay is `NotRun`. The older v11 live publication is not evidence that v12 mapping code produced its mapping rows. Short-lived WSL budget attestation must be minted for each live run; distribution provenance, signing, WSL/cgroup provisioning and target qualification remain separate acceptance items.
