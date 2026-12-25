/** Keeps the app on this device so that it opens without a connection, shows the push messages Hasana sends and opens what they are about. */

const MANIFEST = "service-worker-assets.js";

self.importScripts(MANIFEST);

/** How long an open page has to say it goes to the address itself. */
const ANSWER_MS = 500;

/** How long opening a page waits for the version Hasana has now. */
const WAIT_MS = 3000;

const { version: VERSION, assets: ASSETS } = self.assetsManifest;
const VERSION_CACHE = "hasana-app-";
const STATE_CACHE = "hasana-state";
const NEWEST = "newest";
const PAGE = "./";
const PAGE_HEADER = "X-Hasana-Page";
const LEFT_OUT = /^service-worker|^index\.html$|\.(br|gz|map)$/;

/** The address of every file of this version. */
const addresses = new Set(ASSETS.map(({ url }) => new URL(url, self.location.href).href));

self.addEventListener("install", event => event.waitUntil(install()));

self.addEventListener("activate", event => event.waitUntil(activate()));

self.addEventListener("fetch", event => {
    const { request } = event;
    if (request.method !== "GET" || new URL(request.url).origin !== self.location.origin)
        return;

    if (request.mode === "navigate")
        event.respondWith(openPage(event));
    else if (isAsset(request.url))
        event.respondWith(readAsset(event));
});

self.addEventListener("message", event => {
    if (event.data?.ask === "take over")
        event.waitUntil(self.skipWaiting());

    if (event.data?.ask === "version")
        event.waitUntil(tellVersion(event));
});

self.addEventListener("push", event => {
    const message = event.data?.json();
    if (!message)
        return;

    event.waitUntil(self.registration.showNotification(message.title, {
        body: message.body,
        lang: message.lang,
        dir: message.dir,
        tag: message.tag,
        icon: "icon-192.png",
        data: { url: message.url },
    }));
});

self.addEventListener("notificationclick", event => {
    event.notification.close();
    event.waitUntil(open(new URL(event.notification.data.url, self.registration.scope).href));
});

/** Goes to the address in the Hasana page used last, else in a new one; a tap allows one focus or one new page, not both. */
async function open(url) {
    const [page] = await self.clients.matchAll({ type: "window", includeUncontrolled: true });
    if (!page)
        return self.clients.openWindow(url);

    const controlled = await self.clients.matchAll({ type: "window" });
    const canNavigate = controlled.some(client => client.id === page.id);
    const taken = await isTaken(page, url);
    if (!taken && !canNavigate)
        return self.clients.openWindow(url);

    await page.focus().catch(() => null);
    if (!taken)
        await page.navigate(url);
}

/** Whether the page answers that it goes to the address without loading anew. */
function isTaken(page, url) {
    return new Promise(resolve => {
        const { port1, port2 } = new MessageChannel();
        port1.onmessage = () => resolve(true);
        setTimeout(() => resolve(false), ANSWER_MS);
        page.postMessage({ open: url }, [port2]);
    });
}

/** Keeps every file of this version and the page they belong to, then takes over from the version before. */
async function install() {
    const cache = await caches.open(VERSION_CACHE + VERSION);
    const files = ASSETS.filter(({ url }) => !LEFT_OUT.test(url));
    await cache.addAll(files.map(({ url, hash }) => new Request(url, { integrity: hash, cache: "no-cache" })));
    const page = await fetch(PAGE, { cache: "no-cache", headers: { Accept: "text/html" } });
    if (isAppPage(page))
        await cache.put(PAGE, page);

    await writeState(NEWEST, VERSION);
    await self.skipWaiting();
}

async function activate() {
    await self.clients.claim();
    await dropUnused();
    for (const client of await self.clients.matchAll({ type: "window" }))
        client.postMessage({ newest: VERSION });
}

