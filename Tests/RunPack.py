import os,sys,subprocess,tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root))
import Build
with tempfile.TemporaryDirectory(prefix='SPPack-') as d:
    out=Path(d)
    app=out/'AppRegistration.cs'
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id=""; } }','ascii')
    exe=out/'CheckPack.exe'
    Build.run([Build.CSC,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/utf8output',
              '/lib:'+str(Build.CSC.parent/'WPF'),*['/r:'+k+'.dll' for k in Build.DLL],
              '/target:exe','/main:Starpost.CheckPack','/out:'+str(exe),
              app,root/'Tests/CheckPack.cs',*[root/x for x in Build.SOURCES]],out)
    args=[str(exe),str(out/'cache')]+sys.argv[1:]
    run=subprocess.run(args,cwd=out,timeout=90,capture_output=True)
    text=(run.stdout+run.stderr).decode('utf8','replace')
    print(text)
    if not run.returncode:(root/'Tests/CheckPack.txt').write_text(text,'utf8')
    sys.exit(run.returncode)
