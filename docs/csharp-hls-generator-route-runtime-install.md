# Installing a composed C# HLS generator-route runtime

`tools/linux/install-csharp-hls-generator-route-runtime.py` installs an already composed generator-route bundle into a new directory. It accepts the source runtime directory, its lock file, and the lock file's SHA-256 obtained through a separate trusted channel:

```text
python tools/linux/install-csharp-hls-generator-route-runtime.py \
  --runtime-dir <bundle>/runtime \
  --lock-file <bundle>/csharp-hls-generator-route-runtime-lock.json \
  --lock-sha256 <externally-pinned-lock-sha256> \
  --install-dir <new-absolute-directory>
```

The installer accepts legacy lock v1 and provenance-bound lock v2. V2 verifies `sourceHead`, Core source snapshot, the composite producer-image identity against every locked `core/` file, the Python closure against its sorted locked path list, and the shape/consistency of component-lock and capture acquisition pins. Those nested component lock SHAs are provenance references committed by the externally pinned route-lock bytes; this installer does not claim to authenticate their release origin. Both versions validate the external route-lock digest, every listed file's size and SHA-256, counters, executable markers, and that the runtime tree contains exactly the locked regular files with no symlink or reparse-point path components. The installer stages the copy beside the destination and publishes the complete `runtime/` plus lock pair with an atomic no-replace directory rename (`renameat2(RENAME_NOREPLACE)` on Linux; Windows `os.rename` semantics). Existing destinations are refused even if created after the initial check. Other operating systems are refused because the installer has no verified no-replace primitive there. The output summary reports the copied lock digest, Core source snapshot, file count, and byte count.

This command installs local input bytes; it does not fetch a release, authenticate where the bytes originated, create a Studio host profile, provision WSL/cgroup prerequisites, or provision a generator-attestation signing key. Those remain separate handoff steps. A successful install proves only that the input closure matched the externally supplied lock digest at installation time.

## Route profile fragment

After installation, `tools/linux/generate-csharp-hls-generator-route-profile.py` emits route-profile v1 for a legacy lock v1, or v2 for provenance-bound lock v2. For v2 it carries the exact Core `sourceHead` and producer image SHA from the verified route lock. The generator revalidates the installed runtime against the lock and its external SHA, then requires explicit host pins, the trusted public key, key ID, WSL distribution, and all four WSL host paths. The generated fragment contains the route profile fields only; it is not the complete Studio producer host profile and does not provision those host paths or keys. The signing private key must be provisioned independently and must match the trusted public key/key ID. Example:

```text
python tools/linux/generate-csharp-hls-generator-route-profile.py \
  --runtime-dir <installed>/runtime \
  --lock-file <installed>/csharp-hls-generator-route-runtime-lock.json \
  --lock-sha256 <externally-pinned-lock-sha256> \
  --host-pins <absolute-host-pins-file> \
  --trusted-public-key <absolute-public-key-file> \
  --signing-key-id <key-id> --distribution Ubuntu-24.04 \
  --cgroup-root-wsl /sys/fs/cgroup/circuitweave \
  --work-root-wsl /var/lib/circuitweave/work \
  --budget-directory-wsl /var/lib/circuitweave/budget \
  --signing-key-wsl /etc/circuitweave/key \
  --output <new-absolute-profile-path>
```

The output is created without replacement. Host-pins and public-key SHA-256 values are calculated from the supplied files; all other host inputs remain explicitly caller-supplied. The resulting profile fragment still must be paired with a Studio producer host profile whose attestation key pins agree, and with a host where the configured cgroup/budget/signing-key prerequisites are actually provisioned.

## Studio profile handoff

Studio ToolProviders reads producer host profile v4 and a separate generator-route profile. Route-lock/profile v2 now bind `sourceHead` and the composite producer image, while component-lock/acquisition pins are carried in the route lock. The generator still emits only a route-profile fragment; the full Studio producer host profile and its Core/capture/firtool/launcher pin updates remain Studio/host-packaging work. WSL/cgroup limits, delegated service provisioning, and signing-key permissions remain external host prerequisites. See the generator script tests for v1 compatibility, v2 provenance checks, stale-lock/runtime refusal, and no-replacement behavior.
