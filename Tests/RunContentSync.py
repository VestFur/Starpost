"""Compile and run the offline content-sync checks (RSA-3072 test key, fetchOverride, no network)."""
import os
import shutil
import subprocess
import sys
import tempfile
import traceback
from pathlib import Path

root = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root))
import Build

D = root.parents[1]
OUTDIR = D / "团队" / "content-v3"
OUTDIR.mkdir(parents=True, exist_ok=True)
LOG = OUTDIR / "CheckContentSync.log"
out = Path(tempfile.mkdtemp(prefix="SPCS-"))
rc = 1
try:
    app = out / "AppRegistration.cs"
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id=""; } }', encoding="ascii")
    exe = out / "ContentSyncCheck.exe"
    cmd = [
        Build.CSC, "/nologo", "/langversion:5", "/codepage:65001", "/platform:x64", "/utf8output",
        "/lib:" + str(Build.CSC.parent / "WPF"),
        *["/r:" + k + ".dll" for k in Build.DLL],
        "/resource:" + str(root / "assets" / "StarpostTitleAgent.jar") + ",Starpost.TitleAgent.jar",
        "/target:exe", "/main:Starpost.CheckContentSync", "/out:" + str(exe),
        str(app), str(root / "Tests" / "CheckContentSync.cs"),
        *[str(root / x) for x in Build.SOURCES],
    ]
    Build.run(cmd, out)
    run = subprocess.run(
        [str(exe), str(out), str(root / "Tests" / "Fixtures" / "station-r2-68.json")],
        cwd=out, timeout=240,
        env={**os.environ, "STARPOST_LOCAL_MUSIC_ONLY": "1", "STARPOST_TEST_HOME": str(out / "home")},
        capture_output=True,
    )
    stdout = run.stdout.decode("utf8", "replace")
    stderr = run.stderr.decode("utf8", "replace")
    print(stdout, end="")
    print(stderr, end="", file=sys.stderr)
    log = stdout + ("\n--- stderr ---\n" + stderr if stderr else "")
    LOG.write_text(log, encoding="utf8")
    rc = run.returncode
except Exception:
    traceback.print_exc()
    LOG.write_text(traceback.format_exc(), encoding="utf8")
    rc = 1
if rc == 0:
    shutil.rmtree(out, ignore_errors=True)
else:
    print("WORKDIR=" + str(out))
print("RUN_EXIT=" + str(rc))
sys.exit(rc)
