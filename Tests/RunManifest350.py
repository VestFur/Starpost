"""Offline signed server-manifest checks; synthetic test-only key and loopback status server."""
import os,sys,subprocess,tempfile
from pathlib import Path
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root))
import Build
D=root.parents[1]
outdir=D/'tests-350-manifest'
outdir.mkdir(exist_ok=True)
with tempfile.TemporaryDirectory(prefix='SPM350-') as d:
    out=Path(d)
    app=out/'AppRegistration.cs'
    app.write_text('namespace Starpost { internal static class AppRegistration { internal const string Id=""; } }','ascii')
    exe=out/'ManifestReview.exe'
    Build.run([Build.CSC,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/utf8output',
              '/lib:'+str(Build.CSC.parent/'WPF'),*['/r:'+k+'.dll' for k in Build.DLL],
              '/resource:'+str(root/'assets/StarpostTitleAgent.jar')+',Starpost.TitleAgent.jar',
              '/target:exe','/main:Starpost.CheckManifest350','/out:'+str(exe),
              app,root/'Tests/CheckManifest350.cs',*[root/x for x in Build.SOURCES]],out)
    run=subprocess.run([str(exe),str(out),str(root/'Tests/Fixtures/station-r2-68.json'),str(root/'UI/Shell.xaml'),str(root/'Tests/Fixtures/server-manifest-r2-seq2.json')],cwd=out,timeout=240,env={**os.environ,'STARPOST_LOCAL_MUSIC_ONLY':'1','STARPOST_TEST_HOME':str(out/'home')},capture_output=True)
    stdout=run.stdout.decode('utf8','replace');stderr=run.stderr.decode('utf8','replace')
    print(stdout,end='');print(stderr,end='',file=sys.stderr)
    (outdir/'CheckManifest350.log').write_text(stdout+('\n--- stderr ---\n'+stderr if stderr else ''),'utf8')
    if not run.returncode:(root/'Tests/CheckManifest350.txt').write_text(stdout,'utf8')
    print('RUN_EXIT='+str(run.returncode))
    sys.exit(run.returncode)
