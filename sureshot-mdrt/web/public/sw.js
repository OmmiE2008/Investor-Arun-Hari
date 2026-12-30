/* Sureshot service worker: offline page, faster repeat visits, and phone alerts. Never stores anything from /api. */
const CACHE = "sureshot-v1";
const KEEP = ["/offline.html", "/icon.svg", "/icon-192.png"];

self.addEventListener("install", (e) => {
  e.waitUntil(caches.open(CACHE).then((c) => c.addAll(KEEP)).then(() => self.skipWaiting()));
});
self.addEventListener("activate", (e) => {
  e.waitUntil(caches.keys().then((all) => Promise.all(all.filter((k) => k !== CACHE).map((k) => caches.delete(k)))).then(() => self.clients.claim()));
});

self.addEventListener("fetch", (e) => {
  const url = new URL(e.request.url);
  if (e.request.method !== "GET" || url.origin !== self.location.origin || url.pathname.startsWith("/api/")) return;
  if (e.request.mode === "navigate") {
    e.respondWith(fetch(e.request).catch(() => caches.match("/offline.html")));
  } else if (url.pathname.startsWith("/_next/static/") || KEEP.includes(url.pathname)) {
    // These files carry their version in the name, so a stored copy is always the right one.
    e.respondWith(caches.match(e.request).then((hit) => hit || fetch(e.request).then((res) => {
      if (res.ok) { const copy = res.clone(); caches.open(CACHE).then((c) => c.put(e.request, copy)); }
      return res;
    })));
  }
});

self.addEventListener("push", (e) => {
  let m = {};
  try { m = e.data ? e.data.json() : {}; } catch { /* unreadable message: still show something */ }
  e.waitUntil(self.registration.showNotification(m.title || "Sureshot MDRT", {
    body: m.body || "", icon: "/icon-192.png", badge: "/badge-96.png", vibrate: [120, 60, 120], data: { link: m.link || "/home" },
  }));
});

self.addEventListener("notificationclick", (e) => {
  e.notification.close();
  const target = new URL((e.notification.data && e.notification.data.link) || "/home", self.location.origin);
  const url = target.origin === self.location.origin ? target.href : self.location.origin + "/home";
  e.waitUntil(self.clients.matchAll({ type: "window", includeUncontrolled: true }).then(async (open) => {
    for (const c of open) {
      if (!("focus" in c)) continue;
      await c.focus();
      try { return await c.navigate(url); } catch { break; }
    }
    return self.clients.openWindow(url);
  }));
});
