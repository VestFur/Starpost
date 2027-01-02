"""Offline WPF checks for the server content sync confirmation UI and apply flow."""
import os
import subprocess
import sys
import tempfile
from pathlib import Path

root = Path(__file__).resolve().parents[1]
sys.path.insert(0, str(root))
import Build

D = root.parents[1]
outdir = D / "tests-350-contentui"
outdir.mkdir(exist_ok=True)
team_strings = root / "Tests" / "fixtures" / "content-sync-i18n.txt"

with tempfile.TemporaryDirectory(prefix="SPCUI-") as d:
    out = Path(d)
    app = out / "AppRegistration.cs"
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id=""; } }', "ascii")
    exe = out / "ContentSyncUI.exe"
    Build.run([Build.CSC, "/nologo", "/langversion:5", "/codepage:65001", "/platform:x64", "/utf8output",
               "/lib:" + str(Build.CSC.parent / "WPF"),
               *["/r:" + k + ".dll" for k in Build.DLL],
               "/resource:" + str(root / "assets" / "StarpostTitleAgent.jar") + ",Starpost.TitleAgent.jar",
               "/target:exe", "/main:Starpost.CheckContentSyncUI", "/out:" + str(exe),
               app, root / "Tests" / "CheckContentSyncUI.cs", *[root / x for x in Build.SOURCES]], out)
    run = subprocess.run([str(exe), str(out), str(team_strings), str(root / "UI" / "I18n.cs"), str(root / "UI" / "Shell.xaml")],
                         cwd=out, timeout=240,
                         env={**os.environ, "STARPOST_LOCAL_MUSIC_ONLY": "1", "STARPOST_TEST_HOME": str(out / "home")},
                         capture_output=True)
    stdout = run.stdout.decode("utf8", "replace")
    stderr = run.stderr.decode("utf8", "replace")
    print(stdout, end="")
    if stderr:
        print(stderr, end="", file=sys.stderr)
    (outdir / "CheckContentSyncUI.log").write_text(stdout + ("\n--- stderr ---\n" + stderr if stderr else ""), "utf8")
    if run.returncode == 0:
        (root / "Tests" / "CheckContentSyncUI.txt").write_text(stdout, "utf8")
    print("RUN_EXIT=" + str(run.returncode))
    sys.exit(run.returncode)
