/**
 * Shows the page light or dark: as this browser was told to, or else as the device is. index.html runs it before anything is drawn.
 */
window.hasanaAppearance = (() => {
    const KEY = "hasana-appearance";
    const THEMES = { light: "hasana", dark: "hasana-dark" };
    const darkDevice = matchMedia("(prefers-color-scheme: dark)");

    /** What a person picked in this tab, for a browser that blocks storage. */
    let picked = null;

    /** The appearance picked, "light" or "dark"; null for the device's. */
    function read() {
        try {
            const kept = localStorage.getItem(KEY);
            return kept in THEMES ? kept : null;
        } catch {
            return picked;
        }
    }

    function show() {
        document.documentElement.dataset.theme = THEMES[read() ?? (darkDevice.matches ? "dark" : "light")];
    }

    /** Shows the page as appearance and keeps that in this browser; null follows the device again. */
    function choose(appearance) {
        picked = appearance;
        try {
            if (appearance)
                localStorage.setItem(KEY, appearance);
            else
                localStorage.removeItem(KEY);
        } catch {
        }

        show();
    }

    darkDevice.addEventListener("change", show);
    window.addEventListener("storage", ({ key }) => {
        if (key === KEY || key === null)
            show();
    });
    show();
    return { read, choose };
})();
