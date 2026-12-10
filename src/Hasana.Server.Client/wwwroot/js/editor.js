const EMPTY_LINE = "<p><br></p>";

const COMMANDS = {
    bold: ["bold"],
    italic: ["italic"],
    underline: ["underline"],
    orderedList: ["insertOrderedList"],
    bulletList: ["insertUnorderedList"],
    heading: ["formatBlock", "h2"],
    quote: ["formatBlock", "blockquote"],
};

/**
 * Makes element hold html and calls listener.invokeMethodAsync("Changed", html) after each edit, until the returned
 * handle's remove is called.
 */
export function attach(element, html, listener) {
    element.innerHTML = html || EMPTY_LINE;
    document.execCommand("defaultParagraphSeparator", false, "p");

    function changed() {
        listener.invokeMethodAsync("Changed", element.innerHTML);
    }

    function remove() {
        element.removeEventListener("input", changed);
    }

    element.addEventListener("input", changed);
    return { remove };
}

/** Applies the named format to the text selected in element. */
export function format(element, name) {
    element.focus();
    if (name === "link") {
        const address = window.prompt(element.dataset.linkPrompt);
        if (address)
            document.execCommand("createLink", false, address);
    } else {
        const [command, value] = COMMANDS[name];
        document.execCommand(command, false, value);
    }

    element.dispatchEvent(new Event("input"));
}
