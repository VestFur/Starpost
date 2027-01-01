"""Offline WPF review for the content center, using synthetic local folders only."""
import os,sys,subprocess,tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root))
import Build
with tempfile.TemporaryDirectory(prefix='SPContent-') as d:
    out=Path(d)
    app=out/'AppRegistration.cs'
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id=""; } }','ascii')
    exe=out/'ReviewContentUI.exe'
    Build.run([Build.CSC,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/utf8output',
              '/lib:'+str(Build.CSC.parent/'WPF'),*['/r:'+k+'.dll' for k in Build.DLL],
              '/target:exe','/main:Starpost.CheckContentUI','/out:'+str(exe),
              app,root/'Tests/CheckContentUI.cs',*[root/x for x in Build.SOURCES]],out)
    pictures=root/'Tests/Visual';pictures.mkdir(exist_ok=True)
    run=subprocess.run([exe,out,root/'UI/Shell.xaml',pictures],cwd=out,timeout=90,env={**os.environ,'STARPOST_LOCAL_MUSIC_ONLY':'1'},capture_output=True)
    text=(run.stdout+run.stderr).decode('utf8','replace')
    print(text)
    if not run.returncode:(root/'Tests/CheckContentUI.txt').write_text(run.stdout.decode('utf8','replace'),'utf8')
    sys.exit(run.returncode)
