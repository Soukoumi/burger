// Relais des partages d'écran de Burger, à coller dans un Worker Cloudflare.
// Il garde la clé secrète, vérifie que la personne est connectée à Burger, et refuse dès que la limite du mois approche.
// À régler dans le Worker (Settings > Variables and Secrets), jamais dans ce fichier :
//   APP_SECRET : la clé « App Secret » de l'app Realtime            (type Secret)
//   STATS      : un jeton qui peut seulement lire « Account Analytics » (type Secret)
//   COMPTE     : l'identifiant du compte Cloudflare                  (type Text)
const APP = "fcc3f97cafceb7a6250ccc78805122e7", PROJET = "burger-e47f0", LIMITE = 900e9; // 900 Go sur les 1 000 gratuits
const SFU = "https://rtc.live.cloudflare.com/v1/apps/" + APP;
const CLES = "https://www.googleapis.com/service_accounts/v1/jwk/securetoken@system.gserviceaccount.com";
const H = { "access-control-allow-origin": "*", "access-control-allow-headers": "authorization,content-type", "access-control-allow-methods": "POST", "access-control-max-age": "86400" };
const rep = (s, o) => new Response(JSON.stringify(o), { status: s, headers: { ...H, "content-type": "application/json", "cache-control": "no-store" } });
class Non extends Error { constructor(code, m) { super(m); this.code = code; } }

const b64 = s => Uint8Array.from(atob(s.replace(/-/g, "+").replace(/_/g, "/")), c => c.charCodeAt(0));
const lire = s => JSON.parse(new TextDecoder().decode(b64(s)));
let cles = { l: [], t: 0 };
async function qui(req) { // renvoie l'identifiant Burger de la personne, ou refuse
  try {
    const [h, c, s] = (req.headers.get("authorization") || "").replace(/^Bearer /, "").split("."), e = lire(h), d = lire(c), t = Date.now() / 1000;
    if (e.alg !== "RS256" || d.aud !== PROJET || d.iss !== "https://securetoken.google.com/" + PROJET || !(d.exp > t) || !(d.iat < t + 60) || !d.sub || typeof d.sub !== "string") throw 0;
    let k = cles.l.find(x => x.kid === e.kid);
    if ((!k || Date.now() - cles.t > 36e5) && Date.now() - cles.t > 1e4) { cles = { l: (await (await fetch(CLES)).json()).keys, t: Date.now() }; k = cles.l.find(x => x.kid === e.kid); }
    const a = { name: "RSASSA-PKCS1-v1_5", hash: "SHA-256" }, key = await crypto.subtle.importKey("jwk", k, a, false, ["verify"]);
    if (!await crypto.subtle.verify(a.name, key, b64(s), new TextEncoder().encode(h + "." + c))) throw 0;
    return d.sub;
  } catch { throw new Non(401, "connexion"); }
}

// pas plus de 20 demandes par minute et par personne
const freq = new Map();
function doux(u) { const t = Date.now(), l = (freq.get(u) || []).filter(x => t - x < 6e4); if (l.length >= 20) throw new Non(503, "trop vite"); l.push(t); freq.set(u, l); if (freq.size > 5000) freq.clear(); }

// ce qui est déjà parti ce mois-ci, lu dans les statistiques de Cloudflare ; si on ne peut pas savoir, on refuse
let conso = { n: 0, t: 0, m: "" };
async function compte(env) {
  const d = new Date().toISOString(), m = d.slice(0, 7);
  if (conso.m !== m || Date.now() - conso.t > 12e4) {
    const query = `query($c:String!,$a:Date!,$b:Date!){viewer{accounts(filter:{accountTag:$c}){callsUsageAdaptiveGroups(limit:1000,filter:{date_geq:$a,date_leq:$b}){sum{egressBytes}}}}}`;
    const r = await fetch("https://api.cloudflare.com/client/v4/graphql", { method: "POST", headers: { authorization: "Bearer " + env.STATS, "content-type": "application/json" }, body: JSON.stringify({ query, variables: { c: env.COMPTE, a: m + "-01", b: d.slice(0, 10) } }) });
    const j = await r.json().catch(() => null), g = j?.data?.viewer?.accounts?.[0]?.callsUsageAdaptiveGroups;
    if (!Array.isArray(g)) { console.error("statistiques", r.status, JSON.stringify(j?.errors || "").slice(0, 300)); throw new Non(503, "statistiques"); }
    conso = { n: g.reduce((a, x) => a + (x.sum?.egressBytes || 0), 0), t: Date.now(), m };
  }
  if (conso.n >= LIMITE) throw new Non(429, "limite du mois");
  return conso.n;
}

