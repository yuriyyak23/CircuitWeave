#!/usr/bin/env python3
"""Provision the versioned WSL2 cgroup host profile used by the C# HLS route.

This command owns only four exact systemd files. It never writes .wslconfig, creates
files under /sys/fs/cgroup, or creates/replaces a signing key. Existing differing
files are refused unless their exact prior SHA-256 is supplied and a root-only
backup directory is selected. Host receipts are machine-local structural evidence.
"""
from __future__ import annotations

import argparse
import datetime as dt
import hashlib
import json
import os
from pathlib import Path, PurePosixPath
import re
import shutil
import stat
import subprocess
import sys
from typing import Callable


SCHEMA = "circuitweave.csharp-hls-generator-host-provision-receipt/v1"
PROFILE_VERSION = "csharp-hls-generator-host-profile/v1"
SERVICE = "cw-roslyn-host.service"
EXPECTED_CGROUP = "/cw.slice/cw-roslyn.slice/cw-roslyn-host.slice/cw-roslyn-host.service"
SERVICE_REL = "etc/systemd/system/cw-roslyn-host.service"
SLICE_REL = "etc/systemd/system/cw-roslyn-host.slice"
SERVICE_DROPIN_REL = "etc/systemd/system/cw-roslyn-host.service.d/resources.conf"
SLICE_DROPIN_REL = "etc/systemd/system/cw-roslyn-host.slice.d/resources.conf"
APPROVED_SERVICE_CPU_QUOTA = 50_000
SERVICE_CPU_PERIOD = 100_000
SERVICE_MEMORY_BYTES = 2 * 1024**3
PARENT_CPU_QUOTA = 800_000
PARENT_MEMORY_BYTES = 12 * 1024**3
MAX_PIDS = 128
WSL_MEMORY_BYTES = 16 * 1024**3


class ProvisionError(RuntimeError):
    pass


