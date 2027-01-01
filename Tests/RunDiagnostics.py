"""Standalone, offline diagnostics review: redaction, ZIP export and WPF dialog. No game or network."""
import os,sys,subprocess,tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root))
import Build
with tempfile.TemporaryDirectory(prefix='SPDiag-') as d:
    out=Path(d)
    app=out/'AppRegistration.cs'
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id=""; } }','ascii')
    exe=out/'DiagnosticsReview.exe'
    Build.run([Build.CSC,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/utf8output',
              '/lib:'+str(Build.CSC.parent/'WPF'),*['/r:'+k+'.dll' for k in Build.DLL],
              '/target:exe','/main:Starpost.CheckDiag','/out:'+str(exe),
              app,root/'Tests/CheckDiagnostics.cs',*[root/x for x in Build.SOURCES]],out)
    pictures=root/'Tests/Visual';pictures.mkdir(exist_ok=True)
    run=subprocess.run([exe,out,root/'UI/Shell.xaml',pictures],cwd=out,timeout=150,env={**os.environ,'STARPOST_LOCAL_MUSIC_ONLY':'1'},capture_output=True)
    print((run.stdout+run.stderr).decode('utf8','replace'))
    if not run.returncode:(root/'Tests/CheckDiagnostics.txt').write_text(run.stdout.decode('utf8'),'utf8')
    sys.exit(run.returncode)
