r"""Offline checks for Starpost packaged (MSIX) runtime adaptation (P4).

Compiles the real application sources plus Tests/CheckPackagedRuntime.cs with the
existing local csc/WPF reference set. All probes use a temporary STARPOST_TEST_HOME,
TEMP and sandbox; no MSIX install, certificate, deployment, or real user data is used.
The test only reads HKCU Run\Starpost / uninstall registry / process list to verify
non-interference and legacy-environment classification.
"""
import os
import sys
import subprocess
import tempfile
from pathlib import Path

root = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root))
import Build


def main():
    try:
        sys.stdout.reconfigure(encoding='utf-8', errors='replace')
        sys.stderr.reconfigure(encoding='utf-8', errors='replace')
    except Exception:
        pass
    with tempfile.TemporaryDirectory(prefix='SPPackagedRuntime-') as d:
        out = Path(d)
        app = out / 'AppRegistration.cs'
        app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id=""; } }', 'ascii')
        exe = out / 'CheckPackagedRuntime.exe'
        Build.run([
            Build.CSC, '/nologo', '/langversion:5', '/codepage:65001', '/platform:x64', '/utf8output',
            '/lib:' + str(Build.CSC.parent / 'WPF'),
            *['/r:' + k + '.dll' for k in Build.DLL],
            '/target:exe', '/main:Starpost.CheckPackagedRuntime', '/out:' + str(exe),
            str(app), str(root / 'Tests' / 'CheckPackagedRuntime.cs'),
            *[str(root / x) for x in Build.SOURCES],
        ], out)
        sandbox = out / 'home'
        sandbox.mkdir()
        run_temp = out / 'run-temp'
        run_temp.mkdir()
        env = dict(os.environ)
        env['STARPOST_TEST_HOME'] = str(sandbox)
        env['STARPOST_LOCAL_MUSIC_ONLY'] = '1'
        env['TEMP'] = str(run_temp)
        env['TMP'] = str(run_temp)
        run = subprocess.run([str(exe), str(root), str(sandbox)], cwd=str(out), env=env,
                             capture_output=True, timeout=240,
                             creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0))
        text = (run.stdout + run.stderr).decode('utf-8', 'replace')
        print(text)
        print('CheckPackagedRuntime exit code:', run.returncode)
        return run.returncode


if __name__ == '__main__':
    sys.exit(main())
