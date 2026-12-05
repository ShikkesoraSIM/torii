import hashlib
import json
from pathlib import Path
import tarfile
import tempfile
import unittest
import zipfile

from release_contract import archive, required_assets, validate_assets


class ReleaseContractTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)
        self.version = '2026.1117.1-nova'
        for name in required_assets(self.version):
            (self.root / name).write_bytes(b'fixture')
        for channel, suffix in [('win', ''), ('win-arm64', '-win-arm64')]:
            name = f'torii-{self.version}{suffix}-full.nupkg'
            entry = {'Version': self.version, 'FileName': name, 'Size': 7, 'SHA256': hashlib.sha256(b'fixture').hexdigest()}
            (self.root / f'releases.{channel}.json').write_text(json.dumps({'Assets': [entry]}))
            (self.root / f'assets.{channel}.json').write_text(json.dumps([{'RelativeFileName': name}]))

    def test_complete_release(self):
        self.assertEqual(len(validate_assets(self.root, self.version)), 22)

    def test_each_platform_is_required(self):
        for name in required_assets(self.version):
            with self.subTest(name=name):
                contents = (self.root / name).read_bytes()
                (self.root / name).unlink()
                with self.assertRaises(ValueError):
                    validate_assets(self.root, self.version)
                (self.root / name).write_bytes(contents)

    def test_mixed_stream_is_rejected(self):
        (self.root / 'torii-2026.1117.1-torii-full.nupkg').write_bytes(b'old')
        with self.assertRaisesRegex(ValueError, 'Mixed streams'):
            validate_assets(self.root, self.version)

    def test_changed_package_is_rejected(self):
        (self.root / f'torii-{self.version}-full.nupkg').write_bytes(b'changed')
        with self.assertRaisesRegex(ValueError, 'hash mismatch'):
            validate_assets(self.root, self.version)

    def test_missing_installer_reference_is_rejected(self):
        (self.root / 'assets.win.json').write_text('[{"RelativeFileName":"old-Setup.exe"}]')
        with self.assertRaisesRegex(ValueError, 'Asset index'):
            validate_assets(self.root, self.version)

    def test_unix_executable_permissions(self):
        source = self.root / 'source'
        source.mkdir()
        (source / 'torii').write_bytes(b'executable')
        (source / 'Install Torii.command').write_bytes(b'#!/bin/bash\r\necho test\r\n')
        (source / 'data.json').write_text('{}')
        archive(source, self.root / 'test.zip')
        with zipfile.ZipFile(self.root / 'test.zip') as packed:
            self.assertEqual((packed.getinfo('torii').external_attr >> 16) & 0o777, 0o755)
            self.assertEqual((packed.getinfo('Install Torii.command').external_attr >> 16) & 0o777, 0o755)
            self.assertEqual(packed.read('Install Torii.command'), b'#!/bin/bash\necho test\n')
        archive(source, self.root / 'test.tar.gz')
        with tarfile.open(self.root / 'test.tar.gz') as packed:
            self.assertEqual(packed.getmember('torii').mode, 0o755)
            self.assertEqual(packed.getmember('data.json').mode, 0o644)

    def test_release_workflow_enforces_master_and_nova_only(self):
        repo_root = Path(__file__).resolve().parents[2]
        workflow = (repo_root / '.github' / 'workflows' / 'local-windows.yml').read_text(encoding='utf-8')
        self.assertIn('Enforce release branch policy', workflow)
        self.assertIn('refs/heads/master', workflow)
        self.assertIn('refs/heads/nova', workflow)
        self.assertIn('test_release_contract.py', workflow)

    def test_critical_torii_features_present(self):
        repo_root = Path(__file__).resolve().parents[2]
        required_files = [
            'osu.Game/Screens/Play/HUD/HitErrorMeters/LegacyBarHitErrorMeter.cs',
            'osu.Game/Torii/OpenFolders/OpenFoldersStore.cs',
            'osu.Game/Overlays/Settings/Sections/Torii/ToriiOpenFoldersSettings.cs',
            'osu.Game/Screens/Play/Practice/PracticePlayer.cs',
        ]
        for rel in required_files:
            with self.subTest(file=rel):
                self.assertTrue((repo_root / rel).is_file(), f'Missing critical Torii file: {rel}')

        program_cs = (repo_root / 'osu.Desktop' / 'Program.cs').read_text(encoding='utf-8')
        self.assertIn('SetProcessInformation', program_cs)

        legacy_skin_cs = (repo_root / 'osu.Game' / 'Skinning' / 'LegacySkin.cs').read_text(encoding='utf-8')
        self.assertIn('new LegacyBarHitErrorMeter()', legacy_skin_cs)


if __name__ == '__main__':
    unittest.main()
