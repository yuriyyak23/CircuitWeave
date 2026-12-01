import contextlib
import hashlib
import importlib.util
import io
import json
from pathlib import Path
import sys
import tempfile
import unittest
from unittest import mock


ROOT = Path(__file__).resolve().parents[2]
SCRIPT = ROOT / "tools/linux/stage-csharp-hls-route-system-runtime.py"
SPEC = importlib.util.spec_from_file_location("cw_stage_route_system_runtime", SCRIPT)
stage = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(stage)


class StageRouteSystemRuntimeTests(unittest.TestCase):
    def test_stages_systemd_shared_library_at_pinned_systemctl_runpath(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            system = root / "system"
            systemctl_bytes = b"\x7fELF\x02\x01" + b"systemctl"
            crypt_bytes = b"crypt"
            base_files = {
                "usr/bin/bwrap": b"bwrap",
                "usr/bin/dash": b"dash",
                "usr/bin/systemctl": systemctl_bytes,
                "usr/lib/x86_64-linux-gnu/ld-linux-x86-64.so.2": b"loader",
                "usr/lib/x86_64-linux-gnu/libcrypt.so.1": crypt_bytes,
                stage.LEGACY_SYSTEMD_SHARED_ALIAS: b"stale-flattened-alias",
                r"usr/lib/systemd/system/system-systemd\x2dmute\x2dconsole.slice": b"systemd-slice",
            }
            rows = []
            for relative, payload in base_files.items():
                target = system / relative
                target.parent.mkdir(parents=True, exist_ok=True)
                target.write_bytes(payload)
                rows.append({"path": stage._PUBLISHER.encode_portable_posix_path(relative),
                             "length": len(payload), "sha256": hashlib.sha256(payload).hexdigest()})
            lock_input = root / "base-system-lock.json"
            lock_input.write_text(json.dumps(rows), encoding="utf-8")

            systemctl = root / "systemctl"
            systemctl.write_bytes(systemctl_bytes)
            shared_library = root / "libsystemd-shared-259.so"
            shared_library.write_bytes(b"package-shared-library")
            crypt_library = root / "libcrypt.so.1"
            crypt_library.write_bytes(crypt_bytes)

            bundle = root / "staged-runtime"
            output_lock = root / "staged-system-lock.json"
            args = ["stage-route-system", "--system-runtime", str(system), "--system-lock", str(lock_input),
                    "--systemctl", str(systemctl), "--systemd-shared-library", str(shared_library),
                    "--crypt-library", str(crypt_library), "--bundle-dir", str(bundle),
                    "--lock-file", str(output_lock)]
            stdout = io.StringIO()
            with mock.patch.object(sys, "argv", args), contextlib.redirect_stdout(stdout):
                self.assertEqual(0, stage.main())

            staged_rows = json.loads(output_lock.read_text(encoding="utf-8"))
            staged_paths = {row["path"] for row in staged_rows}
            expected_path = "usr/lib/x86_64-linux-gnu/systemd/libsystemd-shared-259.so"
            self.assertIn(expected_path, staged_paths)
            self.assertNotIn(stage.LEGACY_SYSTEMD_SHARED_ALIAS, staged_paths)
            self.assertEqual(b"package-shared-library", (bundle / expected_path).read_bytes())
            self.assertEqual(stage.EXTRAS[expected_path], "systemd_shared_library")
            raw_slice = r"usr/lib/systemd/system/system-systemd\x2dmute\x2dconsole.slice"
            encoded_slice = "usr/lib/systemd/system/system-systemd%5Cx2dmute%5Cx2dconsole.slice"
            self.assertIn(encoded_slice, staged_paths)
            self.assertEqual(b"systemd-slice", (bundle / raw_slice).read_bytes())

            lower_escape_rows = json.loads(lock_input.read_text(encoding="utf-8"))
            next(row for row in lower_escape_rows if "%5C" in row["path"])["path"] = encoded_slice.replace("%5C", "%5c")
            lower_escape_lock = root / "lower-escape-lock.json"
            lower_escape_lock.write_text(json.dumps(lower_escape_rows), encoding="utf-8")
            lower_escape_args = args.copy()
            lower_escape_args[lower_escape_args.index("--system-lock") + 1] = str(lower_escape_lock)
            lower_escape_args[lower_escape_args.index("--bundle-dir") + 1] = str(root / "lower-escape-runtime")
            lower_escape_args[lower_escape_args.index("--lock-file") + 1] = str(root / "lower-escape-output-lock.json")
            lower_stderr = io.StringIO()
            with mock.patch.object(sys, "argv", lower_escape_args), contextlib.redirect_stderr(lower_stderr):
                self.assertEqual(2, stage.main())
            self.assertIn("noncanonical portable path", lower_stderr.getvalue())
            self.assertFalse((root / "lower-escape-runtime").exists())

            refused_bundle = root / "refused-runtime"
            refused_lock = root / "refused-lock.json"
            refused = args.copy()
            refused[refused.index("--systemd-shared-library") + 1] = str(root / "missing-shared-library")
            refused[refused.index("--bundle-dir") + 1] = str(refused_bundle)
            refused[refused.index("--lock-file") + 1] = str(refused_lock)
            stderr = io.StringIO()
            with mock.patch.object(sys, "argv", refused), contextlib.redirect_stderr(stderr):
                self.assertEqual(2, stage.main())
            self.assertIn("missing-shared-library", stderr.getvalue())
            self.assertFalse(refused_bundle.exists())
            self.assertFalse(refused_lock.exists())

            bad_rows = json.loads(lock_input.read_text(encoding="utf-8"))
            next(row for row in bad_rows if row["path"] == "usr/bin/systemctl")["sha256"] = "0" * 64
            bad_lock = root / "bad-base-system-lock.json"
            bad_lock.write_text(json.dumps(bad_rows), encoding="utf-8")
            refused[refused.index("--systemd-shared-library") + 1] = str(shared_library)
            refused[refused.index("--system-lock") + 1] = str(bad_lock)
            refused[refused.index("--bundle-dir") + 1] = str(root / "mismatched-runtime")
            refused[refused.index("--lock-file") + 1] = str(root / "mismatched-lock.json")
            mismatch_stderr = io.StringIO()
            with mock.patch.object(sys, "argv", refused), contextlib.redirect_stderr(mismatch_stderr):
                self.assertEqual(2, stage.main())
            self.assertIn("base system extra differs from the supplied package source: usr/bin/systemctl",
                          mismatch_stderr.getvalue())


if __name__ == "__main__":
    unittest.main()
