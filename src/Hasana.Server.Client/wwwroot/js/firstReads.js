/** Asks for how the organisation presents itself and who is signed in while .NET still starts. */
const ROUTES = ["OrganisationBrandingService/Get", "SignInService/GetState"];

/** The header of an answer after which the app has more to do than read it. */
const DEACTIVATED = "X-Hasana-Deactivated";

/** How old an answer may be when the app takes it. */
const MAX_AGE_MS = 10000;

const askedAt = performance.now();
const answers = new Map(ROUTES.map(route => [route, ask(route).catch(() => null)]));

/** The bytes answered to the route, given once; null when there are none or Hasana did not answer it plainly. */
export async function take(route) {
    const answer = answers.get(route) ?? null;
    answers.delete(route);
    return performance.now() - askedAt < MAX_AGE_MS ? await answer : null;
}

async function ask(route) {
    const headers = { "Content-Type": "application/json; charset=utf-8" };
    const response = await fetch(new URL(`api/app/${route}`, document.baseURI), { method: "POST", headers, body: "[]" });
    return response.ok && !response.headers.has(DEACTIVATED) ? new Uint8Array(await response.arrayBuffer()) : null;
}
