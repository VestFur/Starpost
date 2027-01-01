"""Standalone, offline plan-selection review; uses a local, signed station manifest only."""
import os,sys,subprocess,tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root))
import Build
with tempfile.TemporaryDirectory(prefix='SP343SEL-') as d:
    out=Path(d)
    app=out/'AppRegistration.cs'
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id=""; } }','ascii')
    exe=out/'Selection.exe'
    Build.run([Build.CSC,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/utf8output',
              '/lib:'+str(Build.CSC.parent/'WPF'),*['/r:'+k+'.dll' for k in Build.DLL],
              '/resource:'+str(root/'assets/StarpostTitleAgent.jar')+',Starpost.TitleAgent.jar',
              '/target:exe','/main:Starpost.Check343Selection','/out:'+str(exe),
              app,root/'Tests/Check343Selection.cs',*[root/x for x in Build.SOURCES]],out)
    pictures=root/'Tests/Visual';pictures.mkdir(exist_ok=True)
    sandbox=out/'home';pictures.mkdir(parents=True,exist_ok=True)
    run=subprocess.run([exe,str(sandbox),str(root),str(pictures),str(root/'Tests/Check343Selection.cs')],cwd=out,timeout=70,
        env={**os.environ,'STARPOST_LOCAL_MUSIC_ONLY':'1','STARPOST_TEST_HOME':str(out/'home')},capture_output=True)
    text=(run.stdout+run.stderr).decode('utf8','replace')
    print(text)
    (root/'Tests/Check343Selection.txt').write_text(text,'utf8')
    sys.exit(run.returncode)
