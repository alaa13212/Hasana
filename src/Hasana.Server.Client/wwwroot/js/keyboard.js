const NUMBER_BOX = "input[type=number]";
const TEXT_BOX = "input:is([type=text], [type=search], [type=number])";
const OPTION = "[role=option]";
const RIGHT_TO_LEFT = /[\p{Script=Arabic}\p{Script=Hebrew}]/u;
const LEFT_TO_RIGHT = /[\p{Script=Latin}\p{N}]/u;

/**
 * Stops the browser's own action, such as scrolling the page, for each of keys pressed on element or inside it, but for
 * those in a number box inside it, which step the number, until the returned handle's remove is called.
 */
export function preventKeyDefaults(element, keys) {
    const prevented = new Set(keys);

    return listen(element, event => {
        if (prevented.has(event.key) && (event.target === element || !event.target.matches(NUMBER_BOX)))
            event.preventDefault();
    });
}

/**
 * Tells listener each time the arrow key is pressed in a text box inside element where it moves no caret, or on an option
 * there, until the returned handle's remove is called.
 */
export function watchEdge(element, key, listener) {
    return listen(element, event => {
        const isPlain = event.key === key && !event.isComposing && !event.shiftKey && !event.ctrlKey && !event.altKey && !event.metaKey;
        if (!isPlain || !(event.target.matches(TEXT_BOX) ? isAtEdge(event.target, key) : event.target.matches(OPTION)))
            return;

        event.preventDefault();
        listener.invokeMethodAsync("LeftAsync");
    });
}

/** Whether the caret of box stands where the arrow key cannot move it: in an empty box, or at that end of a text of one direction. */
export function isAtEdge(box, key) {
    if (box.value === "")
        return !box.validity.badInput;

    if (box.selectionStart === null || box.selectionStart !== box.selectionEnd)
        return false;

    const isLeftToRight = getComputedStyle(box).direction === "ltr";
    if ((isLeftToRight ? RIGHT_TO_LEFT : LEFT_TO_RIGHT).test(box.value))
        return false;

    const isOnward = isLeftToRight === (key === "ArrowRight");
    return box.selectionStart === (isOnward ? box.value.length : 0);
}

function listen(element, press) {
    element.addEventListener("keydown", press);
    return { remove: () => element.removeEventListener("keydown", press) };
}
