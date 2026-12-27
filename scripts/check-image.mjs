// Sets up a new Hasana, opens its main pages in a browser and changes a task. Fails on any error the browser reports and
// when the methods in home.aotprofile were not compiled. Changes the Hasana it is given: check-image.sh starts one for it.
// Run: node scripts/check-image.mjs <address> <path of the browser>
import { openBrowser } from "./browser.mjs";

const PAGE_MS = 60_000;
const PASSWORD = "a-long-image-password";

// The runtime alone is far smaller: MIN_RUNTIME_BYTES lies between its size and that with the methods of the profile.
const MIN_RUNTIME_BYTES = 5_000_000;
const PROJECT = "حملة الربيع";
const TASK = "Write the launch announcement";
const COMMENT = "Ready by Sunday";

const [address, browserPath] = process.argv.slice(2);
if (!address || !browserPath) {
    console.error("Run: node scripts/check-image.mjs <address> <path of the browser>");
    process.exit(1);
}

const errors = [];
let place = "the start";
const { send, on, read, until, close } = await openBrowser(browserPath, true);
on("Runtime.exceptionThrown", ({ exceptionDetails }) => errors.push(`${place}: ${exceptionDetails.exception?.description ?? exceptionDetails.text}`));
on("Runtime.consoleAPICalled", ({ type, args }) => {
    if (type === "error")
        errors.push(`${place}: ${args.map(arg => arg.value ?? arg.description).join(" ")}`);
});
await send("Runtime.enable");
await send("Page.enable");
// Without this a browser whose window is not in front tells no element that it got the focus.
await send("Emulation.setFocusEmulationEnabled", { enabled: true });
await send("Emulation.setDeviceMetricsOverride", { width: 1400, height: 900, deviceScaleFactor: 1, mobile: false });

function fail(message) {
    console.error(`check-image: ${message}`);
    errors.forEach(error => console.error(`  ${error}`));
    process.exit(1);
}

/** Calls the API as the page does, so that the browser keeps the sign-in. */
async function call(method, ...args) {
    const answer = await read(`fetch("/api/v1/${method}", { method: "POST", headers: { "Content-Type": "application/json" }, body: ${JSON.stringify(JSON.stringify(args))} }).then(response => response.json())`);
    if (!answer || answer.status === "Error")
        fail(`${method} answered ${JSON.stringify(answer)}.`);

    return answer.result;
}

async function mustSee(expression, what) {
    if (!await until(expression, PAGE_MS))
        fail(`${what} did not show within ${PAGE_MS / 1000} s. The page shows: ${await read("document.body.innerText.slice(0, 500)")}
Focus: ${await read("document.hasFocus() + ' ' + (document.activeElement?.id || document.activeElement?.tagName)")}`);
}

/** Waits until a page has a heading, everything it reads and the text given. */
async function mustOpen(path, text) {
    place = path;
    await mustSee(`(location.pathname + "/").startsWith(${JSON.stringify(path)}) && !!document.querySelector("h1") && !document.querySelector("main .placeholder")
        && document.querySelector("main").innerText.includes(${JSON.stringify(text)})`, `${path} with "${text}"`);
    if (await read("!!document.querySelector('#blazor-error-ui')?.offsetParent"))
        fail(`${path} shows the error bar.`);

    console.log(`${path} opened`);
}

place = "/setup";
await send("Page.navigate", { url: new URL("/setup", address).href });
await mustSee("!!document.querySelector('main h1, h1')", "The setup page");
await call("SetupService/SetUp", { organisationName: "Al Noor", timeZone: "Asia/Riyadh", adminName: "Sara Nasser", adminEmail: "sara@example.com", password: PASSWORD });
const { person } = await call("SignInService/GetState");
const team = await call("TeamService/CreateTeam", { name: "Marketing" });
await call("TeamService/SetMember", { teamId: team, personId: person.id, role: "Lead" });
const project = await call("ProjectService/CreateProject", { name: PROJECT, teamId: team });
const task = await call("TaskService/QuickAdd", { projectId: project, name: TASK });

const projectPath = `/projects/${project}`;
const pages = [["/", ""], ["/my-tasks", ""], ["/inbox", ""], ["/projects", PROJECT], [projectPath, TASK], ["/people", person.name], ["/goals", ""], ["/portfolios", ""], ["/reports", ""], ["/teams", "Marketing"], [`/teams/${team}`, person.name], ["/organisation-settings", ""]];
await send("Page.navigate", { url: new URL("/", address).href });
for (const [path, text] of pages) {
    if (path !== "/")
        await read(`Blazor.navigateTo("${path}")`);

    await mustOpen(path, text);
}

const runtimeBytes = await read("fetch(performance.getEntriesByType('resource').find(({ name }) => /dotnet\\.native.*\\.wasm/.test(name)).name).then(response => response.arrayBuffer()).then(({ byteLength }) => byteLength)");
if (!(runtimeBytes > MIN_RUNTIME_BYTES))
    fail(`The runtime has ${runtimeBytes} bytes, so it holds no compiled methods.`);

await send("Page.navigate", { url: new URL(projectPath, address).href });
await mustOpen(projectPath, TASK);
await read("document.querySelector('.task-item a.task-name, .task-item [id^=task-name-]').click()");
await mustSee("!!document.querySelector('#comment-body')", "The comment field of an opened task");
await read("document.querySelector('#comment-body').focus()");
await mustSee("!!document.querySelector('#comment-form [contenteditable=true]')", "The editor of the comment");
await read("document.querySelector('#comment-form [contenteditable=true]').focus()");
await send("Input.insertText", { text: COMMENT });
await read("document.querySelector('#comment-form [type=submit]').click()");
await mustSee(`[...document.querySelectorAll("li, article")].some(entry => !entry.closest("#comment-form") && entry.innerText.includes(${JSON.stringify(COMMENT)}))`, "The comment written");
await read("document.querySelector('.task-item .check-circle').click()");
await mustSee("document.querySelector('.task-item .check-circle')?.dataset.status === 'Done'", "The finished task");
if (errors.length > 0)
    fail("The browser reported errors.");

console.log(`check-image: ok, runtime of ${runtimeBytes} bytes`);
close();
process.exit(0);