/** The page at an address: as Hasana sends it while it does so in time and this device has that version, else as this device keeps it. */
async function openPage(event) {
    const answer = fetch(event.request).then(response => ({ response }), () => ({}));
    const isCurrent = answer.then(({ response }) => response ? isNewestHere() : false);
    const late = new Promise(resolve => setTimeout(resolve, WAIT_MS, null));
    const { response } = await Promise.race([answer, late]) ?? {};
    if (response && !isAppPage(response))
        return response;

    const hasNewest = await Promise.race([isCurrent, late]);
    const version = await readState(NEWEST);
    const cache = version && await caches.open(VERSION_CACHE + version);
    const kept = await cache?.match(PAGE);
    if (!cache || (!kept && !response))
        return response ?? (await answer).response ?? Response.error();

    if (event.resultingClientId)
        await writeState(event.resultingClientId, version);

    event.waitUntil(dropUnused());
    if (!response || (kept && !hasNewest)) {
        answer.then(({ response: unread }) => unread?.body?.cancel());
        return kept;
    }

    if (!hasNewest)
        return response;

    event.waitUntil(cache.put(PAGE, response.clone()));
    return response;
}

/** Whether this device has all of the version Hasana has now. It does not ask the browser to update, which can hold the page up while a version takes over. */
async function isNewestHere() {
    try {
        const manifest = await (await fetch(MANIFEST, { cache: "no-cache" })).text();
        const [, version] = /"version":\s*("[^"]*")/.exec(manifest);
        return JSON.parse(version) === await readState(NEWEST);
    } catch {
        return false;
    }
}

/** A file of the app, in the version that the page asking for it opened with. */
async function readAsset(event) {
    const version = await readState(event.clientId) ?? await readState(NEWEST);
    const cache = version && await caches.open(VERSION_CACHE + version);
    return await cache?.match(event.request.url, { ignoreSearch: true }) ?? await fetch(event.request);
}

/** Tells a page which version it opened with and which one opens next. */
async function tellVersion(event) {
    const newest = await readState(NEWEST);
    const own = await readState(event.source.id) ?? newest;
    await writeState(event.source.id, own);
    event.ports[0].postMessage({ own, newest });
}

/** Removes the versions that no open page uses, except the newest. It never asks for a page by its id: a page still opening answers once it is open, which waits for this. */
async function dropUnused() {
    const open = new Set((await self.clients.matchAll({ type: "window", includeUncontrolled: true })).map(client => client.id));
    const state = await caches.open(STATE_CACHE);
    const used = new Set([VERSION, await readState(NEWEST)]);
    for (const { url } of await state.keys()) {
        const id = new URL(url).searchParams.get("of");
        if (id !== NEWEST && !open.has(id) && await isOld(id))
            await state.delete(url);
        else
            used.add(await readState(id));
    }

    for (const name of await caches.keys()) {
        if (name.startsWith(VERSION_CACHE) && !used.has(name.slice(VERSION_CACHE.length)))
            await caches.delete(name);
    }
}

/** Whether a page noted long enough ago that it would be open by now. */
async function isOld(id) {
    const noted = await (await caches.open(STATE_CACHE)).match(stateUrl(id));
    return !noted || Date.now() - Number(noted.headers.get("X-At")) > 60000;
}

async function readState(id) {
    if (!id)
        return null;

    const kept = await (await caches.open(STATE_CACHE)).match(stateUrl(id));
    return await kept?.text() ?? null;
}

async function writeState(id, value) {
    const state = await caches.open(STATE_CACHE);
    await state.put(stateUrl(id), new Response(value, { headers: { "X-At": String(Date.now()) } }));
}

function stateUrl(id) {
    return new URL(`state?of=${encodeURIComponent(id)}`, self.location.href).href;
}

function isAppPage(response) {
    return response.ok && response.headers.has(PAGE_HEADER);
}

/** Whether an address is a file of the app, in this version or, by its folder, in one before it. */
function isAsset(url) {
    const { pathname, origin } = new URL(url);
    return addresses.has(origin + pathname) || /^\/(_framework|_content|css|js)\//.test(pathname);
}
