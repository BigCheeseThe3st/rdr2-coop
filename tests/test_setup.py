"""Tests for setup.py's version switch (--versions, --switch): no game and no network needed.

    cd tests && python3 -m unittest test_setup

The same cases as the Windows manager's tests in NetTests.cs ("version manager: ..."): the two do one job.
"""
import base64
import importlib.util
import json
import re
import shutil
import tempfile
import unittest
import zipfile
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
spec = importlib.util.spec_from_file_location("coop_setup", ROOT / "setup.py")
setup = importlib.util.module_from_spec(spec)
spec.loader.exec_module(setup)


def asset(name, digest=None):
    return {"name": name, "digest": digest}


def release(tag, published, pre=False, draft=False, signed=True, mod=None):
    v = tag[1:]
    assets = [asset(f"RDR2-Coop-{v}.zip"), asset("RDR2Coop.net9.dll", mod)] + ([asset(f"RDR2-Coop-{v}.zip.sig")] if signed else [])
    return {"tag_name": tag, "draft": draft, "prerelease": pre, "published_at": published, "assets": assets}


class Versions(unittest.TestCase):
    def test_signed_releases_only_newest_first_by_date(self):
        text = json.dumps([
            release("v0.9.1-beta.11", "2026-12-06T14:45:14Z", pre=True),
            release("v0.9.1-beta.99", "2026-12-07T00:00:00Z", pre=True, signed=False),
            release("v0.9.2", None, draft=True),
            release("v0.9.0-beta.8.8", "2026-12-01T20:22:50Z", pre=True),
            release("v0.8.2", "2026-12-02T21:29:58Z", mod="sha256:" + "AB" * 32),
            {"tag_name": "beta-channel", "prerelease": True, "published_at": "2026-10-25T00:28:39Z", "assets": [asset("latest.txt")]},
            release("v../../x", "2026-12-08T00:00:00Z"),
        ])
        found = setup.versions(text)
        self.assertEqual([f["version"] for f in found], ["0.9.1-beta.11", "0.8.2", "0.9.0-beta.8.8"])
        self.assertEqual([f["beta"] for f in found], [True, False, True])
        self.assertEqual(found[1]["mod_sha256"], "ab" * 32)
        self.assertIsNone(found[0]["mod_sha256"])

    def test_an_error_reply_is_no_list(self):
        self.assertEqual(setup.versions('{"message":"API rate limit exceeded"}'), [])
        self.assertEqual(setup.versions("["), [])


class Signature(unittest.TestCase):
    def test_only_the_keys_own_signature_passes(self):
        # The throwaway key and signature of NetTests.cs (UpdateSignature): both checks must agree.
        cs = (ROOT / "tests/NetTests.cs").read_text(encoding="utf-8")
        key = re.search(r'const string TestKey = "([^"]+)"', cs).group(1)
        sig = base64.b64decode(re.search(r'const string TestSig = "([^"]+)"', cs).group(1))
        msg = b"RDR2 Co-op update check test"
        self.assertTrue(setup.signed(msg, sig, key))
        self.assertFalse(setup.signed(b"S" + msg[1:], sig, key))
        self.assertFalse(setup.signed(msg, sig[:10] + bytes([sig[10] ^ 1]) + sig[11:], key))
        self.assertFalse(setup.signed(msg, sig, setup.RELEASE_KEY))
        self.assertFalse(setup.signed(msg, b"", key))

    def test_the_release_key_is_the_mods(self):
        cs = (ROOT / "src/Net/UpdateCheck.cs").read_text(encoding="utf-8")
        self.assertEqual(setup.RELEASE_KEY, re.search(r'ReleaseKey = "([^"]+)"', cs).group(1))


