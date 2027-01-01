"""Feature-level offline checks for Starpost. Uses an isolated TEMP directory."""
import os,sys,subprocess,tempfile,shutil
from pathlib import Path
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root))
import Build
with tempfile.TemporaryDirectory(prefix='SPFeatures-') as d:
    out=Path(d)
    app=out/'AppRegistration.cs'
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id=""; } }','ascii')
    exe=out/'Features.exe'
    Build.run([Build.CSC,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/utf8output',
              '/lib:'+str(Build.CSC.parent/'WPF'),*['/r:'+k+'.dll' for k in Build.DLL],
              '/target:exe','/main:Starpost.CheckFeatures','/out:'+str(exe),
              app,root/'Tests/CheckFeatures.cs',*[root/x for x in Build.SOURCES]],out)
    temp=out/'temp';temp.mkdir()
    env={**os.environ,'TEMP':str(temp),'TMP':str(temp)}
    run=subprocess.run([exe,str(temp)],cwd=out,timeout=60,env=env,capture_output=True)
    text=(run.stdout+run.stderr).decode('utf8','replace')
    print(text)
    (root/'Tests/CheckFeatures.txt').write_text(text,'utf8')
    sys.exit(run.returncode)
