import assert from "node:assert/strict";
import { createHash } from "node:crypto";
import { readFileSync } from "node:fs";
import { beforeEach, test } from "node:test";
import vm from "node:vm";

const ORIGIN = "https://hasana.example";
const SOURCE = readFileSync(new URL("../../wwwroot/service-worker.js", import.meta.url), "utf8");

let stores;
let network;
let clients;
let skips;
let isFull;
let held;

/** The browser's caches, which every version of the worker shares. */
const caches = {
    async open(name) {
        await held;
        if (!stores.has(name))
            stores.set(name, new Map());

        const store = stores.get(name);
        const key = request => new URL(typeof request === "string" ? request : request.url, ORIGIN).href.replace(/(?<!state)\?.*(?<!of=.*)$/, "");
        return {
            async addAll(requests) {
                for (const request of requests)
                    store.set(key(request), await network(new URL(request.url, ORIGIN).pathname));
            },
            async put(request, response) {
                if (isFull && !key(request).endsWith("of=failed"))
                    throw new Error("The device is full.");

                store.set(key(request), response);
            },
            match: async request => store.get(key(request))?.clone(),
            keys: async () => [...store.keys()].map(url => ({ url })),
            delete: async request => store.delete(key(request)),
        };
    },
    keys: async () => [...stores.keys()],
    has: async name => stores.has(name),
    delete: async name => stores.delete(name),
};

/** The hash of a file's text, as the list of a version's files gives it. */
function hashOf(text) {
    return `sha256-${createHash("sha256").update(text).digest("base64")}`;
}

/** A worker of the version, with what the test needs to send it events; the hashes are those of the files of the version, by address. */
function startWorker(version, hashes = {}) {
    const handlers = new Map();
    const self = {
        location: new URL(`${ORIGIN}/service-worker.js`),
        assetsManifest: { version, assets: ["index.html", "js/page.js", "css/app.css", "js/page.js.br"].map(url => ({ url, hash: hashes[url] ?? "" })) },
        importScripts() {},
        addEventListener: (name, handler) => handlers.set(name, handler),
        skipWaiting: async () => skips++,
        clients: {
            claim: async () => {},
            matchAll: async () => clients,
            get: async id => clients.find(client => client.id === id) ?? new Promise(() => {}),
        },
        registration: { scope: `${ORIGIN}/`, update: () => new Promise(() => {}) },
    };
    vm.runInNewContext(SOURCE, {
        self, btoa, caches, clearTimeout, crypto, Date, JSON, URL, Set, Map, Promise, Response, MessageChannel, Uint8Array, encodeURIComponent,
        setTimeout: (run, ms, value) => setTimeout(run, ms / 100, value),
        fetch: async request => await network(new URL(typeof request === "string" ? request : request.url, ORIGIN).pathname),
        Request: class {
            constructor(url) {
                this.url = new URL(url, ORIGIN).href;
            }
        },
    });

    async function send(name, event = {}) {
        const waits = [];
        let answer = null;
        handlers.get(name)({ ...event, waitUntil: work => waits.push(work), respondWith: given => answer = given });
        const given = await answer;
        await Promise.all(waits);
        return given;
    }

    return {
        self,
        async install() {
            await send("install");
            await send("activate");
        },
        open: (path, id = "page") => send("fetch", { request: { method: "GET", mode: "navigate", url: ORIGIN + path }, resultingClientId: id }),
        read: (path, id = "page") => send("fetch", { request: { method: "GET", mode: "cors", url: ORIGIN + path }, clientId: id }),
        send,
    };
}

/** Hasana answering with the files of a version; its page is marked as the app's. */
function serve(version) {
    network = async path => path === "/service-worker-assets.js" ? new Response(`self.assetsManifest = {\n  "version": "${version}",\n};`) : path === "/api/own" || path === "/demo"
        ? new Response("own")
        : /\./.test(path) ? new Response(`${path} ${version}`) : new Response(`page ${version}`, { headers: { "X-Hasana-Page": "app" } });
}

function disconnect() {
    network = async () => {
        throw new TypeError("Failed to fetch");
    };
}

beforeEach(() => {
    stores = new Map();
    clients = [];
    skips = 0;
    isFull = false;
    held = null;
    serve(1);
});

