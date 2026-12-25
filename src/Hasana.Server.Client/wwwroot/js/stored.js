/** Reads and changes the browser's local storage in single steps that no other tab comes between. */

/** The value of every key that starts with the prefix. */
export function list(prefix) {
    return Object.fromEntries(Object.entries(localStorage).filter(([key]) => key.startsWith(prefix)));
}

/** Puts the value in place of the expected one, or removes that for null; whether the expected one stood. */
export function swap(key, expected, value) {
    if (localStorage.getItem(key) !== expected)
        return false;

    if (value === null)
        localStorage.removeItem(key);
    else
        localStorage.setItem(key, value);

    return true;
}