def sha256(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def require(condition: bool, message: str) -> None:
    if not condition:
        raise ProvisionError(message)


def _is_root() -> bool:
    # The provisioner itself is Linux-only; this fallback keeps pure filesystem
    # tests runnable on Windows without weakening the live-host root gate.
    geteuid = getattr(os, "geteuid", None)
    return geteuid is not None and geteuid() == 0


def templates(repo_root: Path) -> dict[str, bytes]:
    """Load immutable v1 templates from this script's adjacent version directory."""
    source = repo_root / "tools/linux/host-profile-v1"
    mapping = {
        SERVICE_REL: "cw-roslyn-host.service",
        SLICE_REL: "cw-roslyn-host.slice",
        SERVICE_DROPIN_REL: "cw-roslyn-host.service.d.resources.conf",
        SLICE_DROPIN_REL: "cw-roslyn-host.slice.d.resources.conf",
    }
    result: dict[str, bytes] = {}
    for destination, name in mapping.items():
        path = source / name
        if path.is_symlink() or not path.is_file():
            raise ProvisionError(f"versioned host template is missing or linked: {path}")
        data = path.read_bytes()
        if not 1 <= len(data) <= 16 * 1024:
            raise ProvisionError(f"versioned host template is outside its size bound: {path}")
        if not data.endswith(b"\n") or b"\r" in data:
            raise ProvisionError(f"versioned host template must use canonical LF bytes: {path}")
        result[destination] = data
    return result


def template_closure_sha(template_map: dict[str, bytes]) -> str:
    digest = hashlib.sha256()
    for relative, data in sorted(template_map.items()):
        encoded = relative.encode("ascii")
        digest.update(len(encoded).to_bytes(4, "little"))
        digest.update(encoded)
        digest.update(len(data).to_bytes(8, "little"))
        digest.update(hashlib.sha256(data).digest())
    return digest.hexdigest()


def rooted(root: Path, absolute: str) -> Path:
    path = Path(absolute)
    if not path.is_absolute():
        raise ProvisionError("host paths must be absolute")
    if root == Path("/"):
        return path
    return root / str(path).lstrip("/")


def ensure_plain_file(path: Path, label: str, max_bytes: int = 1024 * 1024) -> bytes:
    if path.is_symlink() or not path.is_file():
        raise ProvisionError(f"{label} is missing, linked, or not a regular file: {path}")
    info = path.stat(follow_symlinks=False)
    if not 1 <= info.st_size <= max_bytes:
        raise ProvisionError(f"{label} is outside its byte bound: {path}")
    return path.read_bytes()


def validate_wslconfig(path: Path) -> tuple[str, dict[str, str]]:
    data = ensure_plain_file(path, "Windows .wslconfig", 64 * 1024)
    try:
        text = data.decode("utf-8-sig", errors="strict")
    except UnicodeDecodeError as exc:
        raise ProvisionError("Windows .wslconfig must be valid UTF-8") from exc
    section = ""
    settings: dict[str, str] = {}
    for raw in text.splitlines():
        line = raw.split("#", 1)[0].split(";", 1)[0].strip()
        if not line:
            continue
        if line.startswith("[") and line.endswith("]"):
            section = line[1:-1].strip().lower()
            continue
        if "=" in line:
            key, value = line.split("=", 1)
            if section == "wsl2":
                settings[key.strip().lower()] = value.strip().lower()
    expected = {"memory": "16gb", "processors": "8", "swap": "0"}
    for key, value in expected.items():
        if settings.get(key) != value:
            raise ProvisionError(
                f"Windows .wslconfig [wsl2] requires {key}={value}; observed {settings.get(key, '<missing>')}. "
                "Update the Windows host file and restart WSL before provisioning."
            )
    return sha256(data), settings


def _read_cpu_max(path: Path) -> tuple[int, int]:
    try:
        quota, period = path.read_text(encoding="ascii").strip().split()
        if quota == "max":
            raise ValueError("unlimited")
        return int(quota), int(period)
    except (OSError, ValueError) as exc:
        raise ProvisionError(f"finite cgroup cpu.max is required: {path}") from exc


def _require_capacity(parent: Path, cpu: int, period: int, memory: int, pids: int) -> None:
    parent_cpu, parent_period = _read_cpu_max(parent / "cpu.max")
    if parent_cpu * period < cpu * parent_period:
        raise ProvisionError("parent cgroup CPU capacity is below the host profile cap")
    for name, needed in (("memory.max", memory), ("pids.max", pids)):
        try:
            raw = (parent / name).read_text(encoding="ascii").strip()
            if raw != "max" and int(raw) < needed:
                raise ProvisionError(f"parent cgroup {name} capacity is below the host profile cap")
        except OSError as exc:
            raise ProvisionError(f"parent cgroup control is missing: {parent / name}") from exc


def _read_mountinfo(path: Path) -> tuple[str, str]:
    found = []
    try:
        lines = path.read_text(encoding="utf-8").splitlines()
    except OSError as exc:
        raise ProvisionError("cgroup v2 mountinfo is unavailable") from exc
    for line in lines:
        fields = line.split()
        if "-" not in fields:
            continue
        sep = fields.index("-")
        if len(fields) > sep + 2 and fields[sep + 1] == "cgroup2":
            found.append((fields[3].replace("\\040", " "), fields[4].replace("\\040", " ")))
    if len(found) != 1:
        raise ProvisionError("expected exactly one cgroup-v2 mount")
    return found[0]


def _validate_effective_global_caps(root: Path) -> dict[str, int]:
    cpu_count = os.cpu_count()
    require(cpu_count == 8,
            f"effective WSL CPU count must be 8 (observed {cpu_count}); update .wslconfig and restart WSL")
    try:
        rows = (root / "proc/meminfo").read_text(encoding="ascii").splitlines()
        values = {row.split(":", 1)[0]: int(row.split()[1]) * 1024
                  for row in rows if ":" in row and len(row.split()) >= 2}
        memory = values["MemTotal"]
        swap = values["SwapTotal"]
    except (OSError, KeyError, ValueError) as exc:
        raise ProvisionError("effective WSL memory/swap evidence is unavailable") from exc
    require(memory <= WSL_MEMORY_BYTES,
            f"effective WSL memory exceeds 16 GiB ({memory} bytes); update .wslconfig and restart WSL")
    require(swap == 0,
            f"effective WSL swap must be disabled (observed {swap} bytes); update .wslconfig and restart WSL")
    return {"cpuCount": cpu_count, "memoryTotalBytes": memory, "swapTotalBytes": swap}


def systemctl_output(systemctl_bin: str, *args: str) -> str:
    try:
        completed = subprocess.run([systemctl_bin, *args], check=True, stdout=subprocess.PIPE,
                                   stderr=subprocess.PIPE, text=True, timeout=15)
        return completed.stdout.strip()
    except (OSError, subprocess.SubprocessError) as exc:
        raise ProvisionError(f"systemctl {' '.join(args)} failed") from exc


def validate_effective_host(root: Path, systemctl_bin: str, wslconfig: Path) -> dict:
    proc1 = root / "proc/1/comm"
    try:
        require(proc1.read_text(encoding="ascii").strip() == "systemd", "systemd is not PID 1")
    except OSError as exc:
        raise ProvisionError("systemd PID 1 evidence is missing") from exc
    require(systemctl_output(systemctl_bin, "is-active", SERVICE) == "active",
            "cw-roslyn-host.service is not active after restart")
    props = systemctl_output(systemctl_bin, "show", SERVICE, "-p", "ControlGroup", "-p", "Delegate",
                             "-p", "DelegateSubgroup", "-p", "CPUQuotaPerSecUSec", "-p", "MemoryMax",
                             "-p", "MemorySwapMax", "-p", "TasksMax")
    values = dict(line.split("=", 1) for line in props.splitlines() if "=" in line)
    require(values.get("ControlGroup") == EXPECTED_CGROUP, "service cgroup path does not match the v1 profile")
    require(values.get("Delegate") == "yes" and values.get("DelegateSubgroup") == "anchor",
            "service must have Delegate=yes and DelegateSubgroup=anchor")

    cgroup_root = root / "sys/fs/cgroup" / EXPECTED_CGROUP.lstrip("/")
    parent = cgroup_root.parent
    require(cgroup_root.is_dir() and not cgroup_root.is_symlink(), "systemd did not create the delegated service cgroup")
    require(parent.is_dir() and not parent.is_symlink(), "systemd parent slice cgroup is missing")
    controllers = set((cgroup_root / "cgroup.controllers").read_text(encoding="ascii").split())
    enabled = set((cgroup_root / "cgroup.subtree_control").read_text(encoding="ascii").split())
    require(controllers >= {"cpu", "memory", "pids"}, "service cgroup is missing cpu/memory/pids controllers")
    require(enabled >= {"cpu", "memory", "pids"}, "service cgroup has not delegated cpu/memory/pids")
    cpu, period = _read_cpu_max(cgroup_root / "cpu.max")
    require(cpu == APPROVED_SERVICE_CPU_QUOTA and period == SERVICE_CPU_PERIOD,
            "service CPU limit must be exactly 50% per 100 ms")
    require(int((cgroup_root / "memory.max").read_text(encoding="ascii").strip()) == SERVICE_MEMORY_BYTES,
            "service memory limit must be exactly 2 GiB")
    require(int((cgroup_root / "memory.swap.max").read_text(encoding="ascii").strip()) == 0,
            "service swap must be disabled")
    pids = int((cgroup_root / "pids.max").read_text(encoding="ascii").strip())
    require(pids == MAX_PIDS, "service pids limit must be exactly 128")
    parent_cpu, parent_period = _read_cpu_max(parent / "cpu.max")
    require(parent_cpu * 100_000 >= PARENT_CPU_QUOTA * parent_period,
            "parent slice must provide at least 8 CPU cores")
    parent_memory = (parent / "memory.max").read_text(encoding="ascii").strip()
    require(parent_memory != "max" and int(parent_memory) >= PARENT_MEMORY_BYTES,
            "parent slice must provide at least 12 GiB memory")
    _require_capacity(parent, cpu, period, SERVICE_MEMORY_BYTES, pids)

    mount_root, mount_point = _read_mountinfo(root / "proc/self/mountinfo")
    require(mount_point == "/sys/fs/cgroup", "cgroup v2 mount point must be /sys/fs/cgroup")
    wsl_sha, wsl_settings = validate_wslconfig(wslconfig)
    global_caps = _validate_effective_global_caps(root)
    return {
        "serviceCgroup": str(cgroup_root), "serviceCpuQuotaMicros": cpu,
        "serviceCpuPeriodMicros": period, "serviceMemoryMaxBytes": SERVICE_MEMORY_BYTES,
        "serviceMemorySwapMaxBytes": 0, "servicePidsMax": pids,
        "parentCpuQuotaMicros": parent_cpu, "parentCpuPeriodMicros": parent_period,
        "parentMemoryMaxBytes": int(parent_memory), "parentPidsMax": (parent / "pids.max").read_text(encoding="ascii").strip(),
        "cgroupV2MountRoot": mount_root, "wslconfigSha256": wsl_sha,
        "wslconfigSettings": wsl_settings, "systemdServiceState": "active",
        "effectiveGlobalCaps": global_caps,
    }


def verify_signing_key_pair(private_key: Path, trusted_public_key: Path,
                            trusted_public_key_sha256: str, key_id: str,
                            openssl: str = "openssl", require_root_owner: bool = True) -> str:
    if not re.fullmatch(r"[a-f0-9]{64}", trusted_public_key_sha256):
        raise ProvisionError("trusted public-key SHA-256 must be lowercase hex")
    if not key_id or len(key_id) > 128 or any(ord(char) < 0x20 for char in key_id):
        raise ProvisionError("signing key ID must be nonempty and at most 128 printable characters")
    for path, label in ((private_key, "signing private key"), (trusted_public_key, "trusted public key")):
        if path.is_symlink() or not path.is_file():
            raise ProvisionError(f"{label} is missing, linked, or not regular: {path}")
    private_info = private_key.stat(follow_symlinks=False)
    if require_root_owner and private_info.st_uid != 0:
        raise ProvisionError("signing private key must be owned by root")
    if stat.S_IMODE(private_info.st_mode) != 0o600:
        raise ProvisionError("signing private key must have mode 0600")
    private_bytes = ensure_plain_file(private_key, "signing private key", 64 * 1024)
    public_bytes = ensure_plain_file(trusted_public_key, "trusted public key", 64 * 1024)
    if sha256(public_bytes) != trusted_public_key_sha256:
        raise ProvisionError("trusted public-key bytes do not match the external SHA-256 pin")
    private_der = _openssl_public_der(openssl, private_key, private=True)
    public_der = _openssl_public_der(openssl, trusted_public_key, private=False)
    if not private_der or private_der != public_der:
        raise ProvisionError("signing private key does not match the pinned trusted public key")
    # Keep private bytes alive only long enough to make explicit that the key was read and bounded.
    del private_bytes
    return sha256(public_bytes)


def _openssl_public_der(openssl: str, path: Path, private: bool) -> bytes:
    args = [openssl, "pkey", "-in", str(path), "-pubout", "-outform", "DER"]
    if not private:
        args = [openssl, "pkey", "-pubin", "-in", str(path), "-pubout", "-outform", "DER"]
    try:
        result = subprocess.run(args, check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                timeout=10)
    except (OSError, subprocess.SubprocessError) as exc:
        raise ProvisionError("OpenSSL could not derive public-key bytes from the supplied PEM") from exc
    if not 1 <= len(result.stdout) <= 16 * 1024:
        raise ProvisionError("derived public-key DER is outside its bound")
    return result.stdout


def parse_known_sha(values: list[str]) -> dict[str, str]:
    result: dict[str, str] = {}
    for value in values:
        if "=" not in value:
            raise ProvisionError("--replace-known-sha256 expects RELATIVE_PATH=LOWERCASE_SHA256")
        path, digest = value.split("=", 1)
        if path not in (SERVICE_REL, SLICE_REL, SERVICE_DROPIN_REL, SLICE_DROPIN_REL) or \
                not re.fullmatch(r"[a-f0-9]{64}", digest) or path in result:
            raise ProvisionError("replacement allow-list entry is invalid or duplicated")
        result[path] = digest
    return result


def ensure_root_private_directory(path: Path, create: bool) -> None:
    if not path.exists():
        if not create:
            raise ProvisionError(f"root-only directory is missing: {path}")
        path.mkdir(parents=True, mode=0o700)
        os.chmod(path, 0o700)
    if path.is_symlink() or not path.is_dir():
        raise ProvisionError(f"root-only directory is linked or not a directory: {path}")
    info = path.stat(follow_symlinks=False)
    if info.st_uid != 0 or stat.S_IMODE(info.st_mode) != 0o700:
        raise ProvisionError(f"directory must be root-owned mode 0700: {path}")


def _safe_managed_target(root: Path, relative: str) -> Path:
    parts = PurePosixPath(relative).parts
    if not parts or any(part in ("", ".", "..") for part in parts):
        raise ProvisionError("invalid managed systemd relative path")
    target = root.joinpath(*parts)
    current = root
    for part in parts[:-1]:
        current = current / part
        if current.exists() and (current.is_symlink() or not current.is_dir()):
            raise ProvisionError(f"managed systemd parent is linked or not a directory: {current}")
    if target.is_symlink():
        raise ProvisionError(f"managed systemd target cannot be a symlink: {target}")
    return target


def _backup_file(target: Path, backup_dir: Path, relative: str) -> dict:
    data = ensure_plain_file(target, "existing managed systemd file", 64 * 1024)
    info = target.stat(follow_symlinks=False)
    backup_rel = relative + "." + sha256(data) + ".bak"
    backup = backup_dir.joinpath(*PurePosixPath(backup_rel).parts)
    backup.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    if backup.exists() or backup.is_symlink():
        raise ProvisionError(f"backup already exists or is linked: {backup}")
    fd = os.open(backup, os.O_CREAT | os.O_EXCL | os.O_WRONLY | getattr(os, "O_NOFOLLOW", 0), 0o600)
    with os.fdopen(fd, "wb") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())
    os.chmod(backup, stat.S_IMODE(info.st_mode))
    if _is_root():
        os.chown(backup, info.st_uid, info.st_gid)
    os.utime(backup, ns=(info.st_atime_ns, info.st_mtime_ns))
    return {"path": relative, "backupPath": str(backup), "sha256": sha256(data),
            "mode": stat.S_IMODE(info.st_mode), "uid": info.st_uid, "gid": info.st_gid,
            "atimeNs": info.st_atime_ns, "mtimeNs": info.st_mtime_ns}