test("the app opens without a connection, at every address and with all its files", async () => {
    const worker = startWorker("1");
    await worker.install();
    disconnect();

    assert.equal(await (await worker.open("/projects/7")).text(), "page 1");
    assert.equal(await (await worker.read("/js/page.js")).text(), "/js/page.js 1");
});

test("an address that does not open the app is answered by Hasana alone", async () => {
    const worker = startWorker("1");
    await worker.install();

    assert.equal(await (await worker.open("/demo")).text(), "own");
});

test("a page keeps the files it opened with after a release, and the next opening has the new ones", async () => {
    const first = startWorker("1");
    await first.install();
    clients = [{ id: "old", postMessage() {} }];
    await first.open("/", "old");
    serve(2);
    const second = startWorker("2");
    await second.install();
    disconnect();

    assert.equal(await (await second.read("/js/page.js", "old")).text(), "/js/page.js 1");
    assert.equal(await (await second.open("/", "new")).text(), "page 2");
    assert.equal(await (await second.read("/js/page.js", "new")).text(), "/js/page.js 2");
});

test("a release asks only for the files that changed, and keeps the others whole", async () => {
    await startWorker("1").install();
    serve(2);
    const asked = [];
    const send = network;
    network = async path => {
        asked.push(path);
        return await send(path);
    };
    const second = startWorker("2", { "js/page.js": hashOf("/js/page.js 1"), "css/app.css": hashOf("/css/app.css 2") });
    await second.install();

    assert.deepEqual(asked, ["/css/app.css", "/"]);
    disconnect();
    assert.equal(await (await second.read("/js/page.js")).text(), "/js/page.js 1");
    assert.equal(await (await second.read("/css/app.css")).text(), "/css/app.css 2");
});

test("a page still opening while a release takes over holds nothing up and keeps its files", async () => {
    const first = startWorker("1");
    await first.install();
    await first.open("/", "opening");
    serve(2);
    const second = startWorker("2");
    await second.install();
    disconnect();

    assert.equal(await (await second.read("/js/page.js", "opening")).text(), "/js/page.js 1");
});

test("open pages are told of a new version", async () => {
    const told = [];
    clients = [{ id: "old", postMessage: message => told.push(message.newest) }];

    await startWorker("2").install();

    assert.deepEqual(told, ["2"]);
});

test("a page asks which version it has and which one is ready", async () => {
    const first = startWorker("1");
    await first.install();
    clients = [{ id: "old", postMessage() {} }];
    await first.open("/", "old");
    const second = startWorker("2");
    await second.install();

    let answer = null;
    await second.send("message", { data: { ask: "version" }, source: { id: "old" }, ports: [{ postMessage: message => answer = message }] });

    assert.deepEqual({ ...answer }, { own: "1", newest: "2" });
});

test("a version left waiting takes over when a page asks it to", async () => {
    const worker = startWorker("1");
    await worker.install();
    skips = 0;

    await worker.send("message", { data: { ask: "take over" } });

    assert.equal(skips, 1);
});

test("files of a version nobody has open are removed", async () => {
    await startWorker("1").install();
    serve(2);

    await startWorker("2").install();

    assert.deepEqual([...stores.keys()].filter(name => name.startsWith("hasana-app-")), ["hasana-app-2"]);
});

test("a page that Hasana takes too long to send opens from this device", async () => {
    const worker = startWorker("1");
    await worker.install();
    network = () => new Promise(() => {});

    assert.equal(await (await worker.open("/")).text(), "page 1");
});

test("a page of the version this device has comes from Hasana", async () => {
    const worker = startWorker("1");
    await worker.install();
    const send = network;
    network = async path => path === "/" ? new Response("page 1, signed", { headers: { "X-Hasana-Page": "app" } }) : await send(path);

    assert.equal(await (await worker.open("/")).text(), "page 1, signed");
});

test("a release still on its way does not mix its page with the files of the version before", async () => {
    const worker = startWorker("1");
    await worker.install();
    serve(2);

    assert.equal(await (await worker.open("/")).text(), "page 1");
});

