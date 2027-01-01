"""Security regression checks for archive restore and diagnostic redaction."""
import os,sys,subprocess,tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root))
import Build
with tempfile.TemporaryDirectory(prefix='SPSec-') as d:
    out=Path(d)
    app=out/'AppRegistration.cs'
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id=""; } }','ascii')
    exe=out/'Security.exe'
    Build.run([Build.CSC,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/utf8output',
              '/lib:'+str(Build.CSC.parent/'WPF'),*['/r:'+k+'.dll' for k in Build.DLL],
              '/target:exe','/main:Starpost.CheckSecurity','/out:'+str(exe),
              app,root/'Tests/CheckSecurity.cs',*[root/x for x in Build.SOURCES]],out)
    temp=out/'temp';temp.mkdir()
    env={**os.environ,'TEMP':str(temp),'TMP':str(temp)}
    run=subprocess.run([exe,str(temp)],cwd=out,timeout=90,env=env,capture_output=True)
    text=(run.stdout+run.stderr).decode('utf8','replace')
    print(text)
    (root/'Tests/CheckSecurity.txt').write_text(text,'utf8')
    sys.exit(run.returncode)
