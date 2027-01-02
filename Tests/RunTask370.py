"""Offline WPF tests for the 3.7.0 unified task center and its three entry points."""
import os,sys,subprocess,tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root))
import Build
outdir=root.parents[1]/'验证'/'tasks-370'
outdir.mkdir(parents=True,exist_ok=True)
pictures=outdir/'screens';pictures.mkdir(exist_ok=True)
with tempfile.TemporaryDirectory(prefix='SPTask370-') as d:
    out=Path(d)
    app=out/'AppRegistration.cs'
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id=""; } }','ascii')
    exe=out/'ReviewTask370.exe'
    Build.run([Build.CSC,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/utf8output',
              '/lib:'+str(Build.CSC.parent/'WPF'),*['/r:'+k+'.dll' for k in Build.DLL],
              '/target:exe','/main:Starpost.CheckTask370','/out:'+str(exe),
              app,root/'Tests/CheckTask370.cs',*[root/x for x in Build.SOURCES]],out)
    env={**os.environ,'STARPOST_LOCAL_MUSIC_ONLY':'1','STARPOST_TEST_HOME':str(out/'home')}
    run=subprocess.run([exe,out,root/'UI/Shell.xaml',pictures],cwd=out,timeout=150,env=env,capture_output=True)
    text=(run.stdout+run.stderr).decode('utf8','replace')
    print(text)
    (outdir/'CheckTask370.txt').write_text(text,'utf-8')
    sys.exit(run.returncode)
