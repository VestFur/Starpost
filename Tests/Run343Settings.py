from pathlib import Path
import os, sys, tempfile, subprocess, shutil, traceback

ROOT = Path(__file__).resolve().parents[1]
B = ROOT.parents[1]
OUT = B / '并行任务' / 'settings-343'
OUT.mkdir(parents=True, exist_ok=True)
sys.path.insert(0, str(ROOT))
import Build
log = []
def say(s):
    print(s, flush=True)
    log.append(s)

code = 1; out = None
try:
    tmp = tempfile.mkdtemp(prefix='SP343S-')
    out = Path(tmp)
    exe = out / 'Check343Settings.exe'
    app = out / 'AppRegistration.cs'
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id = ""; } }', encoding='utf-8')
    args = [Build.CSC, '/nologo', '/langversion:5', '/codepage:65001', '/platform:x64', '/utf8output',
            '/lib:' + str(Build.CSC.parent / 'WPF'),
            *['/r:' + k + '.dll' for k in Build.DLL],
            '/target:exe', '/main:Starpost.Check343Settings', '/out:' + str(exe),
            str(app), str(ROOT / 'Tests' / 'Check343Settings.cs'), *[str(ROOT / x) for x in Build.SOURCES]]
    say('BUILD_START')
    cp = subprocess.run(args, cwd=str(out), capture_output=True, timeout=180)
    say((cp.stdout or b'').decode('utf-8', 'replace'))
    say((cp.stderr or b'').decode('utf-8', 'replace'))
    say('BUILD_EXIT=' + str(cp.returncode))
    if cp.returncode == 0:
        env = {**os.environ, 'STARPOST_LOCAL_MUSIC_ONLY': '1', 'STARPOST_TEST_HOME': str(out / 'home')}
        say('RUN_START')
        rp = subprocess.run([str(exe), str(ROOT / 'UI' / 'Shell.xaml'), str(out / 'root'), str(OUT)], cwd=str(out), timeout=240, env=env, capture_output=True)
        so = (rp.stdout or b'').decode('utf-8', 'replace'); se = (rp.stderr or b'').decode('utf-8', 'replace')
        say(so); say(se)
        code = rp.returncode
        say('RUN_EXIT=' + str(code))
    else:
        say('BUILD_FAILED')
except Exception:
    say(traceback.format_exc()); code = 1
finally:
    (OUT / 'result.txt').write_text('\n'.join(log), encoding='utf-8')
    if out is not None: shutil.rmtree(out, ignore_errors=True)
sys.exit(code)