test("calls to Hasana never go through this device", async () => {
    const worker = startWorker("1");
    await worker.install();

    assert.equal(await worker.read("/api/app/TaskService/GetTask"), null);
});

for (const path of ["/api/app/attachments/7", "/api/v1", "/raw-crawl/3", "/mcp", "/.well-known/oauth-protected-resource", "/oauth/token", "/js/page.js"]) {
    test(`opening ${path} is left to Hasana`, async () => {
        const worker = startWorker("1");
        await worker.install();

        assert.equal(await worker.open(path), null);
    });
}

test("the page that asks a person to let an agent in opens as every page", async () => {
    const worker = startWorker("1");
    await worker.install();
    disconnect();

    assert.equal(await (await worker.open("/oauth/authorize")).text(), "page 1");
});

for (const status of [502, 503, 504]) {
    test(`a page answered with ${status} opens from this device`, async () => {
        const worker = startWorker("1");
        await worker.install();
        network = async () => new Response("Away", { status });

        assert.equal(await (await worker.open("/")).text(), "page 1");
    });
}

test("a version whose page Hasana does not send is not installed", async () => {
    await startWorker("1").install();
    serve(2);
    const send = network;
    network = async path => path === "/" ? new Response("Away", { status: 502 }) : await send(path);
    const second = startWorker("2");

    await assert.rejects(second.send("install"));
    disconnect();

    assert.equal(await (await second.open("/")).text(), "page 1");
});

test("a version this device cannot keep opens from Hasana, with its files and no word of another", async () => {
    const first = startWorker("1");
    await first.install();
    serve(2);
    isFull = true;
    await assert.rejects(startWorker("2").send("install"));

    assert.equal(await (await first.open("/")).text(), "page 2");
    assert.equal(await (await first.read("/js/page.js")).text(), "/js/page.js 2");
    assert.equal(stores.has("hasana-app-2"), false);
    let answer = null;
    await first.send("message", { data: { ask: "version" }, source: { id: "page" }, ports: [{ postMessage: message => answer = message }] });
    assert.deepEqual({ ...answer }, { own: "2", newest: "2" });
});

test("a version this device could not keep before is kept once there is room", async () => {
    await startWorker("1").install();
    serve(2);
    isFull = true;
    await assert.rejects(startWorker("2").send("install"));
    isFull = false;
    const second = startWorker("2");
    await second.install();
    disconnect();

    assert.equal(await (await second.open("/")).text(), "page 2");
});

test("the version Hasana has is asked for together with the page", async () => {
    const worker = startWorker("1");
    await worker.install();
    const asked = [];
    const send = network;
    network = async path => {
        asked.push(path);
        return await send(path);
    };

    const opening = worker.open("/");
    assert.deepEqual(asked, ["/", "/service-worker-assets.js"]);
    await opening;
});

test("storage that never answers holds up neither a page, nor a file, nor a version taking over", async () => {
    const worker = startWorker("1");
    await worker.install();
    held = new Promise(() => {});

    assert.equal(await (await worker.open("/")).text(), "page 1");
    assert.equal(await (await worker.read("/js/page.js")).text(), "/js/page.js 1");
    await worker.send("activate");
});

for (const [name, away] of [["fails", disconnect], ["answers that Hasana is away", () => network = async () => new Response("Away", { status: 502 })], ["never answers", () => network = () => new Promise(() => {})]]) {
    test(`a slow device opens Hasana with its files when the network ${name}`, async () => {
        const worker = startWorker("1");
        await worker.install();
        away();

        held = after(80);
        assert.equal(await (await worker.open("/")).text(), "page 1");
        held = after(40);
        assert.equal(await (await worker.read("/js/page.js")).text(), "/js/page.js 1");
    });
}

test("a file that is neither here nor to be had fails, and one Hasana refuses is answered with that", async () => {
    const worker = startWorker("1");
    await worker.install();
    network = async () => new Response("Away", { status: 502 });
    assert.equal((await worker.read("/js/gone.js")).status, 502);
    disconnect();

    await assert.rejects(worker.read("/js/gone.js"));
});

/** Storage that answers after the time, longer than the worker's own limits. */
function after(ms) {
    return new Promise(resolve => setTimeout(resolve, ms));
}
