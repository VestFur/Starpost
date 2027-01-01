"""Offline WPF review for per-instance management, using synthetic local fixture jars only."""
import os,sys,subprocess,tempfile,shutil,json
from pathlib import Path
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root))
import Build
evidence=root.parents[1]/"并行任务/manage-343"
evidence.mkdir(parents=True,exist_ok=True)
sandbox=evidence/"sandbox"
pictures=evidence/"screens"
if sandbox.exists(): shutil.rmtree(sandbox)
sandbox.mkdir(parents=True);pictures.mkdir(parents=True,exist_ok=True)
with tempfile.TemporaryDirectory(prefix="SPManage-") as d:
    out=Path(d)
    app=out/"AppRegistration.cs"
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id=""; } }','ascii')
    exe=out/"ReviewManage.exe"
    Build.run([Build.CSC,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/utf8output',
              '/lib:'+str(Build.CSC.parent/'WPF'),*['/r:'+k+'.dll' for k in Build.DLL],
              '/resource:'+str(root/'assets/StarpostTitleAgent.jar')+',Starpost.TitleAgent.jar',
              '/target:exe','/main:Starpost.Check343Manage','/out:'+str(exe),
              app,root/'Tests/Check343Manage.cs',*[root/x for x in Build.SOURCES]],out)
    run=subprocess.run([exe,str(sandbox),str(root),str(pictures)],cwd=out,timeout=90,env={**os.environ,'STARPOST_LOCAL_MUSIC_ONLY':'1'},capture_output=True)
    text=(run.stdout+run.stderr).decode('utf8','replace')
    print(text)
    (evidence/"run.log").write_text(text,'utf8')
    (evidence/"result.json").write_text(json.dumps({"returncode":run.returncode,"output":text},ensure_ascii=False,indent=2),'utf8')
    if not run.returncode:
        (root/"Tests/Check343Manage.txt").write_text(run.stdout.decode('utf8','replace'),'utf8')
        shutil.copy2(root/"Tests/Check343Manage.txt",evidence/"Check343Manage.txt")
    sys.exit(run.returncode)
