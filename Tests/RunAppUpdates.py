"""Offline signed-update verification: temp RSA key and loopback server only."""
import os,sys,subprocess,tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root))
import Build
with tempfile.TemporaryDirectory(prefix='SPUpd-') as d:
    out=Path(d)
    exe=out/'CheckAppUpdates.exe'
    Build.run([Build.CSC,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/utf8output',
              '/lib:'+str(Build.CSC.parent/'WPF'),*['/r:'+k+'.dll' for k in Build.DLL],
              '/target:exe','/main:Starpost.CheckAppUpdates','/out:'+str(exe),
              str(root/'Engine/AppUpdates.cs'),str(root/'Tests/CheckAppUpdates.cs')],out)
    run=subprocess.run([str(exe)],cwd=out,timeout=120,capture_output=True)
    text=(run.stdout+run.stderr).decode('utf8','replace')
    print(text)
    if not run.returncode:(root/'Tests/CheckAppUpdates.txt').write_text(run.stdout.decode('utf8','replace'),'utf8')
    sys.exit(run.returncode)
