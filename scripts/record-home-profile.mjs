// Records which .NET methods opening Home uses, into the profile that the Docker build compiles from. Methods that are
// missing from the profile or no longer exist do no harm: the browser interprets them.
// Needs Chrome or Edge and a Hasana with some data, started from an image that records:
//   docker build --build-arg CLIENT="-p:WasmProfilers=aot -p:EnableDiagnostics=false" -t hasana-record .
// Run: node scripts/record-home-profile.mjs <address of that Hasana> <path of the browser>
// and sign in, in the window that opens.
import { writeFileSync } from "node:fs";
import { setTimeout as sleep } from "node:timers/promises";
import { fileURLToPath } from "node:url";
import { openBrowser } from "./browser.mjs";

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

const { send, on, read, until, close } = await openBrowser(browserPath, false);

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

on("Fetch.requestPaused", addSettings);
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
close();
process.exit(0);
