# Core C# HLS capture runtime bundle

`capture-project` needs a pinned .NET SDK/MSBuild tree and the exact framework reference pack. The self-contained producer bundle does not include these inputs. Build a separate capture runtime package from a Linux x64 .NET installation containing SDK `11.0.100` and both supported reference packs:

```text
python tools/linux/publish-csharp-hls-capture-runtime.py --dotnet-root <absolute-dotnet-root> --acquisition-receipt <receipt.json> --bundle-dir <absolute-new-directory>
```

For reproducible acquisition of the pinned official Linux x64 SDK inputs, use the checked-in input manifest and acquirer first:

```text
python tools/linux/acquire-csharp-hls-capture-runtime.py --cache-dir <absolute-cache> --dotnet-root <absolute-new-dotnet-root> --receipt <absolute-new-receipt.json>
python tools/linux/publish-csharp-hls-capture-runtime.py --dotnet-root <absolute-new-dotnet-root> --acquisition-receipt <absolute-new-receipt.json> --bundle-dir <absolute-new-bundle>
```

The v1 acquisition manifest pins the official SDK 11.0.100 archive and obtains only the `10.0.15` reference-pack subtree from SDK 10.0.404. The acquirer verifies each full archive SHA-512 before extraction, accepts regular files/directories and only internal file symlinks, bounds archive and expanded sizes, and emits an acquisition v2 receipt with the manifest digest, archive digests, member counts, expanded byte counts and a canonical SHA-256 tree identity. The publisher requires that receipt, verifies the selected SDK root matches its tree identity and manifest pin, then checks the copied stage against the same tree before publishing. Lock v3 carries the receipt SHA, manifest SHA and SDK tree identity; Studio verifies the tree identity against the locked deployment files. Receipt shape: [acquisition v2 schema](../schemas/csharp-hls-capture-runtime-acquisition.v2.schema.json). A cached archive can be used with `--offline`; cache contents are still verified. Neither acquisition nor bundle installs WSL/cgroup isolation or a signing key.

The package contains:

```text
<bundle>/dotnet/                            # complete SDK, MSBuild, muxer and reference packs
<bundle>/csharp-hls-capture-runtime-acquisition-receipt.json
<bundle>/csharp-hls-capture-runtime-lock.json
```

The `circuitweave.csharp-hls-capture-runtime-lock/v3` lock binds the SDK version, supported TFM/reference-pack pairs, acquisition receipt identity and every regular file's relative path, byte length, SHA-256 and executable bit. The publisher resolves only internal file symlinks into regular-file copies, rejects directory or escaping links, and preserves zero-length SDK files as pinned entries. It refuses unexpected SDK/reference-pack versions, oversized closures, and output paths that overlap the Core checkout or input SDK root. Current bounds are 20,000 files, 512 MiB per file and 4 GiB aggregate.
The exact JSON contracts are [csharp-hls-capture-runtime-lock.v3.schema.json](../schemas/csharp-hls-capture-runtime-lock.v3.schema.json) and [acquisition v2 schema](../schemas/csharp-hls-capture-runtime-acquisition.v2.schema.json); lock v2 remains readable for earlier bundles, and runtime lock v1 cannot represent all official SDK files.

Studio must validate the lock's external SHA-256 and every listed file before staging the `dotnet/` directory, then pass its absolute staged root to Core:

```text
/runtime/capture/dotnet/CircuitWeave.Cli csharp-hls capture-project --project <project.csproj> --tfm <net10.0|net11.0> --configuration <Debug|Release> --reference-pack <matching-pack-under-dotnet-root> --output <new-capture.json> --dotnet-root /runtime/capture/dotnet
```

Core requires the chosen reference-pack path to match the selected TFM and version under this same root. It invokes only the already allowlisted SDK evaluation targets; capture still reports `ProjectEvaluated`, which does not prove generator execution or HLS admission. The capture runtime lock proves deployed input-byte and acquisition-tree identity. It does not claim the SDK process is isolated; the Studio host remains responsible for the execution boundary and bounded receipt.

For local development, omitting `--dotnet-root` retains the current Core CLI runtime-root behavior. Studio production calls should always supply the separately locked capture runtime root. The producer bundle and capture runtime have distinct locks and identities because they serve different purposes and have different closure sizes.

## Observed capture closure in the WSL candidate (2026-11-30)

The route candidate at `/home/yuriy/cw-hls-handoff-20261130/installed-route` includes a capture lock with SHA-256 `a84b95dafcabecd5f54f0b29cc648e3024039953702cfdeb9e267dd183ac021a` and acquisition receipt SHA-256 `65f3dc8b42b9ae6e2ec9e8a481e6df7c329d459a0078765fd6abbaabd5b8a002`. The receipt binds tree SHA-256 `dac7a51c39bb02737582c3ac115993017a633cce1ea015d8a0f5475b1f2b34cb`, 6,363 files and 776,936,035 bytes; the lock carries SDK `11.0.100` plus reference packs `10.0.15` and `11.0.0`. The composed route lock references these exact capture lock, receipt, manifest and tree identities.

These are verified local handoff inputs, not a portable release: the route and all components were built/staged under a dirty Core worktree in an ext4 copy with file modes normalized from the Git index because DrvFs reports `777`. The installed path and lock are machine-local. No Studio host profile/pin update followed; delegated cgroup provisioning and fresh budget attestation, signing-key and trusted-public-key pins remain absent. Capture-lock verification proves the staged SDK bytes and acquisition-tree identity only; it does not qualify Core project capture, generator isolation or a live Studio launch.
