from pathlib import Path
import argparse, os, re, subprocess, sys, tempfile

ROOT = Path(__file__).resolve().parent
csc = Path(os.environ["WINDIR"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
DEFAULT_PRODUCT_CODE = "{3DFA0C39-3D65-4C31-B9B8-318702A2FC57}"
DEFAULT_VERSION = "3.6.1"
DEFAULT_STATE_KEY = r"Software\Starpost\Local340"

parser = argparse.ArgumentParser(description="Build the Starpost setup wizard with an embedded MSI.")
parser.add_argument("msi")
parser.add_argument("out")
parser.add_argument("--product-code", default=DEFAULT_PRODUCT_CODE)
parser.add_argument("--version", default=DEFAULT_VERSION)
parser.add_argument("--state-key", default=DEFAULT_STATE_KEY)
args = parser.parse_args()

msi = Path(args.msi).resolve()
out = Path(args.out).resolve()
product_code = args.product_code
version = args.version
state_key = args.state_key.strip().strip("\\")
if not re.match(r"^\{[0-9A-Fa-f]{8}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{4}-[0-9A-Fa-f]{12}\}$", product_code):
    raise SystemExit("product-code must be a braced GUID")
if not re.match(r"^\d+(\.\d+){1,3}$", version):
    raise SystemExit("version must be numeric, for example 3.6.1")
if not re.match(r"^Software\\[A-Za-z0-9_. -]+(\\[A-Za-z0-9_. -]+)*$", state_key):
    raise SystemExit("state-key must be a Software subkey such as Software\\Starpost\\Local340")
if not msi.is_file():
    raise SystemExit("msi not found: %s" % msi)
out.parent.mkdir(parents=True, exist_ok=True)

def cs_literal(value):
    return '"' + value.replace("\\", "\\\\").replace('"', '\\"') + '"'

refs = "PresentationCore PresentationFramework WindowsBase System.Xaml System.Windows.Forms System.Drawing".split()
version4 = version + ".0" * (3 - version.count("."))
build_info = (
    "[assembly:System.Reflection.AssemblyVersion(" + cs_literal(version4) + ")]\n"
    "[assembly:System.Reflection.AssemblyFileVersion(" + cs_literal(version4) + ")]\n"
    "[assembly:System.Reflection.AssemblyProduct(\"Starpost Setup\")]\n"
    "namespace StarpostSetup {\n"
    "    internal static class BuildInfo {\n"
    "        internal const string ProductCode = " + cs_literal(product_code) + ";\n"
    "        internal const string Version = " + cs_literal(version) + ";\n"
    "        internal const string StateKey = " + cs_literal(state_key) + ";\n"
    "    }\n"
    "}\n"
)

with tempfile.TemporaryDirectory(prefix="starpost-wizard-") as td:
    info = Path(td) / "BuildInfo.cs"
    info.write_text(build_info, encoding="utf-8")
    cmd = [str(csc), "/nologo", "/langversion:5", "/codepage:65001", "/platform:x64",
           "/target:winexe", "/utf8output", "/optimize+", "/lib:" + str(csc.parent / "WPF"),
           "/out:" + str(out)]
    cmd += ["/r:" + x + ".dll" for x in refs]
    cmd += ["/resource:" + str(msi) + ",StarpostInstaller.msi"]
    icon = ROOT / "Wizard" / "Starpost.ico"
    cmd += ["/win32icon:" + str(icon), "/resource:" + str(icon) + ",Starpost.ico"]
    cmd += [str(ROOT / "Wizard" / "StarpostSetup.cs"), str(info)]
    subprocess.run(cmd, check=True)

print(out)
print("embedded ProductCode:", product_code)
print("version:", version)
print("state-key:", state_key)
