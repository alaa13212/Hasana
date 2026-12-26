/** Keeps the app on this device so that it opens without a connection, shows the push messages Hasana sends and opens what they are about. */

const MANIFEST = "service-worker-assets.js";

self.importScripts(MANIFEST);

/** How long an open page has to say it goes to the address itself. */
const ANSWER_MS = 500;

/** How long opening a page waits for the version Hasana has now. */
const WAIT_MS = 3000;

/** How long the whole opening may take before the first of Hasana's answer and the page kept here is shown. */
const OPEN_MS = 5000;

/** How long looking up a file on this device may take before Hasana is asked for it too. */
const READ_MS = 2000;

/** How long a version that takes over may hold up the pages. */
const ACTIVATE_MS = 2000;

const { version: VERSION, assets: ASSETS } = self.assetsManifest;
const VERSION_CACHE = "hasana-app-";
const STATE_CACHE = "hasana-state";
const NEWEST = "newest";

/** The version that this device could not keep. */
const FAILED = "failed";
const PAGE = "./";
const PAGE_HEADER = "X-Hasana-Page";
const LEFT_OUT = /^service-worker|^index\.html$|\.(br|gz|map)$/;

/** What Hasana's server answers itself, with no page of the app. */
const SERVER_ADDRESSES = /^\/((api|raw-crawl|mcp|live|github|\.well-known)(\/|$)|oauth\/(token|register)$)/;

/** The answers of what stands before Hasana while Hasana is away. */
const AWAY = new Set([502, 503, 504]);

/** The version of each page that this device had no room to note. */
const unwritten = new Map();

/** The address of every file of this version. */
const addresses = new Set(ASSETS.map(({ url }) => new URL(url, self.location.href).href));

self.addEventListener("install", event => event.waitUntil(install()));

self.addEventListener("activate", event => event.waitUntil(within(ACTIVATE_MS, activate())));

