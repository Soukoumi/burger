// Repère les textes de index.html (chaînes du script et morceaux de HTML dedans).
const fs=require("fs"),path=require("path"),acorn=require("internal/deps/acorn/acorn/dist/acorn"),walk=require("internal/deps/acorn/acorn-walk/dist/walk");
const rac=path.join(__dirname,"..");
// morceaux traduisibles d'une chaîne : textes hors balises, et attributs lisibles
function bouts(raw,base,out,etat){ // etat.b : on est à l'intérieur d'une balise (suite du morceau précédent du gabarit)
  let i=0;const n=raw.length,pousse=(a,b)=>{while(a<b&&/\s/.test(raw[a]))a++;while(b>a&&/\s/.test(raw[b-1]))b--;if(b>a)out.push([base+a,base+b,raw.slice(a,b)])};
  while(i<n){
    if(etat.b){ // dans une balise : on ne garde que title, placeholder, aria-label, alt
      if(etat.q){const j=raw.indexOf(etat.q,i),f=j<0?n:j;if(etat.l)pousse(i,f);if(j<0)return;i=j+1;etat.q="";etat.l=false;continue}
      const m=/>|"|'/g;m.lastIndex=i;const k=m.exec(raw);if(!k)return;if(k[0]===">"){etat.b=false;i=k.index+1;continue}
      etat.l=/(?:^|\s)(title|placeholder|aria-label|alt|data-ph)=\\?$/.test(raw.slice(0,k.index));etat.q=k[0];i=k.index+1;continue}
    const j=raw.slice(i).search(/<[a-zA-Z\/!]/);if(j<0){pousse(i,n);return}
    pousse(i,i+j);i+=j+1;etat.b=true;etat.q="";etat.l=false}
}
function textes(src){const ast=acorn.parse(src,{ecmaVersion:"latest"}),out=[];
  walk.full(ast,n=>{
    if(n.type==="Literal"&&typeof n.value==="string")bouts(src.slice(n.start+1,n.end-1),n.start+1,out,{b:false});
    else if(n.type==="TemplateLiteral"){const e={b:false,q:"",l:false};for(const q of n.quasis)bouts(src.slice(q.start,q.end),q.start,out,e)}});
  return out.sort((a,b)=>a[0]-b[0])}
module.exports={textes,rac};

// node --expose-internals apps/langue.cjs --ecrire [page.html]  → met la liste anglaise dans la page (dictionnaire : en.json, emojis : emoji-en.txt)
function ecrire(f){let h=fs.readFileSync(f,"utf8");const D=JSON.parse(fs.readFileSync(path.join(__dirname,"en.json"),"utf8")),E=fs.readFileSync(path.join(__dirname,"emoji-en.txt"),"utf8").trim();
  const a=h.lastIndexOf("<script>\n\"use strict\"")+8,src=h.slice(a,h.lastIndexOf("</script>"));if(a<8)throw Error("script introuvable");
  // mots qui servent aussi au programme : traduits seulement où ils s'affichent
  const sauf=(t,av,ap)=>/(\bI\("|data-c="\$\{|\bk:"|\bid:")$/.test(av);
  const T=[],W=[],wi=new Map(),reste=new Map();let p=0,out="";
  for(let[i,j,t]of textes(src)){const av=src.slice(Math.max(0,i-30),i),ap=src.slice(j,j+20);let en=Object.hasOwn(D,t)?D[t]:null;
    if(t==="?"&&av.endsWith('" '))en="?";
    if(en===null){if(/[À-ÿœ]|\b(le|la|les|des|une?|ton|ta|tes|pour|avec|dans|pas|est|sont|du|et)\b/i.test(t)&&!/[{}=#;]/.test(t))reste.set(t,(av+"【"+t+"】"+ap).replace(/\n/g,"⏎"));continue}
    if(sauf(t,av,ap))continue;
    if(/^[”?]/.test(en)&&src[i-1]===" ")i--;if(/“$/.test(en)&&src[j]===" ")j++;
    if(i<p)throw Error("chevauchement "+t);if(!wi.has(en)){wi.set(en,W.length);W.push(en)}
    T.push([i-p,j-i,wi.get(en)]);out+=src.slice(p,i)+en;p=j}
  out+=src.slice(p);
  // le programme anglais doit avoir exactement la même structure que le français
  const forme=s=>{const r=[];walk.full(acorn.parse(s,{ecmaVersion:"latest"}),n=>{r.push(n.type)});return r.join()};if(forme(src)!==forme(out))throw Error("la traduction change le programme");
  const bloc='<!--en--><script type="application/json" id="en">'+JSON.stringify({n:src.length,t:T,w:W,e:E}).replace(/<\//g,"<\\/")+"</script><!--/en-->";
  const x=h.indexOf("<!--en-->"),y=h.indexOf("<!--/en-->")+10;if(x<0||y>a)throw Error("repères <!--en--> absents");h=h.slice(0,x)+bloc+h.slice(y);fs.writeFileSync(f,h);
  console.log("anglais : "+T.length+" textes remplacés, "+(bloc.length/1e3|0)+" Ko");return{reste,out}}
if(require.main===module&&process.argv[2]==="--ecrire"){const{reste,out}=ecrire(process.argv[3]||path.join(rac,"index.html"));if(reste.size)console.log("À vérifier :\n"+[...reste.values()].join("\n"));if(process.argv[4])fs.writeFileSync(process.argv[4],out)}
