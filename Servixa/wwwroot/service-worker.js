const CACHE_NAME = "servixa-v1";

self.addEventListener("install", event => {
    self.skipWaiting();
});

self.addEventListener("activate", event => {
    event.waitUntil(self.clients.claim());
});

self.addEventListener("fetch", event => {
    // Let the browser handle requests normally.
    // This keeps Servixa working normally while still
    // allowing the site to be installed as a PWA.
});