/** Asks for what this page read when it last opened while .NET still starts, and hands the answers over once the app reads the same. */
import { find, findCopy, keep } from "./copies.js";

const CALLS = new URL("api/v1/", document.baseURI).href;
const LIVE_UPDATES = new URL("live", document.baseURI).href;
const STATE = "SignInService/GetState";

/** The reads that need nobody signed in. */
const PUBLIC = [STATE, "OrganisationBrandingService/Get"];

/** The read that every page of the app makes for a person signed in, and none that a sign-in, an invite or another secret link opens does. */
const SHELL = "InboxService/GetQueues";

/** The calls that change nothing. */
const READ = /\/(Get|Has)\w*$|^SearchService\/Name$/;

/** How old an answer may be when it is handed over; well below the 30 seconds before a read in which the live updates still tell of changes. */
const MAX_AGE_MS = 15000;

/** How long after the app's first call the page counts as opened. */
const OPENED_MS = 8000;

/** The most reads noted of a page, and the longest one, in characters. */
const MAX_READS = 60;
const MAX_LENGTH = 4000;

const PAGE = `opening ${encodeURIComponent(location.pathname + location.search)}`;

/** Where the reads that every page noted has in common are, for a page not opened before. */
const ANY_PAGE = "opening";

const { fetch: send, WebSocket: Socket } = window;
const startedAt = performance.now();
const answers = new Map();
const reads = new Set();
let person = null;
let hasCalled = false;
let canHandOver = true;
let canNote = true;
let isChanged = false;
let hasNotes = false;

window.fetch = call;
window.WebSocket = class extends Socket {
    constructor(address, protocols) {
        super(address, protocols);
        this.addEventListener("open", forget, { once: true });
    }
};
window.addEventListener("pointerdown", stopNoting, true);
window.addEventListener("keydown", stopNoting, true);
askEarly().catch(() => null);

/** Asks for the noted reads: those of a person only once Hasana has said that the same one is still signed in. */
async function askEarly() {
    const [owner, own, any] = await Promise.all([find("owner"), readNotes(PAGE), readNotes(ANY_PAGE)]);
    hasNotes = own !== null;
    const noted = own ?? any;
    if (!owner || !noted)
        return;

    const isPublic = read => PUBLIC.includes(parse(read).route);
    await Promise.all(noted.filter(isPublic).map(ask));
    if (person === owner)
        noted.filter(read => !isPublic(read)).forEach(ask);
}

/** Asks for a read that the app has not made yet. */
async function ask(read) {
    if (!canHandOver || reads.has(read))
        return;

    const { language, route, body } = parse(read);
    const stop = new AbortController();
    const headers = { "Content-Type": "application/json; charset=utf-8", "Accept-Language": language };
    const answer = learnPerson(route, send.call(window, CALLS + route, { method: "POST", headers, body, signal: stop.signal }));
    answers.set(read, { answer, stop });
    await answer.catch(() => null);
}

/** Makes a request of the page, answered early when it is a read asked for already. */
function call(resource, options) {
    const address = String(resource?.url ?? resource);
    const pass = () => send.call(window, resource, options);
    if (!address.startsWith(CALLS)) {
        if (address.startsWith(`${LIVE_UPDATES}?`))
            forget();

        return pass();
    }

    if (!hasCalled)
        setTimeout(finish, OPENED_MS);

    hasCalled = true;
    const route = address.slice(CALLS.length);
    if (!READ.test(route)) {
        isChanged = true;
        forget();
        return pass();
    }

    const read = [new Headers(options?.headers).get("Accept-Language") ?? "", route, textOf(options?.body)].join(" ");
    const early = answers.get(read);
    answers.delete(read);
    if (canNote)
        reads.add(read);

    return early && canHandOver && performance.now() - startedAt < MAX_AGE_MS ? handOver(early, options?.signal, pass) : learnPerson(route, pass());
}

/** The early answer; when Hasana refused it or it failed, what it answers now. */
async function handOver({ answer, stop }, signal, askAgain) {
    const abort = () => stop.abort();
    signal?.addEventListener("abort", abort, { once: true });
    if (signal?.aborted)
        abort();

    const early = await answer.catch(() => null);
    return early?.ok && !signal?.aborted ? early : await askAgain();
}

/** The answer; one that tells who is signed in is taken note of. */
async function learnPerson(route, answer) {
    const response = await answer;
    if (route === STATE && response.ok)
        person = await response.clone().json().then(({ result }) => String(result.person.id)).catch(() => null);

    return response;
}

/** Hands over no answer from here on. */
function forget() {
    canHandOver = false;
    answers.clear();
}

/** What the app reads after the person did something may be for another page. */
function stopNoting() {
    canNote = false;
}

/** Leaves the page's requests alone again and notes what it read, unless it changed something. */
async function finish() {
    forget();
    window.removeEventListener("pointerdown", stopNoting, true);
    window.removeEventListener("keydown", stopNoting, true);
    if (window.fetch === call)
        window.fetch = send;

    window.WebSocket = Socket;
    const noted = [...reads].filter(read => read.length <= MAX_LENGTH).slice(0, MAX_READS);
    const isInApp = person !== null && noted.some(read => parse(read).route === SHELL);
    if (!isInApp || isChanged || (!canNote && hasNotes))
        return;

    const others = await readNotes(ANY_PAGE) ?? [];
    const shared = noted.filter(read => others.includes(read));
    await writeNotes(PAGE, noted);
    await writeNotes(ANY_PAGE, shared.length > 0 ? shared : noted);
}

async function readNotes(key) {
    const notes = await findCopy(key);
    return notes && JSON.parse(new TextDecoder().decode(notes.answer));
}

function writeNotes(key, noted) {
    return keep({ key, label: "", answer: new TextEncoder().encode(JSON.stringify(noted)), owner: person });
}

function parse(read) {
    const [, language, route, body] = /^(\S*) (\S+) (.*)$/s.exec(read);
    return { language, route, body };
}

function textOf(body) {
    return typeof body === "string" ? body : body ? new TextDecoder().decode(body) : "";
}
