#!/usr/bin/env python3
"""Issue a short-lived, root-local assertion for the CircuitWeave WSL2 worker cgroup.

This is a structural host assertion, not a cryptographic signature. Keep both output
files root-owned and pass the digest from the separate pin file to generator-observe.
"""
import argparse
import datetime as dt
import hashlib
import json
import os
from pathlib import Path
import re
import stat
import subprocess
import sys

SCHEMA = "circuitweave.cgroup-v2-host-budget-attestation/v1"
SERVICE = "cw-roslyn-host.service"
EXPECTED_CGROUP = "/cw.slice/cw-roslyn.slice/cw-roslyn-host.slice/cw-roslyn-host.service"
ATTESTATION_LIFETIME = dt.timedelta(minutes=45)
APPROVED_CPU_CORES = 8
APPROVED_MEMORY_BYTES = 12 * 1024**3
APPROVED_PIDS = 128


def require(condition, message):
    if not condition:
        raise RuntimeError(message)


def systemctl(*args):
    return subprocess.check_output(["systemctl", *args], text=True).strip()


def read_mount():
    found = []
    for line in Path("/proc/self/mountinfo").read_text().splitlines():
        fields = line.split()
        sep = fields.index("-")
        if fields[sep + 1] == "cgroup2":
            found.append((fields[3].replace("\\040", " "), fields[4].replace("\\040", " ")))
    require(len(found) == 1, "expected exactly one cgroup-v2 mount")
    return found[0]


def parse_cpu_max(value):
    quota, period = value.split()
    require(quota != "max", "CPU quota is unlimited")
    return int(quota), int(period)


def validate_limits(cpu, period, memory, pids):
    require(0 < period <= 1000000 and 0 < cpu <= APPROVED_CPU_CORES * period,
            "CPU budget exceeds approved service cap")
    require(0 < memory <= APPROVED_MEMORY_BYTES and 0 < pids <= APPROVED_PIDS,
            "memory/pids budget exceeds approved service caps")


def validate_parent_capacity(parent, cpu, period, memory, pids):
    parent_cpu, parent_period = parse_cpu_max((parent / "cpu.max").read_text().strip())
    parent_memory_raw = (parent / "memory.max").read_text().strip()
    parent_pids_raw = (parent / "pids.max").read_text().strip()
    parent_memory = None if parent_memory_raw == "max" else int(parent_memory_raw)
    parent_pids = None if parent_pids_raw == "max" else int(parent_pids_raw)
    require(parent_cpu * period >= cpu * parent_period,
            "parent slice CPU budget is lower than the delegated service budget")
    require(parent_memory is None or parent_memory >= memory,
            "parent slice memory budget is lower than the delegated service budget")
    require(parent_pids is None or parent_pids >= pids,
            "parent slice pids budget is lower than the delegated service budget")


def write_new(path, data):
    path = Path(path)
    require(path.is_absolute() and not path.exists() and not path.is_symlink(), f"output already exists or is linked: {path}")
    path.parent.mkdir(parents=True, exist_ok=True, mode=0o700)
    for directory in (path.parent, *path.parent.parents):
        require(not directory.is_symlink(), f"linked output directory: {directory}")
        metadata = directory.stat()
        require(metadata.st_uid == 0 and stat.S_IMODE(metadata.st_mode) & 0o022 == 0,
                f"output directory is not root-owned or is group/world-writable: {directory}")
    fd = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_EXCL | os.O_NOFOLLOW, 0o600)
    with os.fdopen(fd, "wb") as stream:
        stream.write(data)
        stream.flush()
        os.fsync(stream.fileno())


