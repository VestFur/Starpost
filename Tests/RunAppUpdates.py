"""Offline signed-update verification: temp RSA key and loopback server only."""
import os,sys,subprocess,tempfile,shutil
from pathlib import Path
root=Path(__file__).resolve().parents[1]
sys.path.insert(0,str(root))
import Build

FIXTURE_PS = r'''
$ErrorActionPreference = 'Stop'
$path = $env:STARPOST_FIXTURE_PATH
$cert = New-SelfSignedCertificate -Type CodeSigningCert -Subject 'CN=Starpost Offline Fixture Untrusted Root Test' -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddHours(1)
try {
    $sig = Set-AuthenticodeSignature -FilePath $path -Certificate $cert -HashAlgorithm SHA256
    if ($null -eq $sig.SignerCertificate) { throw ('sign failed: ' + $sig.Status + ' ' + $sig.StatusMessage) }
    $sha = [Security.Cryptography.SHA256]::Create()
    $hash = ([BitConverter]::ToString($sha.ComputeHash($cert.RawData))).Replace('-', '').ToLowerInvariant()
    Write-Output ('SIGNER=' + $hash)
} finally {
    Remove-Item -LiteralPath ('Cert:\CurrentUser\My\' + $cert.Thumbprint) -Force -ErrorAction SilentlyContinue
}
'''

def make_untrusted_fixture(source, out):
    signed = out / 'UntrustedRootFixture.exe'
    shutil.copyfile(source, signed)
    powershell = Path(os.environ.get('WINDIR', r'C:\Windows')) / 'System32' / 'WindowsPowerShell' / 'v1.0' / 'powershell.exe'
    env = os.environ.copy()
    env['STARPOST_FIXTURE_PATH'] = str(signed)
    ps = subprocess.run([str(powershell), '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-Command', FIXTURE_PS],
                        cwd=out, env=env, timeout=90, capture_output=True)
    text = (ps.stdout + ps.stderr).decode('utf-8', 'replace')
    signer = None
    for line in text.splitlines():
        line = line.strip()
        if line.startswith('SIGNER='): signer = line.split('=', 1)[1].strip().lower()
    if ps.returncode != 0 or not signer or len(signer) != 64:
        raise RuntimeError('creating untrusted-root Authenticode fixture failed: rc=%s out=%s' % (ps.returncode, text))
    # The temporary certificate must be gone so WinVerifyTrust reports CERT_E_UNTRUSTEDROOT.
    cleanup = ("$c = Get-ChildItem Cert:\\CurrentUser\\My | Where-Object { $_.Subject -like '*Starpost Offline Fixture Untrusted Root Test*' }; "
               "if ($c) { $c | Remove-Item -Force }; Write-Output ('LEFTOVER=' + @($c).Count)")
    chk = subprocess.run([str(powershell), '-NoProfile', '-NonInteractive', '-ExecutionPolicy', 'Bypass', '-Command', cleanup],
                         cwd=out, env=env, timeout=30, capture_output=True)
    chk_text = (chk.stdout + chk.stderr).decode('utf-8', 'replace')
    if 'LEFTOVER=0' not in chk_text:
        raise RuntimeError('temporary fixture certificate was left in CurrentUser\\My: ' + chk_text)
    return signed, signer

with tempfile.TemporaryDirectory(prefix='SPUpd-') as d:
    out=Path(d)
    exe=out/'CheckAppUpdates.exe'
    Build.run([Build.CSC,'/nologo','/langversion:5','/codepage:65001','/platform:x64','/utf8output',
              '/lib:'+str(Build.CSC.parent/'WPF'),*['/r:'+k+'.dll' for k in Build.DLL],
              '/target:exe','/main:Starpost.CheckAppUpdates','/out:'+str(exe),
              str(root/'Engine/AppUpdates.cs'),str(root/'Tests/CheckAppUpdates.cs')],out)
    fixture, signer = make_untrusted_fixture(exe, out)
    env=os.environ.copy()
    env['STARPOST_UPDATE_TEST_UNTRUSTED_FILE']=str(fixture)
    env['STARPOST_UPDATE_TEST_UNTRUSTED_SIGNER']=signer
    run=subprocess.run([str(exe)],cwd=out,env=env,timeout=120,capture_output=True)
    text=(run.stdout+run.stderr).decode('utf8','replace')
    print(text)
    if not run.returncode:(root/'Tests/CheckAppUpdates.txt').write_text(run.stdout.decode('utf8','replace'),'utf8')
    sys.exit(run.returncode)
