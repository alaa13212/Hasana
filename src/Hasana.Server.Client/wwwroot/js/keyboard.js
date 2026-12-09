/** Stops the browser's own action, such as scrolling the page, for each of keys pressed inside element. */
export function preventKeyDefaults(element, keys) {
    const prevented = new Set(keys);
    element.addEventListener("keydown", event => {
        if (prevented.has(event.key))
            event.preventDefault();
    });
}
