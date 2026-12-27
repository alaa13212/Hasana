/**
 * Has the page look like the place that opens while Hasana is still being read: in the direction of its language, with the side
 * menu as this browser folded it, or as the plain page of someone without a session. index.html runs it before anything is drawn.
 */
(() => {
    const LANGUAGE_KEY = "hasana.language";
    const FOLDED_KEY = "hasana-side-nav-folded";
    const RIGHT_TO_LEFT = /^ar\b/i;
    const ENTRY = /^\/(sign-in|setup|invite|reset-password|forgot-password|forms|connect|oauth)(\/|$)/;

    const root = document.documentElement;
    let language = null;
    let isFolded = false;
    try {
        language = localStorage.getItem(LANGUAGE_KEY);
        isFolded = localStorage.getItem(FOLDED_KEY) !== null;
    } catch {
    }

    root.dir = RIGHT_TO_LEFT.test(language ?? navigator.language) ? "rtl" : "ltr";
    root.dataset.start = ENTRY.test(location.pathname) ? "entry" : isFolded ? "folded" : "shell";
})();