def _atomic_write(target: Path, data: bytes, mode: int = 0o644) -> None:
    target.parent.mkdir(parents=True, exist_ok=True, mode=0o755)
    if target.parent.is_symlink():
        raise ProvisionError(f"managed systemd directory cannot be linked: {target.parent}")
    temporary = target.parent / (target.name + ".tmp-" + os.urandom(8).hex())
    fd = os.open(temporary, os.O_CREAT | os.O_EXCL | os.O_WRONLY | getattr(os, "O_NOFOLLOW", 0), mode)
    try:
        with os.fdopen(fd, "wb") as stream:
            stream.write(data)
            stream.flush()
            os.fsync(stream.fileno())
        os.replace(temporary, target)
        os.chmod(target, mode)
        if _is_root():
            os.chown(target, 0, 0)
    finally:
        if temporary.exists():
            temporary.unlink()


def apply_templates(root: Path, template_map: dict[str, bytes], known_shas: dict[str, str],
                    backup_dir: Path | None) -> tuple[list[dict], list[str]]:
    replacements: list[dict] = []
    created: list[str] = []
    states: list[tuple[str, Path, bytes | None]] = []
    for relative, expected in sorted(template_map.items()):
        target = _safe_managed_target(root, relative)
        if not target.exists():
            states.append((relative, target, None))
            continue
        existing = ensure_plain_file(target, "existing managed systemd file", 64 * 1024)
        info = target.stat(follow_symlinks=False)
        if existing == expected and stat.S_IMODE(info.st_mode) == 0o644 and getattr(info, "st_uid", 0) in (0, None):
            continue
        actual_sha = sha256(existing)
        if known_shas.get(relative) != actual_sha:
            raise ProvisionError(f"existing systemd file differs from the v1 template and is not allow-listed: {target} sha256={actual_sha}")
        if backup_dir is None:
            raise ProvisionError("replacing a known prior systemd file requires --backup-directory")
        replacements.append({"relative": relative, "target": target, "bytes": existing,
                             "metadata": {"mode": stat.S_IMODE(info.st_mode), "uid": info.st_uid,
                                          "gid": info.st_gid, "atimeNs": info.st_atime_ns,
                                          "mtimeNs": info.st_mtime_ns}})
        states.append((relative, target, existing))

    backup_rows = []
    try:
        if replacements:
            ensure_root_private_directory(backup_dir, create=True)
            for entry in replacements:
                backup_rows.append(_backup_file(entry["target"], backup_dir, entry["relative"]))
        for relative, target, prior in states:
            _atomic_write(target, template_map[relative], 0o644)
            if prior is None:
                created.append(relative)
        return backup_rows, created
    except Exception:
        rollback_templates(root, template_map, replacements, created)
        raise