class Switch(unittest.TestCase):
    def setUp(self):
        self.root = Path(tempfile.mkdtemp(prefix="rdr2coop-setup-test-"))
        self.game = self.root / "game"
        mod = self.game / "RDR2Coop"
        (mod / "runtime").mkdir(parents=True)
        (mod / "backup").mkdir()
        (self.game / "scripts").mkdir()
        (self.game / "RDR2Coop.asi").write_text("asi 2")
        (mod / "RDR2Coop.dll").write_text("mod 2")
        (mod / "runtime/only-in-2.dll").write_text("x")
        (mod / "backup/SRDR30000").write_text("my save")
        (self.game / "scripts/RDR2Coop.ini").write_text("Name=Me")

    def tearDown(self):
        shutil.rmtree(self.root)

    def download(self, version, *extra):
        path = self.root / f"RDR2-Coop-{version}.zip"
        files = {"RDR2-Coop/RDR2Coop.asi": f"asi {version}", "RDR2-Coop/RDR2Coop/RDR2Coop.dll": f"mod {version}",
                 f"RDR2-Coop/RDR2Coop/runtime/only-in-{version}.dll": "x", "RDR2-Coop/RDR2Coop/backup/SRDR30000": "not yours",
                 "RDR2-Coop/scripts/RDR2Coop.ini": "Name=", "RDR2-Coop/setup.py": "setup"}
        files.update({name: "extra" for name in extra})
        with zipfile.ZipFile(path, "w") as z:
            for name, text in files.items():
                z.writestr(name, text)
        return path

    def whole(self):
        mod = self.game / "RDR2Coop"
        return ((self.game / "RDR2Coop.asi").read_text() == "asi 2" and (mod / "RDR2Coop.dll").read_text() == "mod 2"
                and (mod / "runtime/only-in-2.dll").is_file() and (mod / "backup/SRDR30000").read_text() == "my save"
                and len(list(self.game.iterdir())) == 3)

    def test_a_switch_swaps_the_mods_files_and_keeps_saves_and_settings(self):
        mod = self.game / "RDR2Coop"
        steps = []
        setup.switch_files(self.download("1"), self.game, steps.append)
        self.assertEqual(steps, ["unpack", "swap: old folder aside", "swap: new folder in", "swap: save backups", "swap: loader"])
        self.assertEqual((self.game / "RDR2Coop.asi").read_text(), "asi 1")
        self.assertEqual((mod / "RDR2Coop.dll").read_text(), "mod 1")
        self.assertTrue((mod / "runtime/only-in-1.dll").is_file())
        self.assertFalse((mod / "runtime/only-in-2.dll").exists())
        self.assertEqual((mod / "backup/SRDR30000").read_text(), "my save")
        self.assertEqual((self.game / "scripts/RDR2Coop.ini").read_text(), "Name=Me")
        self.assertEqual(sorted(p.name for p in self.game.iterdir()), ["RDR2Coop", "RDR2Coop.asi", "scripts"])
        setup.switch_files(self.download("2"), self.game)
        self.assertTrue(self.whole())

    def test_a_cut_off_switch_is_finished_or_undone(self):
        mod, old = self.game / "RDR2Coop", self.game / "RDR2Coop.old"
        mod.rename(old)
        mod.mkdir()
        (mod / "RDR2Coop.dll").write_text("mod 3")
        setup.recover(self.game)
        self.assertEqual((mod / "backup/SRDR30000").read_text(), "my save")
        self.assertFalse(old.exists())
        mod.rename(old)
        setup.recover(self.game)
        self.assertEqual((mod / "RDR2Coop.dll").read_text(), "mod 3")
        self.assertFalse(old.exists())

    def test_a_bad_download_or_a_failed_swap_leaves_the_old_version_whole(self):
        with self.assertRaisesRegex(ValueError, "outside the mod's folder"):
            setup.switch_files(self.download("1", "RDR2-Coop/RDR2Coop/../../evil.txt"), self.game)
        self.assertTrue(self.whole())
        self.assertFalse((self.root / "evil.txt").exists())

        other = self.root / "other.zip"
        with zipfile.ZipFile(other, "w") as z:
            z.writestr("readme.txt", "hello")
        with self.assertRaisesRegex(ValueError, "isn't an RDR2 Co-op download"):
            setup.switch_files(other, self.game)
        self.assertTrue(self.whole())

        other.write_text("not a zip at all")
        with self.assertRaises(zipfile.BadZipFile):
            setup.switch_files(other, self.game)
        self.assertTrue(self.whole())

        good = self.download("1")
        for stage in ("swap: old folder aside", "swap: new folder in", "swap: save backups", "swap: loader"):
            def stop(name, stage=stage):
                if name == stage:
                    raise OSError("stopped at " + name)
            with self.assertRaisesRegex(OSError, "stopped at " + stage):
                setup.switch_files(good, self.game, stop)
            self.assertTrue(self.whole(), stage)
        setup.switch_files(good, self.game)
        self.assertEqual((self.game / "RDR2Coop/RDR2Coop.dll").read_text(), "mod 1")


if __name__ == "__main__":
    unittest.main()
