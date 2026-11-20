"""Core-only CI contract regressions. Static policy checks are not .NET build evidence."""
from pathlib import Path
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[2]


class CoreCiBoundaryTests(unittest.TestCase):
    def test_default_cli_has_no_implicit_compiler_checkout(self):
        project = ET.parse(ROOT / 'src/CircuitWeave.Cli/CircuitWeave.Cli.csproj').getroot()
        defaults = [p for p in project.iter('EnableBridgeHwirCompat')]
        self.assertTrue(defaults, 'Core-only default property must be explicit')
        self.assertEqual('false', defaults[0].text)
        for item in project.iter('ProjectReference'):
            path = item.attrib['Include']
            if 'BridgeHwirProject' in path:
                group = next((g for g in project.iter('ItemGroup') if item in list(g)), None)
                self.assertIsNotNone(group, 'Bridge reference must have its own opt-in group')
                self.assertIn("'$(EnableBridgeHwirCompat)' == 'true'",
                              group.attrib.get('Condition', ''))
                self.assertIn("'$(BridgeHwirProject)' != ''",
                              item.attrib.get('Condition', ''))
            else:
                self.assertNotIn('HybridCPU-Compilers', path)
                self.assertNotIn('CircuitWeave-main', path)
                self.assertNotIn('../../../', path.replace('\\', '/'))

    def test_p04_owner_guard_uses_actual_master_not_historical_main(self):
        workflow = (ROOT / '.github/workflows/cw-p04-elaboration.yml').read_text(encoding='utf-8')
        self.assertIn('git fetch --no-tags origin master', workflow)
        self.assertIn('git diff --name-only origin/master...HEAD', workflow)
        self.assertNotIn('origin/main', workflow)
        self.assertNotIn('git fetch --no-tags origin main', workflow)
        self.assertIn("github.event_name == 'pull_request'", workflow)
        self.assertIn("startsWith(github.head_ref, 'feat/cw-p04-')", workflow)
        self.assertIn("startsWith(github.head_ref, 'fix/cw-p04-')", workflow)
        self.assertIn('if [[ -z "$changed" ]]', workflow)
        self.assertIn('P04 path ownership violation:', workflow)

    def test_optin_bridge_host_requires_two_independent_sdk_arguments(self):
        script = (ROOT / 'eng/cw-int-02-bridge-compat.sh').read_text(encoding='utf-8')
        self.assertIn('core_sdk_pin="$4"', script)
        self.assertIn('bridge_sdk_pin="$5"', script)
        self.assertIn("CWINT0209 WrongSdk:", script)
        for required in ('-p:CircuitWeaveRepoRoot=', '-p:CircuitWeaveExpectedHeadSha=',
                         '-p:BridgeExpectedSdkVersion=', '-p:BridgeHwirProject='):
            self.assertIn(required, script)
        self.assertIn('git -C "$root" status --porcelain=v1 --untracked-files=all', script)
        self.assertIn('--preflight-only', script)


if __name__ == '__main__':
    unittest.main()