def rollback_templates(root: Path, template_map: dict[str, bytes], replacements: list[dict],
                       created: list[str]) -> None:
    for relative in created:
        target = _safe_managed_target(root, relative)
        if target.exists() and not target.is_symlink():
            target.unlink()
    for entry in replacements:
        target = entry["target"]
        _atomic_write(target, entry["bytes"], entry["metadata"]["mode"])
        metadata = entry["metadata"]
        if _is_root():
            os.chown(target, metadata["uid"], metadata["gid"])
        os.utime(target, ns=(metadata["atimeNs"], metadata["mtimeNs"]))


def _atomic_create(path: Path, data: bytes, mode: int = 0o600) -> None:
    if path.exists() or path.is_symlink():
        raise ProvisionError(f"output already exists or is linked: {path}")
    path.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    ensure_root_private_directory(path.parent, create=True)
    fd = os.open(path, os.O_CREAT | os.O_EXCL | os.O_WRONLY | getattr(os, "O_NOFOLLOW", 0), mode)
    with os.fdopen(fd, "wb") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())
    os.chmod(path, mode)
    if os.geteuid() == 0:
        os.chown(path, 0, 0)


def _run_issuer(python: str, issuer: Path, attestation: Path, pin: Path) -> dict:
    try:
        completed = subprocess.run([python, str(issuer), "--attestation", str(attestation), "--pin", str(pin)],
                                   check=True, stdout=subprocess.PIPE, stderr=subprocess.PIPE,
                                   text=True, timeout=30)
        result = json.loads(completed.stdout)
    except (OSError, subprocess.SubprocessError, json.JSONDecodeError) as exc:
        raise ProvisionError("existing cgroup host attestation issuer failed") from exc
    raw = ensure_plain_file(attestation, "fresh host budget attestation", 64 * 1024)
    pin_bytes = ensure_plain_file(pin, "fresh host budget pin", 128)
    digest = sha256(raw)
    if pin_bytes.decode("ascii", errors="strict").strip() != digest:
        raise ProvisionError("fresh host budget attestation and SHA pin do not match")
    if result.get("sha256") != digest:
        raise ProvisionError("issuer stdout does not match the fresh host budget attestation")
    return {"attestationSha256": digest, "attestationPath": str(attestation),
            "pinPath": str(pin), "issuerStatus": "Issued"}