def main():
    parser = argparse.ArgumentParser()
    parser.add_argument("--attestation", required=True)
    parser.add_argument("--pin", required=True)
    args = parser.parse_args()
    require(os.geteuid() == 0, "must run as root")
    require(Path("/proc/1/comm").read_text().strip() == "systemd", "systemd is not PID 1")
    require(systemctl("is-active", SERVICE) == "active", "delegated worker service is not active")
    props = systemctl("show", SERVICE, "-p", "ControlGroup", "-p", "Delegate", "-p", "DelegateSubgroup",
                      "-p", "CPUQuotaPerSecUSec", "-p", "MemoryMax", "-p", "MemorySwapMax", "-p", "TasksMax")
    values = dict(line.split("=", 1) for line in props.splitlines() if "=" in line)
    require(values.get("ControlGroup") == EXPECTED_CGROUP, "unexpected service cgroup path")
    require(values.get("Delegate") == "yes" and values.get("DelegateSubgroup") == "anchor", "cpu/memory/pids delegation is not configured")
    root = Path("/sys/fs/cgroup") / EXPECTED_CGROUP.lstrip("/")
    parent = root.parent
    require(root.is_dir() and not root.is_symlink(), "delegated cgroup root missing or linked")
    require(parent.is_dir() and not parent.is_symlink(), "delegated parent slice missing or linked")
    require(set(Path(root / "cgroup.controllers").read_text().split()) >= {"cpu", "memory", "pids"}, "required controllers unavailable")
    require(set(Path(root / "cgroup.subtree_control").read_text().split()) >= {"cpu", "memory", "pids"}, "required controllers not delegated")
    cpu, period = parse_cpu_max(Path(root / "cpu.max").read_text().strip())
    memory = int(Path(root / "memory.max").read_text().strip())
    pids = int(Path(root / "pids.max").read_text().strip())
    validate_limits(cpu, period, memory, pids)
    validate_parent_capacity(parent, cpu, period, memory, pids)
    require(Path(root / "memory.swap.max").read_text().strip() == "0", "service cgroup swap is not disabled")
    # Validate the global WSL2 ceiling that bounds ancestors hidden by the cgroup namespace.
    config_candidates = [Path("/mnt/c/Users/Yuriy/.wslconfig"), Path("/mnt/c/Users/yuriy/.wslconfig")]
    config = next((p for p in config_candidates if p.is_file()), None)
    require(config is not None, "Windows .wslconfig is not visible")
    normalized = re.sub(r"\s+", "", config.read_text()).lower()
    for setting in ("[wsl2]", "memory=16gb", "processors=8", "swap=0"):
        require(setting in normalized, f"WSL2 global cap missing: {setting}")
    require(os.cpu_count() == 8, "effective WSL CPU count differs from configured cap")
    mem_total = next(int(line.split()[1]) for line in Path("/proc/meminfo").read_text().splitlines() if line.startswith("MemTotal:")) * 1024
    swap_total = next(int(line.split()[1]) for line in Path("/proc/meminfo").read_text().splitlines() if line.startswith("SwapTotal:")) * 1024
    require(mem_total <= 16 * 1024**3 and swap_total == 0, "effective WSL memory/swap differs from global cap")
    mount_root, mount_point = read_mount()
    require(mount_point == "/sys/fs/cgroup", "unexpected cgroup mount point")
    now = dt.datetime.now(dt.timezone.utc).replace(microsecond=0)
    payload = {
        "Schema": SCHEMA,
        "HostId": os.uname().nodename,
        "CgroupNamespace": os.readlink("/proc/self/ns/cgroup"),
        "MountRoot": mount_root,
        "MountPoint": mount_point,
        "DelegatedCgroupRoot": str(root.resolve()),
        "CoversHiddenAncestors": True,
        "ExclusiveBudget": True,
        "EffectiveCpuQuotaMicros": cpu,
        "EffectiveCpuPeriodMicros": period,
        "EffectiveMemoryMaxBytes": memory,
        "EffectivePidsMax": pids,
        "ObservedUtc": now.isoformat().replace("+00:00", "Z"),
        # The worker accepts requests with a 30-minute wall-time cap and checks that the
        # attestation outlives the full cap (plus startup margin) before launching.
        # Keep a bounded 15-minute issuance margin; Core independently rejects lifetimes
        # longer than one hour and revalidates the same pinned bytes after execution.
        "ExpiresUtc": (now + ATTESTATION_LIFETIME).isoformat().replace("+00:00", "Z"),
    }
    raw = (json.dumps(payload, sort_keys=True, separators=(",", ":")) + "\n").encode()
    digest = hashlib.sha256(raw).hexdigest()
    write_new(args.attestation, raw)
    write_new(args.pin, (digest + "\n").encode())
    print(json.dumps({"attestation": args.attestation, "sha256": digest, "cgroup": str(root),
                      "cpuMax": f"{cpu} {period}", "memoryMaxBytes": memory, "pidsMax": pids}, sort_keys=True))


if __name__ == "__main__":
    try:
        main()
    except Exception as exc:
        print(f"attestation refused: {exc}", file=sys.stderr)
        sys.exit(2)
