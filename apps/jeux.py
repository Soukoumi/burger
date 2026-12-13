# Fabrique jeux.txt : le catalogue proposé quand on cherche un jeu (bibliothèque, clips).
# Steam : les jeux connus (200 avis ou plus), avec nom officiel et jaquette (API publique de Steam). Epic : jeux absents de Steam (Wikidata).
# Les jeux pour adultes sont retirés. Une ligne par jeu : nom<TAB>image. Usage : python apps/jeux.py <dossier de travail> [milliers de jeux lus par tri]
import json,os,re,sys,time,urllib.parse,urllib.request
W=sys.argv[1];N=int(sys.argv[2]) if len(sys.argv)>2 else 12;MIN=200;os.makedirs(W,exist_ok=True)
def get(u,h={}):
    for i in range(2):
        try:return json.loads(urllib.request.urlopen(urllib.request.Request(u,headers={"User-Agent":"GameCatalogBuilder/1.0",**h}),timeout=60).read())
        except Exception as e:err=e;time.sleep(5)
    raise err
DATA={"include_assets":True,"include_tag_count":8,"include_reviews":True};items={}
for sort in(10,11,12):
    for st in range(0,N*1000,500):
        f=f"{W}/q{sort}-{st}.json"
        if not os.path.exists(f):
            q={"query":{"start":st,"count":500,"sort":sort,"filters":{"type_filters":{"include_games":True}}},"context":{"language":"english","country_code":"US"},"data_request":DATA}
            try:r=get("https://api.steampowered.com/IStoreQueryService/Query/v1/?input_json="+urllib.parse.quote(json.dumps(q)))["response"].get("store_items",[])
            except Exception:break # Steam ne va pas plus loin dans cette liste
            json.dump(r,open(f,"w"));time.sleep(.6)
        L=json.load(open(f))
        if not L:break
        for x in L:
            if x.get("appid"):items[x["appid"]]=x
    print("tri",sort,len(items),flush=True)
nb=lambda x:((x.get("reviews") or {}).get("summary_filtered") or {}).get("review_count",0)
L=sorted((x for x in items.values() if nb(x)>=MIN),key=lambda x:-nb(x));out=[];seen=set();cut=0
RET={'Muv-Luv Girls Garden', 'My Cat Girl Lover', '食用系少女 Food Girls', 'Ikemen Big Bang: A Dating Game About Potentially Hot Guys', 'MY DESTINY GIRLS', 'Money for Girls: Amortized', 'SAEKO: Giantess Dating Sim', 'Monster Girls and the Mysterious Adventure 2', 'Bullet Girls Phantasia'} # retirés à la main
BAD=re.compile(r"hentai|\bsex|porn|nud(e|ity)|nsfw|ecchi|boob|strip ?(poker|club)|futa|waifu|erotic|milf|succub|\blewd|\+18|18\+|uncensored|harem|bdsm|fetish",re.I)
NOT=re.compile(r"\b(demo|playtest|soundtrack|dedicated server|beta test|public test|test server|sdk|editor|benchmark|wallpaper)\b",re.I)
key=lambda n:re.sub(r"[^a-z0-9]","",n.lower())
clean=lambda n:re.sub(r"\s+"," ",re.sub(r"[™®©]","",n)).strip()
for it in L:
    a=it["appid"];n=clean(it.get("name") or "");c=(it.get("assets") or {}).get("library_capsule")
    if it.get("type")!=0 or not n or len(n)>60 or NOT.search(n) or not c:continue
    d=set(it.get("content_descriptorids") or []);t=[x["tagid"] for x in it.get("tags",[])]
    if d&{3,4} or BAD.search(n) or set(t)&{9130,24904} or a==814540 or set(t[:5])&{12095,6650} and nb(it)<15000:cut+=1;continue
    if n in RET:continue
    k=key(n) or n
    if k in seen:continue
    seen.add(k);out.append((n,str(a) if c=="library_600x900.jpg" else f"{a}/{c}"))
print("steam",len(out),"adultes retirés",cut,flush=True)
Q='SELECT DISTINCT ?l WHERE{?g wdt:P6278 ?e;wdt:P31 wd:Q7889;rdfs:label ?l.FILTER(lang(?l)="en")FILTER NOT EXISTS{?g wdt:P1733 ?s}}'
try:
    r=get("https://query.wikidata.org/sparql?format=json&query="+urllib.parse.quote(Q));m=0
    for b in r["results"]["bindings"]:
        n=clean(b["l"]["value"]);k=key(n)
        if k and k not in seen and len(n)<=60 and not BAD.search(n) and not NOT.search(n):seen.add(k);out.append((n,"e"));m+=1
    print("epic",m)
except Exception as e:print("epic : pas de réponse",e)
open("jeux.txt","w",encoding="utf-8",newline="").write("\n".join(f"{n}\t{c}" for n,c in out));print("total",len(out),os.path.getsize("jeux.txt")//1024,"Ko")
