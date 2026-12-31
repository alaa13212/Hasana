import assert from "node:assert/strict";
import { afterEach, mock, test } from "node:test";

const SITE = "https://hasana.example";
const SOURCE = "../../wwwroot/js/firstReads.js";
const BRANDING = "OrganisationBrandingService/Get";
const STATE = "SignInService/GetState";
let loads = 0;
let asked;

/** Opens a page whose reads the server answers with what the given function makes of a route. */
async function open(answer = route => new Response(route)) {
    asked = [];
    globalThis.document = { baseURI: `${SITE}/` };
    globalThis.fetch = async (address, options) => {
        const route = String(address).replace(`${SITE}/api/app/`, "");
        asked.push([route, options.method, options.body]);
        return answer(route);
    };
    return await import(`${SOURCE}?load=${loads++}`);
}

const text = answer => new TextDecoder().decode(answer);

afterEach(() => mock.restoreAll());

test("a page asks for the two public reads at once, and for nothing else", async () => {
    await open();

    assert.deepEqual(asked, [[BRANDING, "POST", "[]"], [STATE, "POST", "[]"]]);
});

test("each answer is given once", async () => {
    const { take } = await open();

    assert.equal(text(await take(STATE)), STATE);
    assert.equal(await take(STATE), null);
    assert.equal(text(await take(BRANDING)), BRANDING);
    assert.equal(await take("InboxService/GetQueues"), null);
});

test("an answer that is no plain success is left to the app to ask for", async () => {
    const answers = [
        () => new Response("", { status: 401 }),
        () => new Response("", { status: 503 }),
        () => new Response("{}", { headers: { "X-Hasana-Deactivated": "1" } }),
        () => Promise.reject(new TypeError("Failed to fetch")),
    ];
    for (const answer of answers) {
        const { take } = await open(answer);
        assert.equal(await take(STATE), null);
    }
});

test("an answer is not given ten seconds after it was asked for", async () => {
    const { take } = await open();
    const now = performance.now();
    mock.method(performance, "now", () => now + 10000);

    assert.equal(await take(STATE), null);
});
