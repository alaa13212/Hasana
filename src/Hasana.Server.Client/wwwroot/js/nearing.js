import { whenDrawn } from "./page.js";

/** How far outside the window an element counts as near. */
const NEAR_PX = 400;

/** What to tell of each element watched, by the element. */
const watched = new Map();
let isTelling = false;

const sight = new IntersectionObserver(entries => {
    if (entries.some(entry => entry.isIntersecting))
        tellNear();
});

/** Tells the listener each time the element is in the window or near it, once at a time and with the page drawn in between, until the returned handle's remove is called. */
export function watchNearing(element, listener) {
    if (!element)
        return null;

    if (watched.size === 0) {
        addEventListener("scroll", tellNear, { capture: true, passive: true });
        addEventListener("resize", tellNear, { passive: true });
    }

    watched.set(element, listener);
    sight.observe(element);
    tellNear();
    return { remove: () => forget(element) };
}

function forget(element) {
    sight.unobserve(element);
    if (!watched.delete(element) || watched.size > 0)
        return;

    removeEventListener("scroll", tellNear, { capture: true });
    removeEventListener("resize", tellNear);
}

/** Tells of the elements near the window one after another, those in it first, until none is left. */
async function tellNear() {
    if (isTelling)
        return;

    isTelling = true;
    try {
        for (;;) {
            await whenDrawn();
            const element = findWithin(0) ?? findWithin(NEAR_PX);
            if (!element)
                return;

            try {
                await watched.get(element).invokeMethodAsync("NearedAsync");
            } catch {
                forget(element);
            }
        }
    } finally {
        isTelling = false;
    }
}

/** The first element watched that shows no further than this outside the window. */
function findWithin(reach) {
    return [...watched.keys()].filter(element => {
        const { left, top, right, bottom, height } = element.getBoundingClientRect();
        return height > 0 && bottom > -reach && top < innerHeight + reach && right > -reach && left < innerWidth + reach;
    }).sort((one, other) => one.compareDocumentPosition(other) & Node.DOCUMENT_POSITION_FOLLOWING ? -1 : 1)[0];
}
