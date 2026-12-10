/**
 * Stops the browser's own action, such as scrolling the page, for each of keys pressed inside element, until the
 * returned handle's remove is called.
 */
export function preventKeyDefaults(element, keys) {
    const prevented = new Set(keys);

    function preventDefault(event) {
        if (prevented.has(event.key))
            event.preventDefault();
    }

    function remove() {
        element.removeEventListener("keydown", preventDefault);
    }

    element.addEventListener("keydown", preventDefault);
    return { remove };
}
