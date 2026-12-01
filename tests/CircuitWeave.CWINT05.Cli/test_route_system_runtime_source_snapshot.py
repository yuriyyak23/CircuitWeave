import hashlib
import importlib.util
import json
from pathlib import Path
import tarfile
import tempfile
import unittest
from unittest import mock


ROOT = Path(__file__).resolve().parents[2]
BUILDER_PATH = ROOT / "tools/linux/snapshot-csharp-hls-route-system-runtime-source.py"
SPEC = importlib.util.spec_from_file_location("route_system_source_snapshot_builder", BUILDER_PATH)
builder = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(builder)


def sha(raw: bytes) -> str:
    return hashlib.sha256(raw).hexdigest()


def canonical(value) -> bytes:
    return json.dumps(value, ensure_ascii=False, sort_keys=True, separators=(",", ":")).encode("utf-8")


def packages_index(rows) -> bytes:
    return "".join(
        f"Package: {name}\nVersion: {version}\nArchitecture: amd64\nFilename: {filename}\nSHA256: {archive_sha}\n\n"
        for name, version, filename, archive_sha in rows
    ).encode("utf-8")


def signed_release(indexes: dict[str, bytes]) -> bytes:
    lines = "".join(f" {sha(data)} {len(data)} {path}\n" for path, data in sorted(indexes.items()))
    return ("-----BEGIN PGP SIGNED MESSAGE-----\nHash: SHA256\n\nOrigin: Ubuntu\nSHA256:\n" +
            lines + "-----BEGIN PGP SIGNATURE-----\n\nfake signature\n-----END PGP SIGNATURE-----\n").encode()


class SourceSnapshotBuilderTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.root = Path(self.temp.name)
        self.offline = self.root / "metadata"
        self.offline.mkdir()
        self.manifest_path = self.root / "manifest.json"
        self.keyring_path = self.root / "ubuntu-archive-keyring.gpg"
        self.output = self.root / "source-evidence.tar.gz"
        self.keyring = b"synthetic trusted keyring"
        self.keyring_path.write_bytes(self.keyring)
        self.alpha_sha = "a" * 64
        self.beta_sha = "b" * 64
        self.gamma_sha = "c" * 64
        alpha_path = "pool/main/a/alpha/alpha_1_amd64.deb"
        beta_path = "pool/universe/b/beta/beta_2_amd64.deb"
        gamma_path = "pool/main/g/gamma/gamma_1_amd64.deb"
        delta_path = "pool/universe/d/delta/delta_1_amd64.deb"
        self.manifest = {
            "schema": builder._VERIFIER.MANIFEST_SCHEMA, "distribution": "ubuntu",
            "release": "26.04", "architecture": "amd64",
            "packages": [
                {"name": "alpha", "version": "1", "architecture": "amd64", "fileName": "alpha_1_amd64.deb",
                 "url": "https://security.ubuntu.com/ubuntu/" + alpha_path, "sha256": self.alpha_sha},
                {"name": "beta", "version": "2", "architecture": "amd64", "fileName": "beta_2_amd64.deb",
                 "url": "https://security.ubuntu.com/ubuntu/" + beta_path, "sha256": self.beta_sha},
            ],
        }
        self.manifest_path.write_bytes(canonical(self.manifest))
        release_main = packages_index([("alpha", "1", alpha_path, self.alpha_sha)])
        release_universe = packages_index([("delta", "1", delta_path, "f" * 64)])
        security_main = packages_index([
            ("alpha", "1", alpha_path, "e" * 64),
            ("gamma", "1", gamma_path, self.gamma_sha),
        ])
        security_universe = packages_index([("beta", "2", beta_path, self.beta_sha)])
        (self.offline / "release.InRelease").write_bytes(signed_release({
            "main/binary-amd64/Packages": release_main,
            "universe/binary-amd64/Packages": release_universe,
        }))
        (self.offline / "release.main.Packages").write_bytes(release_main)
        (self.offline / "release.universe.Packages").write_bytes(release_universe)
        (self.offline / "security.InRelease").write_bytes(signed_release({
            "main/binary-amd64/Packages": security_main,
            "universe/binary-amd64/Packages": security_universe,
        }))
        (self.offline / "security.main.Packages").write_bytes(security_main)
        (self.offline / "security.universe.Packages").write_bytes(security_universe)

    def tearDown(self):
        self.temp.cleanup()

    @staticmethod
    def fake_gpgv(args, **kwargs):
        if "--keyring" not in args:
            raise AssertionError("gpgv did not receive the pinned keyring")
        status = ("[GNUPG:] VALIDSIG " + builder._VERIFIER.UBUNTU_ARCHIVE_FINGERPRINT +
                  " 20261130 0 4 0 1 10 00 " + builder._VERIFIER.UBUNTU_ARCHIVE_FINGERPRINT + "\n")
        return type("Result", (), {"returncode": 0, "stdout": status.encode(), "stderr": b""})()

    def build_with_pinned_test_keyring(self, output):
        with mock.patch.object(builder._VERIFIER, "UBUNTU_ARCHIVE_KEYRING_SHA256", sha(self.keyring)), \
             mock.patch.object(builder._VERIFIER.subprocess, "run", side_effect=self.fake_gpgv):
            return builder.build_snapshot(self.manifest_path, self.keyring_path, output,
                                          offline_directory=self.offline, gpgv="fake-gpgv")

    def test_offline_snapshot_is_deterministic_and_verifies(self):
        first_result = self.build_with_pinned_test_keyring(self.output)
        second = self.root / "second.tar.gz"
        second_result = self.build_with_pinned_test_keyring(second)
        self.assertEqual("Generated", first_result["status"])
        self.assertEqual("Verified", first_result["verificationStatus"])
        self.assertEqual(2, first_result["packageCount"])
        with tarfile.open(self.output, "r:gz") as archive:
            descriptor = json.loads(archive.extractfile("source-snapshot.json").read())
        alpha_binding = next(row for row in descriptor["packageBindings"] if row["name"] == "alpha")
        self.assertEqual("release", alpha_binding["sourceId"])
        self.assertEqual(self.output.read_bytes(), second.read_bytes())
        self.assertEqual(first_result["snapshotSha256"], second_result["snapshotSha256"])

    def test_refuses_unpinned_origin_and_noncanonical_pool_path(self):
        for url in (
            "http://archive.ubuntu.com/ubuntu/pool/main/a/alpha/alpha_1_amd64.deb",
            "https://evil.example/ubuntu/pool/main/a/alpha/alpha_1_amd64.deb",
            "https://archive.ubuntu.com/ubuntu/pool/main/a/../alpha/alpha_1_amd64.deb",
        ):
            with self.subTest(url=url):
                manifest = json.loads(self.manifest_path.read_bytes())
                manifest["packages"][0]["url"] = url
                self.manifest_path.write_bytes(canonical(manifest))
                with self.assertRaisesRegex(ValueError, "pinned Ubuntu HTTPS origins|canonical Ubuntu|path does not match"):
                    self.build_with_pinned_test_keyring(self.root / "refused.tar.gz")
        self.manifest_path.write_bytes(canonical(self.manifest))

    def test_refuses_manifest_binding_mismatch(self):
        changed = json.loads(self.manifest_path.read_bytes())
        changed["packages"][0]["sha256"] = "d" * 64
        self.manifest_path.write_bytes(canonical(changed))
        with self.assertRaisesRegex(ValueError, "signed Packages stanza does not match"):
            self.build_with_pinned_test_keyring(self.root / "refused.tar.gz")

    def test_refuses_index_bytes_that_do_not_match_signed_inrelease(self):
        with (self.offline / "security.universe.Packages").open("ab") as stream:
            stream.write(b"# modified after signing\n")
        with self.assertRaisesRegex(ValueError, "do not match the signed InRelease"):
            self.build_with_pinned_test_keyring(self.root / "refused.tar.gz")

    def test_online_download_rejects_non_ubuntu_origins_and_cross_origin_redirect(self):
        for url in ("http://archive.ubuntu.com/ubuntu/file", "https://evil.example/ubuntu/file",
                    "https://archive.ubuntu.com/ubuntu/pool/main/a/pkg/pkg.deb",
                    "https://archive.ubuntu.com/ubuntu/dists/resolute-security/InRelease"):
            with self.subTest(url=url), self.assertRaisesRegex(ValueError, "pinned Ubuntu HTTPS origins"):
                builder._download(url)
        redirect = builder._SameOriginRedirects()
        request = type("Request", (), {"full_url": "https://archive.ubuntu.com/ubuntu/a"})()
        with self.assertRaisesRegex(ValueError, "left its pinned HTTPS origin"):
            redirect.redirect_request(request, None, 302, "Found", {}, "https://evil.example/ubuntu/b")


if __name__ == "__main__":
    unittest.main()
