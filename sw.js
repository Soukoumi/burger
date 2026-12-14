// Burger : la page est toujours prise sur internet quand c'est possible, sinon la dernière version gardée
const C="burger-v1";
self.addEventListener("install",e=>{self.skipWaiting();e.waitUntil(caches.open(C).then(c=>c.addAll(["./","index.html","icon-192.png","icon-512.png","manifest.json"])))});
self.addEventListener("activate",e=>e.waitUntil(self.clients.claim()));
// notification touchée : Burger s'ouvre (ou revient devant) sur la bonne discussion
self.addEventListener("notificationclick",e=>{e.notification.close();const h=/^#\//.test(e.notification.data||"")?e.notification.data:"";
  e.waitUntil(self.clients.matchAll({type:"window",includeUncontrolled:true}).then(L=>{if(!L[0])return self.clients.openWindow("./"+h);L[0].postMessage({go:h});return L[0].focus()}))});
self.addEventListener("fetch",e=>{const u=new URL(e.request.url);if(e.request.method!=="GET"||u.origin!==location.origin)return;
  e.respondWith(fetch(e.request).then(r=>{const k=r.clone();caches.open(C).then(c=>c.put(e.request,k));return r}).catch(()=>caches.match(e.request).then(r=>r||caches.match("index.html"))))});
