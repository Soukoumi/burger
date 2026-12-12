# Fabrique apps/store/sortie/Burger.msix (à envoyer au Microsoft Store). À lancer à la racine, après apps/windows/build.cmd.
# identite.json : valeurs de Partner Center → Gestion des produits → Identité du produit, recopiées à l'identique.
import json, os, re, shutil, subprocess, sys
from xml.sax.saxutils import escape
from PIL import Image
ici = os.path.dirname(os.path.abspath(__file__)); rac = os.path.join(ici, "..", ".."); out = os.path.join(ici, "sortie"); d = os.path.join(out, "Burger")
idt = json.load(open(os.path.join(ici, "identite.json"), encoding="utf-8"))
v = re.search(r'Version = "([\d.]+)"', open(os.path.join(rac, "apps/windows/Burger.cs"), encoding="utf-8").read()).group(1)
shutil.rmtree(out, ignore_errors=True); os.makedirs(os.path.join(d, "Images"))
shutil.copy(os.path.join(rac, "apps/windows/Burger.exe"), d)
ic = Image.open(os.path.join(rac, "icon-512.png")).convert("RGBA")
for n, t in (("StoreLogo", 50), ("Carre44", 44), ("Carre150", 150)): ic.resize((t, t), Image.LANCZOS).save(os.path.join(d, "Images", n + ".png"))
m = open(os.path.join(ici, "AppxManifest.xml"), encoding="utf-8").read()
for k, x in {**idt, "Version": v + ".0"}.items(): m = m.replace("{" + k + "}", escape(x, {'"': "&quot;"}))
open(os.path.join(d, "AppxManifest.xml"), "w", encoding="utf-8", newline="\n").write(m)
exe = os.path.join(out, "Paquet.exe")
subprocess.check_call([os.path.expandvars(r"%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"), "/nologo", "/platform:x64", "/codepage:65001", "/out:" + exe, os.path.join(ici, "Paquet.cs")])
sys.exit(subprocess.call([exe, d, os.path.join(out, "Burger.msix")]))
