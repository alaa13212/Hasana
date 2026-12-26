// Records which .NET methods opening Home uses, into the profile that the Docker build compiles from. Methods that are
// missing from the profile or no longer exist do no harm: the browser interprets them.
// Needs Chrome or Edge and a Hasana with some data, started from an image that records:
//   docker build --build-arg CLIENT="-p:WasmProfilers=aot -p:EnableDiagnostics=false" -t hasana-record .
// Run: node scripts/record-home-profile.mjs <address of that Hasana> <path of the browser>
// and sign in, in the window that opens.
import { spawn } from "node:child_process";
import { existsSync, mkdtempSync, readFileSync, writeFileSync } from "node:fs";
import { tmpdir } from "node:os";
import { join } from "node:path";
import { setTimeout as sleep } from "node:timers/promises";
import { fileURLToPath } from "node:url";

const PROFILE = fileURLToPath(new URL("../src/Hasana.Server.Client/Build/home.aotprofile", import.meta.url));

// The recording ends when the runtime first runs a method of this name; only the page at LAST_PAGE has one.
const LAST_METHOD = "Hasana.Server.Client.Pages.GoalsPage::get_LedTeams";
const LAST_PAGE = "/goals";
const RECEIVER = "System.Runtime.InteropServices.JavaScript.JavaScriptExports::DumpAotProfileData";
const HOME_MS = 10_000;
const PART_BYTES = 500_000;

const [address, browserPath] = process.argv.slice(2);
if (!address || !browserPath) {
    console.error("Run: node scripts/record-home-profile.mjs <address> <path of the browser>");
    process.exit(1);
}

const folder = mkdtempSync(join(tmpdir(), "hasana-record-"));
const browser = spawn(browserPath, ["--remote-debugging-port=0", `--user-data-dir=${folder}`, "--no-first-run", "about:blank"]);
const portFile = join(folder, "DevToolsActivePort");
while (!existsSync(portFile))
    await sleep(200);

const [port] = readFileSync(portFile, "utf8").split("\n");
const page = (await (await fetch(`http://127.0.0.1:${port}/json/list`)).json()).find(target => target.type === "page");
const socket = new WebSocket(page.webSocketDebuggerUrl);
await new Promise(resolve => socket.addEventListener("open", resolve, { once: true }));

const answers = new Map();
let lastId = 0;
socket.addEventListener("close", () => {
    console.error("The browser closed before the recording was complete.");
    process.exit(1);
});
socket.addEventListener("message", ({ data }) => {
    const message = JSON.parse(data);
    if (message.method === "Fetch.requestPaused")
        addSettings(message.params);

    answers.get(message.id)?.(message.result ?? {});
    answers.delete(message.id);
});

function send(method, params = {}) {
    socket.send(JSON.stringify({ id: ++lastId, method, params }));
    return new Promise(resolve => answers.set(lastId, resolve));
}

/** Adds the recorder's settings to the runtime's own, which dotnet.js holds. */
async function addSettings({ requestId, responseHeaders }) {
    const { body, base64Encoded } = await send("Fetch.getResponseBody", { requestId });
    const settings = JSON.stringify({ writeAt: LAST_METHOD, sendTo: RECEIVER });
    const script = Buffer.from(body, base64Encoded ? "base64" : "utf8").toString()
        .replace(/\/\*json-start\*\/\s*\{/, start => `${start}"aotProfilerOptions":${settings},`);
    await send("Fetch.fulfillRequest", {
        requestId,
        responseCode: 200,
        responseHeaders: responseHeaders.filter(({ name }) => !/^content-(length|encoding)$/i.test(name)),
        body: Buffer.from(script).toString("base64"),
    });
}

async function read(expression) {
    return (await send("Runtime.evaluate", { expression, returnByValue: true })).result?.value;
}

async function until(expression) {
    for (;;) {
        const value = await read(expression);
        if (value)
            return value;

        await sleep(500);
    }
}

const IS_HOME_OPEN = "location.pathname === '/' && !!document.querySelector('#search-box')";
await send("Network.enable");
await send("Network.setBypassServiceWorker", { bypass: true });
await send("Fetch.enable", { patterns: [{ urlPattern: "*/_framework/dotnet.js*", requestStage: "Response" }] });
await send("Page.navigate", { url: new URL("/", address).href });
console.log("Sign in and open Home.");
await until(IS_HOME_OPEN);
await send("Page.reload");
await sleep(HOME_MS);
await until(IS_HOME_OPEN);
await read(`Blazor.navigateTo("${LAST_PAGE}")`);
const length = await until("Blazor.runtime.INTERNAL.aotProfileData?.length");
const parts = [];
for (let start = 0; start < length; start += PART_BYTES) {
    const part = await read(`Blazor.runtime.INTERNAL.aotProfileData.slice(${start}, ${start + PART_BYTES}).toBase64()`);
    parts.push(Buffer.from(part, "base64"));
}

const profile = Buffer.concat(parts);
writeFileSync(PROFILE, profile);
console.log(`Wrote ${profile.length} bytes to ${PROFILE}.`);
browser.kill();
process.exit(0);
