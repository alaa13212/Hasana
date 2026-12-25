/** On the page shown while the site restarts: goes on once it has been away and answers again. On the app's pages: the way back to the choice of person. */
const FIRST_LOOK_MS = 8000;
const LOOK_MS = 2000;

/** In the top bar's empty stretch on a wide screen; a tab on the edge, clear of what sits in the corners, on a narrow one. */
const SWITCH_STYLE = `
    #demo-switch { position: fixed; z-index: 40; inset-block-start: .625rem; inset-inline-end: 7.5rem; padding: .25rem .75rem; border-radius: 2rem;
        background: #1f6f5c; color: #fff; font: 600 13px/1.4 system-ui, sans-serif; text-decoration: none; }
    #demo-switch:focus-visible { outline: 2px solid #1f6f5c; outline-offset: 2px; }
    @media (max-width: 63.99rem) {
        #demo-switch { inset: 55% 0 auto auto; padding: .625rem .25rem; border-radius: .5rem 0 0 .5rem; writing-mode: vertical-rl; font-size: 12px; }
        [dir="rtl"] #demo-switch { inset: 55% auto auto 0; border-radius: 0 .5rem .5rem 0; }
    }`;

const waiting = document.querySelector("[data-wait]");
if (waiting)
    setTimeout(() => look(waiting.dataset.wait), FIRST_LOOK_MS);
else
    addSwitch();

async function look(address) {
    const answer = await fetch(address, { cache: "no-store" }).catch(() => null);
    if (answer?.ok)
        location.href = address;
    else
        setTimeout(() => look(address), LOOK_MS);
}

function addSwitch() {
    const link = document.createElement("a");
    link.href = "/demo";
    link.id = "demo-switch";
    link.textContent = document.documentElement.lang.startsWith("ar") ? "تبديل الشخص" : "Switch person";
    const style = document.createElement("style");
    style.textContent = SWITCH_STYLE;
    document.body.append(style, link);
}
