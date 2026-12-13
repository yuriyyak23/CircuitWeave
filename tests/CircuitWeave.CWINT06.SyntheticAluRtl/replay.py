"""Run the pinned SyntheticOnly profile on the Windows + WSL Ubuntu development host."""
import hashlib
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import uuid
import zipfile

here = Path(__file__).resolve().parent
repo = here.parents[1]
front = Path("tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype")
native = here.relative_to(repo)
run = uuid.uuid4().hex
base = repo / "TempEnv" / ("alu-" + run)
src = base / "src-copy"
inputs = base / "input"
inputs.mkdir(parents=True)
print(base, flush=True)
revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=repo).decode().strip()
commands = []


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def execute(label, args, cwd):
    log = base / (label + ".log")
    with log.open("xb") as out:
        status = subprocess.run(args, cwd=cwd, stdout=out, stderr=subprocess.STDOUT).returncode
    commands.append(dict(label=label, exitCode=status, logSha256=sha(log)))
    print(label, status, flush=True)
    if status:
        print(log.read_text(errors="replace")[-2600:])
        raise SystemExit(status)
    return log


# Restore in an isolated tree. A runtime-specific restore can rewrite project lock files.
paths = [
    "global.json", "Directory.Build.props", "Directory.Packages.props", "NuGet.Config",
    "src/CircuitWeave.HWIR", "src/CircuitWeave.Contracts", "src/CircuitWeave.ToolBridge",
    "src/CircuitWeave.Backend.Abstractions", "src/CircuitWeave.Backend.Circt/ScalarCirctMlirLowerer.cs",
    "src/CircuitWeave.Frontend.Roslyn/Behavioral", front, native,
]
tracked = subprocess.check_output(["git", "ls-files", "-z", "--", *paths], cwd=repo)
files = {Path(p.decode()) for p in tracked.split(b"\0") if p}
files.update(native / name for name in ("launch.sh", "replay.py", "independent_check.py", "check_inventory.py"))
for rel in sorted(files):
    (src / rel).parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(repo / rel, src / rel)
manifest = {rel.as_posix(): sha(src / rel) for rel in sorted(files)}
(base / "sources.json").write_text(json.dumps(manifest, indent=2), encoding="utf-8")
if execute("sdk", ["dotnet", "--version"], src).read_text().strip() != "11.0.101":
    raise ValueError("Unexpected SDK")
execute("frontend", ["dotnet", "run", "--project", front, "-c", "Release", "--",
                     inputs / "fixture.dll"], src)
out = src / front / "bin/Release/net11.0"
producer = front.name + ".dll"
for name in ["alu-vectors.hex", "alu-source.cs.txt", "alu-symbol.txt", producer,
             "generic-diagnostic-roslyn-extracted-selected-carry-cfg.hwir.json",
             "synthetic_selected_carry_alu.mlir"]:
    shutil.copyfile(out / name, inputs / name)
shutil.copyfile(src / front / "synthetic_alu_tb.sv", inputs / "synthetic_alu_tb.sv")
runner = base / "runner"
execute("publish", ["dotnet", "publish", native, "-c", "Release", "-r", "linux-x64",
                    "--self-contained", "true", "-o", runner], src)
for rel in files:
    if rel.name == "packages.lock.json":
        if json.loads((src / rel).read_bytes()) != json.loads((repo / rel).read_bytes()):
            raise ValueError(f"Package lock drift: {rel}")
pins = "".join(f"{sha(p)}  {p.relative_to(runner).as_posix()}\n"
               for p in sorted(runner.rglob("*")) if p.is_file())
(base / "runner.sha256").write_bytes(pins.encode())
wsl = ["wsl.exe", "-d", "Ubuntu", "-u", "root", "--exec"]
linux = subprocess.check_output([*wsl, "wslpath", "-a", base.as_posix()]).decode().strip()
native_log = execute("native", [*wsl, "/bin/bash", linux + "/src-copy/" + native.as_posix() + "/launch.sh",
                                linux, run, sha(inputs / producer), sha(inputs / "fixture.dll")], repo)
verified = base / "verified"
digest = sha(verified / "run.json")
if not re.search(r"^PASS u4-alu-" + run + r" request=[0-9a-f]{64} report=" + digest + "$",
                 native_log.read_text(), re.M):
    raise ValueError("Missing or stale report pin")
for name, extra in [("independent_check", []), ("check_inventory", [digest])]:
    execute(name, [sys.executable, src / native / (name + ".py"), verified, *extra], repo)
audit = dict(coreHead=revision, snapshotSha256=sha(base / "sources.json"),
             sdk="11.0.101", runnerInventorySha256=sha(base / "runner.sha256"),
             commands=commands, reportSha256=digest, scope="SyntheticOnly")
(base / "audit.json").write_text(json.dumps(audit, indent=2), encoding="utf-8")
archive = base / "evidence.zip"
with zipfile.ZipFile(archive, "x", zipfile.ZIP_DEFLATED) as z:
    for path in sorted([*verified.iterdir(), *base.glob("*.log"), base / "audit.json",
                        base / "sources.json", base / "runner.sha256"]):
        z.write(path, path.relative_to(base).as_posix())
    for rel in sorted(files):
        if sha(src / rel) != manifest[rel.as_posix()]:
            raise ValueError(f"Source bytes changed during replay: {rel}")
        z.write(src / rel, "sources/" + rel.as_posix())
with zipfile.ZipFile(archive) as z:
    if z.testzip() is not None:
        raise ValueError("Archive CRC mismatch")
print("SyntheticOnly replay passed", run, digest, "archive", sha(archive))
