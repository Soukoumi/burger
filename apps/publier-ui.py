# À lancer à la racine du dépôt après chaque changement de index.html (en ayant augmenté VERSION dedans) :
# met à jour version.json, que les applis PC et Android lisent à l'ouverture pour se mettre à jour toutes seules.
# « windows » et « android » ne changent que si les applis elles-mêmes (exe / apk) changent.
import hashlib, json, os, re, shutil, subprocess
# d'abord la version anglaise (apps/en.json) : les textes nouveaux non traduits sont affichés
subprocess.check_call([shutil.which("node") or os.path.expanduser("~/dev/node/node.exe"), "--expose-internals", "apps/langue.cjs", "--ecrire"])
b = open("index.html", "rb").read()
assert b"\r" not in b, "index.html doit garder des fins de ligne LF (sinon l'empreinte ne correspond pas au fichier en ligne)"
v = json.load(open("version.json"))
v["ui"] = re.search(rb'const VERSION="([\d.]+)"', b).group(1).decode()
assert ("BV=\"%s\"" % v["ui"]).encode() in b, "BV (début du script) doit être égal à VERSION"
v["sha"] = hashlib.sha256(b).hexdigest()
open("version.json", "w", newline="\n").write(json.dumps(v) + "\n")
print(v)
