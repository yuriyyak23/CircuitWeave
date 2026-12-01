from __future__ import annotations

import importlib.util
import os
from pathlib import Path
import tempfile
import unittest
from unittest import mock


REPO = Path(__file__).resolve().parents[2]
SCRIPT = REPO / "tools/linux/provision-csharp-hls-generator-host-v1.py"
SPEC = importlib.util.spec_from_file_location("host_provisioner", SCRIPT)
host = importlib.util.module_from_spec(SPEC)
assert SPEC and SPEC.loader
SPEC.loader.exec_module(host)


class HostProvisionerTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.templates = host.templates(REPO)

    def tearDown(self):
        self.temp.cleanup()

    def test_clean_install_and_idempotent_rerun(self):
        with mock.patch.object(host.stat, "S_IMODE", return_value=0o644):
            backups, created = host.apply_templates(self.root, self.templates, {}, None)
            self.assertEqual([], backups)
            self.assertEqual(sorted(self.templates), sorted(created))
            for rel, expected in self.templates.items():
                target = self.root.joinpath(*Path(rel).parts)
                self.assertEqual(expected, target.read_bytes())
            backups, created = host.apply_templates(self.root, self.templates, {}, None)
        self.assertEqual([], backups)
        self.assertEqual([], created)

    def test_unknown_conflict_refused_without_mutation(self):
        rel = sorted(self.templates)[0]
        target = self.root.joinpath(*Path(rel).parts)
        target.parent.mkdir(parents=True)
        target.write_bytes(b"operator-owned config\n")
        with self.assertRaisesRegex(host.ProvisionError, "not allow-listed"):
            host.apply_templates(self.root, self.templates, {}, None)
        self.assertEqual(b"operator-owned config\n", target.read_bytes())

    def test_allow_listed_replacement_has_exact_backup(self):
        rel = sorted(self.templates)[0]
        target = self.root.joinpath(*Path(rel).parts)
        target.parent.mkdir(parents=True)
        prior = b"known prior config\n"
        target.write_bytes(prior)
        os.chmod(target, 0o640)
        before = target.stat()
        backup_dir = self.root / "backup"
        with mock.patch.object(host, "ensure_root_private_directory"):
            backups, _ = host.apply_templates(
                self.root, self.templates, {rel: host.sha256(prior)}, backup_dir
            )
        self.assertEqual(1, len(backups))
        row = backups[0]
        backup = Path(row["backupPath"])
        self.assertEqual(prior, backup.read_bytes())
        self.assertEqual(host.stat.S_IMODE(before.st_mode), row["mode"])
        self.assertEqual(before.st_mtime_ns, row["mtimeNs"])
        self.assertEqual(self.templates[rel], target.read_bytes())

    def test_missing_systemd_pid1_is_refused(self):
        wsl = self.root / "wslconfig"
        wsl.write_text("[wsl2]\nmemory=16gb\nprocessors=8\nswap=0\n")
        with self.assertRaisesRegex(host.ProvisionError, "systemd PID 1"):
            host.validate_effective_host(self.root, "systemctl", wsl)

    def test_effective_limit_mismatch_is_refused(self):
        (self.root / "proc/1").mkdir(parents=True)
        (self.root / "proc/1/comm").write_text("systemd\n")
        wsl = self.root / "wslconfig"
        wsl.write_text("[wsl2]\nmemory=16gb\nprocessors=8\nswap=0\n")
        with mock.patch.object(host, "systemctl_output", side_effect=["active", ""]):
            with self.assertRaisesRegex(host.ProvisionError, "cgroup path"):
                host.validate_effective_host(self.root, "systemctl", wsl)

    def test_wslconfig_mismatch_is_actionable(self):
        wsl = self.root / "wslconfig"
        wsl.write_text("[wsl2]\nmemory=8gb\nprocessors=8\nswap=0\n")
        with self.assertRaisesRegex(host.ProvisionError, "restart WSL"):
            host.validate_wslconfig(wsl)

    def test_missing_effective_global_limits_are_refused(self):
        (self.root / "proc").mkdir()
        (self.root / "proc/meminfo").write_text(
            "MemTotal:       16778240 kB\nSwapTotal:             0 kB\n"
        )
        with mock.patch.object(host.os, "cpu_count", return_value=8):
            with self.assertRaisesRegex(host.ProvisionError, "exceeds 16 GiB"):
                host._validate_effective_global_caps(self.root)

    def test_mock_issuer_receipt_sha_is_verified(self):
        attestation = self.root / "attestation.json"
        pin = self.root / "attestation.sha256"
        payload = b'{"Schema":"test"}\n'
        digest = host.sha256(payload)
        attestation.write_bytes(payload)
        pin.write_text(digest + "\n")
        completed = mock.Mock(stdout='{"sha256":"' + digest + '"}', returncode=0)
        with mock.patch.object(host.subprocess, "run", return_value=completed) as run:
            result = host._run_issuer("python", self.root / "issuer.py", attestation, pin)
        self.assertEqual(digest, result["attestationSha256"])
        run.assert_called_once()

    def test_signing_pin_mismatch_is_refused(self):
        private = self.root / "private.pem"
        public = self.root / "public.pem"
        private.write_bytes(b"private")
        public.write_bytes(b"public")
        info = mock.Mock(st_uid=0, st_mode=0o100600)
        with mock.patch.object(Path, "stat", return_value=info), \
             mock.patch.object(host, "ensure_plain_file", side_effect=[b"private", b"public"]), \
             mock.patch.object(host, "_openssl_public_der", return_value=b"der"):
            with self.assertRaisesRegex(host.ProvisionError, "external SHA-256 pin"):
                host.verify_signing_key_pair(private, public, "0" * 64, "key-v1")


if __name__ == "__main__":
    unittest.main()
