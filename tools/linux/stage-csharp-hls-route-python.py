#!/usr/bin/env python3
"""Stage one Linux x64 Python interpreter and stdlib as regular files for the locked route root."""

import argparse
import os
from pathlib import Path
import shutil
import stat
import sys
import tempfile


def main() -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--python-executable", type=Path, required=True)
    parser.add_argument("--stdlib-root", type=Path, required=True)
    parser.add_argument("--bundle-dir", type=Path, required=True)
    args = parser.parse_args()
    try:
        executable = args.python_executable.resolve(strict=True)
        stdlib = args.stdlib_root.resolve(strict=True)
        if not args.python_executable.is_absolute() or not args.stdlib_root.is_absolute():
            raise ValueError("Python input paths must be absolute")
        if not stat.S_ISREG(executable.stat().st_mode) or not stat.S_ISDIR(stdlib.stat().st_mode):
            raise ValueError("Python executable and stdlib must resolve to regular x64 runtime inputs")
        with executable.open("rb") as source:
            if source.read(20)[:4] != b"\x7fELF":
                raise ValueError("Python executable is not a Linux ELF")
        destination = args.bundle_dir
        if not destination.is_absolute():
            raise ValueError("--bundle-dir must be absolute")
        parent = destination.parent.resolve(strict=True)
        destination = parent / destination.name
        if destination.exists() or destination == stdlib or destination in stdlib.parents or stdlib in destination.parents:
            raise ValueError("Python output must be a new directory outside its source stdlib")

        with tempfile.TemporaryDirectory(prefix="cw-route-python-", dir=parent) as temporary:
            stage = Path(temporary) / "bundle"
            bin_dir = stage / "usr/bin"
            bin_dir.mkdir(parents=True)
            shutil.copyfile(executable, bin_dir / "python3")
            os.chmod(bin_dir / "python3", 0o755)
            for current, directories, names in os.walk(stdlib, followlinks=False):
                current_path = Path(current)
                rel_dir = current_path.relative_to(stdlib)
                dirs_to_visit = []
                for name in sorted(directories):
                    source_dir = current_path / name
                    if source_dir.is_symlink():
                        raise ValueError(f"Python stdlib contains an unsupported directory link: {source_dir}")
                    dirs_to_visit.append(name)
                directories[:] = dirs_to_visit
                target_dir = stage / "usr/lib" / stdlib.name / rel_dir
                target_dir.mkdir(parents=True, exist_ok=True)
                for name in sorted(names):
                    source = current_path / name
                    relative = source.relative_to(stdlib).as_posix()
                    if source.is_symlink():
                        resolved = source.resolve(strict=True)
                        # -S disables site initialization; never import host /etc customization.
                        if relative == "sitecustomize.py" and not str(resolved).startswith("/usr/"):
                            continue
                        if not str(resolved).startswith("/usr/"):
                            raise ValueError(f"Python stdlib link escapes the pinned /usr tree: {source}")
                        if not resolved.is_file():
                            raise ValueError(f"Python stdlib link target is not a regular file: {source}")
                        source = resolved
                    elif not stat.S_ISREG(source.lstat().st_mode):
                        raise ValueError(f"Python stdlib contains a non-regular input: {source}")
                    shutil.copyfile(source, target_dir / name)
            os.replace(stage, destination)
        print(f"Staged Python route runtime: {destination}")
        return 0
    except (OSError, ValueError) as error:
        print(f"Python route runtime refused: {error}", file=sys.stderr)
        return 2


if __name__ == "__main__":
    raise SystemExit(main())
