"""Synthetic R0 policy/unit mutation tests; never a hardware acceptance test."""
import importlib.util
import json
from pathlib import Path
import tempfile
import unittest
from unittest import mock

SRC = Path(__file__).resolve().parents[2] / 'eng/ci/cw_int_01.py'
spec = importlib.util.spec_from_file_location('cw_int_01', SRC)
ci = importlib.util.module_from_spec(spec)
spec.loader.exec_module(ci)


class ContractTests(unittest.TestCase):
    def test_master_push_and_pr_only(self):
        self.assertEqual(['master'], ci.push_branches('on:\n  push:\n    branches: [master]\n  pull_request:\n    paths:\n      - foo\njobs:\n'))
        self.assertIsNone(ci.push_branches('on:\n  pull_request:\n    paths:\n      - foo\njobs:\n'))

    def test_historical_main_and_feature_only(self):
        for branch in ('main', 'feat/old', 'fix/old'):
            with self.subTest(branch=branch), tempfile.TemporaryDirectory() as td:
                root = Path(td)
                folder = root / '.github/workflows'
                folder.mkdir(parents=True)
                for name in ci.MANDATORY:
                    (folder / name).write_text('on:\n  push:\n    branches: [' + branch + ']\njobs:\n  probe:\n    runs-on: ubuntu-latest\n    steps:\n      - run: true\n')
                with self.assertRaisesRegex(ValueError, 'master'):
                    ci.audit_workflows(root)

    def test_empty_job_and_valid_job(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            folder = root / '.github/workflows'
            folder.mkdir(parents=True)
            for name in ci.MANDATORY:
                (folder / name).write_text('on:\n  push:\n    branches: [master]\njobs:\n  probe:\n    runs-on: ubuntu-latest\n    steps:\n      - run: echo ok\n')
            self.assertEqual(2, len(ci.audit_workflows(root)))
            (folder / ci.MANDATORY[0]).write_text('on:\n  push:\n    branches: [master]\njobs:\n  probe:\n    runs-on: ubuntu-latest\n')
            with self.assertRaisesRegex(ValueError, 'without steps'):
                ci.audit_workflows(root)

    def test_false_green_zero_steps_failed_exit_and_native(self):
        for payload in (
            {'status': 'Passed', 'stepsExecuted': 0, 'commands': [{'exitCode': 0}]},
            {'status': 'Passed', 'stepsExecuted': 1, 'commands': []},
            {'status': 'Passed', 'stepsExecuted': 1, 'commands': [{'exitCode': 9}]},
            {'status': 'NotRun', 'nativeStatus': 'Passed'},
        ):
            with self.subTest(payload=payload), self.assertRaisesRegex(ValueError, 'false green'):
                ci.validate_step_record(payload)
        ci.validate_step_record({'status': 'Passed', 'stepsExecuted': 1, 'commands': [{'exitCode': 0}], 'nativeStatus': 'NotRun'})

    def test_real_subprocess_exit_and_output_digest(self):
        rc, log = ci.get_command([__import__('sys').executable, '-c', "import sys; print('negative'); sys.exit(13)"], Path('.'))
        self.assertEqual(13, rc)
        self.assertEqual(ci.digest(log), __import__('hashlib').sha256(log).hexdigest())
        self.assertIn(b'negative', log)

    def test_missing_command_not_run(self):
        rc, _ = ci.get_command(['__cw_nonexistent_dotnet_sdk__'], Path('.'))
        self.assertEqual(127, rc)

    def test_golden_bytes_mutation(self):
        with tempfile.TemporaryDirectory() as td:
            golden = Path(td) / 'golden'
            golden.mkdir()
            source = golden / 'Processor.cs'
            source.write_bytes(b'class Processor {}\r\n')
            a = ci.source_snapshot(golden)
            source.write_bytes(b'class Processor { }\r\n')
            b = ci.source_snapshot(golden)
            self.assertNotEqual(a['treeSha256'], b['treeSha256'])
            self.assertNotEqual(a['fileHashes'], b['fileHashes'])

    def test_golden_symlink_and_invalid_output(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td) / 'core'
            root.mkdir()
            golden = Path(td) / 'golden'
            golden.mkdir()
            (golden / 'Safe.cs').write_bytes(b'class Safe {}')
            with self.assertRaisesRegex(ValueError, 'report output'):
                ci.ensure_workspace(root, golden, golden / 'out')
            with self.assertRaisesRegex(ValueError, 'report output'):
                ci.ensure_workspace(root, golden, root / 'report')
            linked = golden / 'Linked.cs'
            try:
                linked.symlink_to(golden / 'Safe.cs')
            except (OSError, NotImplementedError):
                self.skipTest('symlinks not supported')
            with self.assertRaisesRegex(ValueError, 'symlink'):
                ci.source_snapshot(golden)

    def test_bad_sdk_does_not_execute_build(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td) / 'core'; root.mkdir()
            (root / 'global.json').write_text('{"sdk":{"version":"11.0.100-rc.2.26504.105"}}')
            calls = []
            def command(argv, cwd):
                calls.append(argv)
                return (0, b'abc123\n') if argv[0] == 'git' else (0, b'11.0.0\n')
            with mock.patch.object(ci, 'get_command', side_effect=command):
                self.assertEqual(20, ci.execute(root, Path(td) / 'reports'))
            self.assertEqual(2, len(calls))
            receipt = json.loads((Path(td) / 'reports/receipt.v1.json').read_text())
            self.assertEqual('Blocked', receipt['result'])
            self.assertEqual('NotRun', receipt['goldenSource']['status'])

    def test_missing_sibling_project_reference_blocks_cli(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td) / 'core'; root.mkdir()
            (root / 'global.json').write_text('{"sdk":{"version":"11.0.100-rc.2.26504.105"}}')
            cli = root / 'src/CircuitWeave.Cli/CircuitWeave.Cli.csproj'; cli.parent.mkdir(parents=True)
            cli.write_text('<Project><ItemGroup><ProjectReference Include="../../../missing/Bridge.csproj" /></ItemGroup></Project>')
            def command(argv, cwd):
                if 'msbuild' in argv:
                    return 0, json.dumps({'Items': {'ProjectReference': [
                        {'Identity': '../../../missing/Bridge.csproj'}]}}).encode()
                if '--version' in argv: return 0, b'11.0.100-rc.2.26504.105\n'
                if argv[0] == 'git': return 0, b'aaaa\n'
                return 0, b'info\n'
            with mock.patch.object(ci, 'get_command', side_effect=command):
                self.assertEqual(20, ci.execute(root, Path(td) / 'receipts'))
            r = json.loads((Path(td) / 'receipts/receipt.v1.json').read_text())
            self.assertEqual('Passed', r['matrix']['mandatoryManaged'])
            self.assertEqual('Blocked', r['matrix']['conditionalCli'])
            self.assertEqual('Blocked', r['result'])
            self.assertEqual('Blocked: independent RTL acceptance, native signoff and full Processor CPU', r['downstream'])


    def test_new_build_output_in_golden_is_detected(self):
        with tempfile.TemporaryDirectory() as td:
            golden = Path(td) / 'golden'; golden.mkdir()
            (golden / 'Cpu.cs').write_bytes(b'class Cpu {}')
            a = ci.source_snapshot(golden)
            output = golden / 'obj'; output.mkdir()
            (output / 'leak.dll').write_bytes(b'forbidden')
            b = ci.source_snapshot(golden)
            self.assertEqual(a['treeSha256'], b['treeSha256'])
            self.assertNotEqual(a['worktreeSha256'], b['worktreeSha256'])

    def test_failed_restore_is_failed_not_blocked_or_passed(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td) / 'core'; root.mkdir()
            (root / 'global.json').write_text('{"sdk":{"version":"11.0.100-rc.2.26504.105"}}')
            def command(argv, cwd):
                if argv[0] == 'git': return 0, b'aaaa\n'
                if 'restore' in argv: return 1, b'NU1301: unreachable NuGet\n'
                if '--version' in argv: return 0, b'11.0.100-rc.2.26504.105\n'
                return 0, b'.NET info\n'
            with mock.patch.object(ci, 'get_command', side_effect=command):
                self.assertEqual(20, ci.execute(root, Path(td) / 'logs'))
            r = json.loads((Path(td) / 'logs/receipt.v1.json').read_text())
            self.assertEqual('Failed', r['result'])
            self.assertEqual('Failed', r['matrix']['mandatoryManaged'])
            failed = [x for x in r['commands'] if x['exitCode'] != 0]
            self.assertEqual(1, len(failed))
            raw = (Path(td) / 'logs' / failed[0]['log']).read_bytes()
            self.assertEqual(ci.digest(raw), failed[0]['logSha256'])

    def test_mutation_during_managed_run_marks_receipt_failed(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td) / 'core'; root.mkdir()
            golden = Path(td) / 'golden'; golden.mkdir()
            source = golden / 'Golden.cs'; source.write_bytes(b'class Golden {}')
            (root / 'global.json').write_text('{"sdk":{"version":"11.0.100-rc.2.26504.105"}}')
            cli = root / 'src/CircuitWeave.Cli/CircuitWeave.Cli.csproj'; cli.parent.mkdir(parents=True)
            cli.write_text('<Project><ItemGroup><ProjectReference Include="../../../missing/bridge.csproj"/></ItemGroup></Project>')
            def command(argv, cwd):
                if argv[0] == 'git': return 0, b'aaaa\n'
                if '--version' in argv: return 0, b'11.0.100-rc.2.26504.105\n'
                if 'run' in argv:
                    source.write_bytes(b'class Golden { /* MUTATION */ }')
                return 0, b'ok\n'
            with mock.patch.object(ci, 'get_command', side_effect=command):
                self.assertEqual(20, ci.execute(root, Path(td) / 'logs', golden))
            r = json.loads((Path(td) / 'logs/receipt.v1.json').read_text())
            self.assertEqual('Failed', r['goldenSource']['status'])
            self.assertEqual('Failed', r['result'])

    def test_cancelled_or_timed_out_subprocess_never_passes(self):
        import subprocess
        with mock.patch.object(ci.subprocess, 'run', side_effect=subprocess.TimeoutExpired(['dotnet','build'], 600, b'partial')):
            rc, raw = ci.get_command(['dotnet', 'build'], Path('.'))
        self.assertEqual(124, rc)
        self.assertIn(b'TIMEOUT', raw)


    def test_real_msbuild_evaluation_distinguishes_optional_reference(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            (root / 'src/CircuitWeave.Cli').mkdir(parents=True)
            own = root / 'src/CircuitWeave.Bindings/CircuitWeave.Bindings.csproj'
            own.parent.mkdir(parents=True)
            own.write_text('<Project/>')
            ok = json.dumps({'Items': {'ProjectReference': [
                {'Identity': '../CircuitWeave.Bindings/CircuitWeave.Bindings.csproj'}]}}).encode()
            self.assertEqual([], ci.check_evaluated_refs(root, ok))
            self.assertEqual([], ci.check_evaluated_refs(root, b'{"Items":{"ProjectReference":[]}}'))
            broken = b'{"Items":{"ProjectReference":[{"Identity":"../../../sibling/Bridge.csproj"}]}}'
            self.assertEqual(['../../../sibling/Bridge.csproj'], ci.check_evaluated_refs(root, broken))

    def test_invalid_msbuild_output_fail_closed(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            for raw in (b'', b'ignored', b'{"Items":{}}', b'{"Items":{"ProjectReference":null}}',
                        b'{"Items":{"ProjectReference":[{"Identity":"$(BridgeHwirProject)"}]}}'):
                with self.subTest(raw=raw), self.assertRaises(ValueError):
                    ci.check_evaluated_refs(root, raw)

    def test_eval_projectreference_rejects_symlink(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td)
            (root / 'src/CircuitWeave.Cli').mkdir(parents=True)
            source = root / 'src/CircuitWeave.Bindings/CircuitWeave.Bindings.csproj'
            source.parent.mkdir(parents=True)
            source.write_text('<Project/>')
            linked = root / 'src/linked.csproj'
            try:
                linked.symlink_to(source)
            except (OSError, NotImplementedError):
                self.skipTest('symlink creation unavailable')
            inventory = b'{"Items":{"ProjectReference":[{"Identity":"../linked.csproj"}]}}'
            self.assertEqual(['symlinked ProjectReference: ../linked.csproj'],
                             ci.check_evaluated_refs(root, inventory))

    def test_clean_portable_core_executes_cli_and_p14_in_order(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td) / 'core'; root.mkdir()
            (root / 'global.json').write_text('{"sdk":{"version":"11.0.100-rc.2.26504.105"}}')
            actions = []
            def command(argv, cwd):
                actions.append(argv)
                if argv[0] == 'git': return 0, b'abc123\n'
                if '--version' in argv: return 0, b'11.0.100-rc.2.26504.105\n'
                if 'msbuild' in argv: return 0, b'{"Items":{"ProjectReference":[]}}'
                return 0, b'actual managed test harness exit 0\n'
            with mock.patch.object(ci, 'get_command', side_effect=command):
                self.assertEqual(0, ci.execute(root, Path(td) / 'receipt'))
            r = json.loads((Path(td) / 'receipt/receipt.v1.json').read_text())
            self.assertEqual('Passed', r['matrix']['mandatoryManaged'])
            self.assertEqual('Passed', r['matrix']['conditionalCli'])
            p14 = 'tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj'
            p14_actions = [(i, a) for i, a in enumerate(actions) if p14 in a]
            self.assertEqual(['restore', 'build', 'run'], [a[1] for _, a in p14_actions])
            self.assertEqual(sorted(i for i, _ in p14_actions), [i for i, _ in p14_actions])
            self.assertIn('conditionalCliPreflight', [a['group'] for a in r['commands']])
            self.assertEqual('Blocked', r['matrix']['documentedNativeNoGo'])
            for entry in r['commands']:
                raw = (Path(td) / 'receipt' / entry['log']).read_bytes()
                self.assertEqual(ci.digest(raw), entry['logSha256'])

    def test_real_p14_restore_failure_is_not_fixture_pass(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td) / 'core'; root.mkdir()
            (root / 'global.json').write_text('{"sdk":{"version":"11.0.100-rc.2.26504.105"}}')
            p14 = 'tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj'
            actions = []
            def command(argv, cwd):
                actions.append(argv)
                if argv[0] == 'git': return 0, b'abc123\n'
                if '--version' in argv: return 0, b'11.0.100-rc.2.26504.105\n'
                if 'msbuild' in argv: return 0, b'{"Items":{"ProjectReference":[]}}'
                if len(argv) > 2 and argv[1:3] == ['restore', p14]:
                    return 17, b'NU1301 actual restore blocked\n'
                return 0, b'ok\n'
            with mock.patch.object(ci, 'get_command', side_effect=command):
                self.assertEqual(20, ci.execute(root, Path(td) / 'receipt'))
            r = json.loads((Path(td) / 'receipt/receipt.v1.json').read_text())
            self.assertEqual('Failed', r['matrix']['conditionalCli'])
            self.assertEqual('Failed', r['result'])
            self.assertNotIn('run', [a[1] for a in actions if p14 in a])
            self.assertEqual(17, next(x['exitCode'] for x in r['commands']
                                      if x['argv'][1:3] == ['restore', p14]))

    def test_malformed_evaluated_inventory_blocks_cli_without_false_pass(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td) / 'core'; root.mkdir()
            (root / 'global.json').write_text('{"sdk":{"version":"11.0.100-rc.2.26504.105"}}')
            def command(argv, cwd):
                if argv[0] == 'git': return 0, b'abc123\n'
                if '--version' in argv: return 0, b'11.0.100-rc.2.26504.105\n'
                if 'msbuild' in argv: return 0, b'not-JSON'
                return 0, b'ok\n'
            with mock.patch.object(ci, 'get_command', side_effect=command):
                self.assertEqual(20, ci.execute(root, Path(td) / 'receipt'))
            r = json.loads((Path(td) / 'receipt/receipt.v1.json').read_text())
            self.assertEqual('Passed', r['matrix']['mandatoryManaged'])
            self.assertEqual('Blocked', r['matrix']['conditionalCli'])
            self.assertIn('MSBuild ProjectReference inventory invalid', r['cliBlocker'])
            self.assertEqual('Blocked', r['result']) # managed smoke Passed; R0 is not green

    def test_failed_msbuild_evaluation_cannot_leave_result_passed(self):
        with tempfile.TemporaryDirectory() as td:
            root = Path(td) / 'core'; root.mkdir()
            (root / 'global.json').write_text('{"sdk":{"version":"11.0.100-rc.2.26504.105"}}')
            def command(argv, cwd):
                if argv[0] == 'git': return 0, b'abc123\n'
                if '--version' in argv: return 0, b'11.0.100-rc.2.26504.105\n'
                if 'msbuild' in argv: return 19, b'MSBuild evaluation failed\n'
                return 0, b'ok\n'
            with mock.patch.object(ci, 'get_command', side_effect=command):
                self.assertEqual(20, ci.execute(root, Path(td) / 'receipt'))
            receipt = json.loads((Path(td) / 'receipt/receipt.v1.json').read_text())
            self.assertEqual('Passed', receipt['matrix']['mandatoryManaged'])
            self.assertEqual('Failed', receipt['matrix']['conditionalCli'])
            self.assertEqual('Failed', receipt['result'])


    def test_ambient_bridge_opt_in_cannot_mutate_default_r0(self):
        import os, subprocess
        with mock.patch.dict(os.environ, {
            'EnableBridgeHwirCompat': 'true',
            'BridgeHwirProject': '/untrusted/Bridge.csproj',
            'BridgeHwirRevision': 'f' * 40
        }), mock.patch.object(ci.subprocess, 'run',
                              return_value=subprocess.CompletedProcess(['dotnet','--version'], 0,
                                                                      stdout=b'11.0.100-rc.2.26504.105\n',
                                                                      stderr=b'')) as process:
            rc, raw = ci.get_command(['dotnet', '--version'], Path('.'))
            self.assertEqual(0, rc)
            self.assertIn(b'11.0.100', raw)
            env = process.call_args.kwargs['env']
            self.assertEqual('false', env['EnableBridgeHwirCompat'])
            self.assertNotIn('BridgeHwirProject', env)
            self.assertNotIn('BridgeHwirRevision', env)


if __name__ == '__main__':
    unittest.main()