def _write_backup_index(backup_dir: Path, rows: list[dict]) -> None:
    if not rows:
        return
    payload = {"schema": "circuitweave.csharp-hls-host-provision-backup/v1",
               "files": rows}
    _atomic_create(backup_dir / "backup-index.json",
                   (json.dumps(payload, sort_keys=True, separators=(",", ":")) + "\n").encode("utf-8"))


def main(argv: list[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    mode = parser.add_mutually_exclusive_group(required=True)
    mode.add_argument("--check", action="store_true", help="validate current effective host state without writing")
    mode.add_argument("--apply", action="store_true", help="install exact v1 units, restart systemd service, issue fresh budget attestation")
    parser.add_argument("--root", default="/", help="filesystem root; non-root roots are test-only and require --test-mode")
    parser.add_argument("--test-mode", action="store_true", help=argparse.SUPPRESS)
    parser.add_argument("--wslconfig", default="/mnt/c/Users/Yuriy/.wslconfig")
    parser.add_argument("--signing-key", required=True, help="existing root-owned mode-0600 PEM; never generated/replaced here")
    parser.add_argument("--trusted-public-key", required=True)
    parser.add_argument("--trusted-public-key-sha256", required=True)
    parser.add_argument("--signing-key-id", required=True)
    parser.add_argument("--attestation", required=True)
    parser.add_argument("--attestation-pin", required=True)
    parser.add_argument("--receipt", required=True)
    parser.add_argument("--backup-directory")
    parser.add_argument("--replace-known-sha256", action="append", default=[])
    parser.add_argument("--systemctl-bin", default="systemctl")
    parser.add_argument("--issuer-script")
    parser.add_argument("--python", default=sys.executable)
    args = parser.parse_args(argv)

    root = Path(args.root).resolve(strict=True)
    if root != Path("/") and not args.test_mode:
        raise ProvisionError("--root other than / is reserved for isolated --test-mode fixtures")
    if args.test_mode and root == Path("/"):
        raise ProvisionError("--test-mode requires a temporary non-root filesystem root")
    if not args.test_mode and (os.geteuid() != 0 or root != Path("/")):
        raise ProvisionError("actual host provisioning requires root and the live filesystem root")
    if args.test_mode and args.apply is False:
        # Check mode is allowed in fixtures; apply mode remains isolated to --root.
        pass
    if not args.test_mode and (args.systemctl_bin != "systemctl" or args.issuer_script is not None):
        raise ProvisionError("systemctl and issuer overrides are test-only")

    repo_root = Path(__file__).resolve().parents[2]
    template_map = templates(repo_root)
    closure_sha = template_closure_sha(template_map)
    known_shas = parse_known_sha(args.replace_known_sha256)
    wslconfig = rooted(root, args.wslconfig)
    private_key = rooted(root, args.signing_key)
    public_key = rooted(root, args.trusted_public_key)
    attestation = rooted(root, args.attestation)
    pin = rooted(root, args.attestation_pin)
    receipt = rooted(root, args.receipt)
    backup_dir = rooted(root, args.backup_directory) if args.backup_directory else None
    public_sha = verify_signing_key_pair(private_key, public_key, args.trusted_public_key_sha256,
                                         args.signing_key_id)
    wsl_sha, wsl_settings = validate_wslconfig(wslconfig)

    if args.check:
        effective = validate_effective_host(root, args.systemctl_bin, wslconfig)
        print(json.dumps({"status": "HostPrerequisitesValidated", "profileVersion": PROFILE_VERSION,
                          "templateClosureSha256": closure_sha, "trustedPublicKeySha256": public_sha,
                          "signingKeyId": args.signing_key_id, "wslconfigSha256": wsl_sha,
                          "effective": effective, "budgetAttestation": "NotRun",
                          "upstreamSourceAuthentication": "NotEstablished"}, sort_keys=True))
        return 0

    if not args.test_mode:
        try:
            require((Path("/proc/1/comm").read_text(encoding="ascii").strip() == "systemd"),
                    "systemd must be PID 1 inside the target WSL distribution")
        except OSError as exc:
            raise ProvisionError("systemd PID 1 evidence is missing") from exc
    backups: list[dict] = []
    created: list[str] = []
    replacements: list[dict] = []
    try:
        backups, created = apply_templates(root / "", template_map, known_shas, backup_dir)
        # Capture rollback data for recognized replacements (the backups already contain the exact bytes).
        for row in backups:
            target = _safe_managed_target(root, row["path"])
            backup = Path(row["backupPath"])
            replacements.append({"target": target, "bytes": backup.read_bytes(),
                                 "metadata": {"mode": row["mode"], "uid": row["uid"], "gid": row["gid"],
                                              "atimeNs": row["atimeNs"], "mtimeNs": row["mtimeNs"]}})
        _write_backup_index(backup_dir, backups) if backup_dir else None
        systemctl_output(args.systemctl_bin, "daemon-reload")
        systemctl_output(args.systemctl_bin, "restart", SERVICE)
        effective = validate_effective_host(root, args.systemctl_bin, wslconfig)
        work_root = rooted(root, "/root/cw-roslyn/staging")
        budget_root = rooted(root, "/run/cw-roslyn-budget-attestations")
        ensure_root_private_directory(work_root, create=True)
        ensure_root_private_directory(budget_root, create=True)
        issuer = Path(args.issuer_script).resolve(strict=True) if args.issuer_script else repo_root / "tools/linux/issue-cgroup-v2-host-attestation.py"
        attestation_info = _run_issuer(args.python, issuer, attestation, pin)
        payload = {
            "schema": SCHEMA,
            "profileVersion": PROFILE_VERSION,
            "status": "HostPrerequisitesProvisioned",
            "admission": "HostPrerequisitesOnly",
            "localOnly": True,
            "hostDistribution": os.environ.get("WSL_DISTRO_NAME", "UnknownWSLDistribution"),
            "templateClosureSha256": closure_sha,
            "managedUnitPaths": sorted(template_map),
            "replacedFiles": backups,
            "effective": effective,
            "wslconfigSha256": wsl_sha,
            "wslconfigSettings": wsl_settings,
            "signingKeyId": args.signing_key_id,
            "trustedPublicKeySha256": public_sha,
            "signingKeyCustody": "LocalKeyMatchesPinnedPublicKey;CustodyNotEstablished",
            "hostBudgetAttestation": attestation_info,
            "execution": "NotRun",
            "upstreamSourceAuthentication": "NotEstablished",
            "redistributionApproval": "NotEstablished",
        }
        raw = (json.dumps(payload, sort_keys=True, separators=(",", ":")) + "\n").encode("utf-8")
        if len(raw) > 64 * 1024:
            raise ProvisionError("host provisioning receipt exceeds 64 KiB")
        _atomic_create(receipt, raw)
        print(json.dumps({"status": payload["status"], "receipt": str(receipt),
                          "receiptSha256": sha256(raw), **attestation_info,
                          "templateClosureSha256": closure_sha,
                          "execution": "NotRun", "upstreamSourceAuthentication": "NotEstablished"}, sort_keys=True))
        return 0
    except Exception:
        rollback_templates(root, template_map, replacements, created)
        try:
            systemctl_output(args.systemctl_bin, "daemon-reload")
            systemctl_output(args.systemctl_bin, "restart", SERVICE)
        except Exception:
            pass
        raise


if __name__ == "__main__":
    try:
        sys.exit(main())
    except Exception as exc:
        print(json.dumps({"status": "Refused", "code": "CWHLS4010", "message": str(exc),
                          "admission": "NotAdmitted", "execution": "NotRun"}, sort_keys=True), file=sys.stderr)
        sys.exit(2)