self.addEventListener("fetch", event => {
    const { request } = event;
    if (request.method !== "GET" || new URL(request.url).origin !== self.location.origin)
        return;

    if (request.mode === "navigate" && !isServerAddress(request.url) && !isAsset(request.url))
        event.respondWith(openPage(event));
    else if (request.mode !== "navigate" && isAsset(request.url))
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

/** Keeps this version, then takes over from the version before; one that cannot be kept is noted as failed. */
async function install() {
    try {
        await keepVersion();
        await writeState(NEWEST, VERSION);
    } catch (error) {
        if (await readState(NEWEST) !== VERSION) {
            await caches.delete(VERSION_CACHE + VERSION);
            await writeState(FAILED, VERSION);
        }

        throw error;
    }

    await self.skipWaiting();
}

/** Keeps every file of this version and the page they belong to; those unchanged since the newest version kept here are not asked for again. */
async function keepVersion() {
    const cache = await caches.open(VERSION_CACHE + VERSION);
    const newest = await openVersion(await readState(NEWEST));
    const changed = [];
    for (const file of ASSETS.filter(({ url }) => !LEFT_OUT.test(url))) {
        if (!await copyUnchanged(file, newest, cache).catch(() => false))
            changed.push(file);
    }

    await cache.addAll(changed.map(({ url, hash }) => new Request(url, { integrity: hash, cache: "no-cache" })));
    const page = await fetch(PAGE, { cache: "no-cache", headers: { Accept: "text/html" } });
    if (!isAppPage(page))
        throw new Error(`Hasana sent no page to keep, but ${page.status}.`);

    await cache.put(PAGE, page);
}

/** Copies a file from one version kept here to another, when it is there with the same content; whether it was. */
async function copyUnchanged({ url, hash }, from, to) {
    const kept = await from?.match(url);
    if (!kept || await hashOf(kept.clone()) !== hash)
        return false;

    await to.put(url, kept);
    return true;
}

/** The hash of a file's content, as the list of a version's files gives it. */
async function hashOf(file) {
    const digest = await crypto.subtle.digest("SHA-256", await file.arrayBuffer());
    return `sha256-${btoa(String.fromCharCode(...new Uint8Array(digest)))}`;
}

async function activate() {
    await self.clients.claim();
    await dropUnused();
    for (const client of await self.clients.matchAll({ type: "window" }))
        client.postMessage({ newest: VERSION });
}

/** The page at an address, as Hasana or this device has it; once choosing takes too long, whichever comes first. */
async function openPage(event) {
    const sent = fetch(event.request);
    const opening = { answer: sent.then(response => ({ response }), () => ({})), current: readCurrent(), isOver: false };
    const choice = choosePage(event, opening).catch(() => null);
    const page = await within(OPEN_MS, choice) ?? await firstOf(sent, choice);
    opening.isOver = true;
    opening.answer.then(({ response }) => response !== page && response?.body?.cancel());
    return page;
}

/** The page as Hasana sends it while it does so in time and this device has that version or could not keep it, else as this device keeps it; null for neither. */
async function choosePage(event, opening) {
    const late = new Promise(resolve => setTimeout(resolve, WAIT_MS, null));
    const { response } = await Promise.race([opening.answer, late]) ?? {};
    const isAnswered = response && !AWAY.has(response.status);
    if (isAnswered && !isAppPage(response))
        return response;

    const current = isAnswered ? await Promise.race([opening.current, late]) : null;
    if (current && current === await readState(FAILED)) {
        await noteVersion(event.resultingClientId, current);
        return response;
    }

    const newest = await readState(NEWEST);
    const cache = await openVersion(newest);
    const kept = await cache?.match(PAGE);
    if (!kept || opening.isOver)
        return null;

    await noteVersion(event.resultingClientId, newest);
    event.waitUntil(dropUnused());
    if (current === newest) {
        event.waitUntil(cache.put(PAGE, response.clone()));
        return response;
    }

    return kept;
}

/** The version Hasana has now; null when it does not say. */
async function readCurrent() {
    try {
        const manifest = await (await fetch(MANIFEST, { cache: "no-cache" })).text();
        const [, version] = /"version":\s*("[^"]*")/.exec(manifest);
        return JSON.parse(version);
    } catch {
        return null;
    }
}

/** A file of the app, in the version that the page asking for it opened with. */
async function readAsset(event) {
    const kept = findAsset(event).catch(() => null);
    return await within(READ_MS, kept) ?? await firstOf(fetch(event.request), kept);
}

/** What Hasana sends or this device keeps, whichever is there first; what became of the sending when neither has it. */
async function firstOf(sent, kept) {
    const isSent = sent.then(response => AWAY.has(response.status) ? Promise.reject(response) : response);
    const isKept = kept.then(response => response ?? Promise.reject(response));
    return await Promise.any([isSent, isKept]).catch(() => sent);
}

async function findAsset(event) {
    const cache = await openVersion(await readState(event.clientId) ?? await readState(NEWEST));
    return await cache?.match(event.request.url, { ignoreSearch: true });
}

/** The files this device keeps of a version; null for none. */
async function openVersion(version) {
    const name = VERSION_CACHE + version;
    return version && await caches.has(name) ? await caches.open(name) : null;
}

/** What the work gives; null when it fails or takes longer than the time. */
function within(ms, work) {
    return Promise.race([work.catch(() => null), new Promise(resolve => setTimeout(resolve, ms, null))]);
}

/** Tells a page which version it opened with and which one opens next. */
async function tellVersion(event) {
    const newest = await readState(NEWEST);
    const own = await readState(event.source.id) ?? newest;
    await noteVersion(event.source.id, own);
    event.ports[0].postMessage({ own, newest: own === await readState(FAILED) ? own : newest });
}

/** Removes the versions that no page uses, open or opening, except the newest. */
async function dropUnused() {
    const open = new Set((await self.clients.matchAll({ type: "window", includeUncontrolled: true })).map(client => client.id));
    const state = await caches.open(STATE_CACHE);
    const used = new Set([VERSION, await readState(NEWEST)]);
    for (const { url } of await state.keys()) {
        const id = new URL(url).searchParams.get("of");
        if (id !== NEWEST && id !== FAILED && !open.has(id) && await isOld(id))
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

    if (unwritten.has(id))
        return unwritten.get(id);

    const kept = await (await caches.open(STATE_CACHE)).match(stateUrl(id));
    return await kept?.text() ?? null;
}

async function writeState(id, value) {
    const state = await caches.open(STATE_CACHE);
    await state.put(stateUrl(id), new Response(value, { headers: { "X-At": String(Date.now()) } }));
}

/** Notes the version a page opened with. */
async function noteVersion(id, version) {
    if (!id || !version)
        return;

    try {
        await writeState(id, version);
    } catch {
        unwritten.set(id, version);
    }
}

function stateUrl(id) {
    return new URL(`state?of=${encodeURIComponent(id)}`, self.location.href).href;
}

function isAppPage(response) {
    return response.ok && response.headers.has(PAGE_HEADER);
}

function isServerAddress(url) {
    return SERVER_ADDRESSES.test(new URL(url).pathname);
}

/** Whether an address is a file of the app, in this version or, by its folder, in one before it. */
function isAsset(url) {
    const { pathname, origin } = new URL(url);
    return addresses.has(origin + pathname) || /^\/(_framework|_content|css|js)\//.test(pathname);
}
