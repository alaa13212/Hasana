/** Moves focus to the text input with this id and selects all its text. */
export function selectText(elementId) {
    const element = document.getElementById(elementId);
    element.focus();
    element.select();
}