async function sfu(env, methode, chemin, corps) {
  const r = await fetch(SFU + chemin, { method: methode, headers: { authorization: "Bearer " + env.APP_SECRET, "content-type": "application/json" }, body: corps ? JSON.stringify(corps) : undefined });
  const j = await r.json().catch(() => ({})), e = j.errorCode || j.tracks?.find(t => t.errorCode)?.errorCode;
  if (!r.ok || e) { console.error("relais", r.status, chemin.split("/").pop(), e || ""); throw new Non(502, "relais"); }
  return j;
}
// signature : seule la personne qui a ouvert une réception peut la terminer
async function signe(env, t) {
  const k = await crypto.subtle.importKey("raw", new TextEncoder().encode(env.APP_SECRET), { name: "HMAC", hash: "SHA-256" }, false, ["sign"]);
  return [...new Uint8Array(await crypto.subtle.sign("HMAC", k, new TextEncoder().encode("burger|" + t)))].map(x => x.toString(16).padStart(2, "0")).join("");
}
// page d'accueil : dit seulement si les réglages marchent, jamais leur valeur ; un vrai essai par minute au plus
let vu = { t: 0, r: null };
async function essai(env) {
  if (Date.now() - vu.t < 6e4) return vu.r;
  vu.t = Date.now(); vu.r = { relais: "burger", version: 2, cle: null, stats: null };
  const cle = await sfu(env, "POST", "/sessions/new").then(j => !!j.sessionId, () => false), stats = await compte(env).then(() => true, e => e.code === 429);
  return vu.r = { relais: "burger", version: 2, cle, stats };
}
const id = x => { if (typeof x !== "string" || !/^[\w-]{8,100}$/.test(x)) throw new Non(400, "demande"); return x; };
const sdp = x => { if (typeof x !== "string" || !x.startsWith("v=0") || x.length > 60000) throw new Non(400, "demande"); return x; };

export default {
  async fetch(req, env) {
    if (req.method === "OPTIONS") return new Response(null, { status: 204, headers: H });
    if (req.method !== "POST") return rep(200, await essai(env));
    try {
      const u = await qui(req), b = await req.json().catch(() => ({})), p = new URL(req.url).pathname; doux(u);
      if (p === "/ans") { // réponse de celui qui regarde
        if (b.k !== await signe(env, u + "|" + id(b.id))) throw new Non(403, "refus");
        await sfu(env, "PUT", `/sessions/${b.id}/renegotiate`, { sessionDescription: { type: "answer", sdp: sdp(b.sdp) } }); return rep(200, { ok: 1 });
      }
      const n = await compte(env);
      if (p === "/etat") return rep(200, { go: Math.round(n / 1e8) / 10, max: LIMITE / 1e9 });
      if (p === "/pub") { // celui qui partage : une seule vidéo
        if (typeof b.mid !== "string" || b.mid.length > 8) throw new Non(400, "demande"); sdp(b.sdp);
        const s = (await sfu(env, "POST", "/sessions/new")).sessionId, nom = crypto.randomUUID();
        const r = await sfu(env, "POST", `/sessions/${s}/tracks/new`, { sessionDescription: { type: "offer", sdp: b.sdp }, tracks: [{ location: "local", mid: b.mid, trackName: nom }] });
        return rep(200, { s, n: nom, sdp: r.sessionDescription.sdp });
      }
      if (p === "/sub") { // celui qui regarde
        id(b.s); id(b.n);
        const s = (await sfu(env, "POST", "/sessions/new")).sessionId;
        const r = await sfu(env, "POST", `/sessions/${s}/tracks/new`, { tracks: [{ location: "remote", sessionId: b.s, trackName: b.n }] });
        return rep(200, { id: s, k: await signe(env, u + "|" + s), sdp: r.sessionDescription.sdp });
      }
      return rep(404, { e: "inconnu" });
    } catch (e) { if (!(e instanceof Non)) console.error("erreur", e?.message); return rep(e instanceof Non ? e.code : 500, { e: e instanceof Non ? e.message : "erreur" }); }
  }
};
