// Through the script: FocusAsync fails without a catch, and ends the circuit, when the user has already left the page.
// In the three functions an element is null when the user left the page before the call arrived: there is nothing to do.
export function focusContent(content) {
    if (!content) return;

    content.focus({ preventScroll: true });
}

export function showMatch(content) {
    if (!content) return;

    content.querySelector("mark[aria-current]").scrollIntoView({ block: "center", inline: "nearest" });
}

// The transform does not change the space the sheet takes, so the wrapper gets the scaled height.
function setHeight(page) {
    const zoom = page.style.getPropertyValue("--zoom");

    page.style.height = `${page.firstElementChild.offsetHeight * zoom / 100}px`; // offsetHeight ignores the transform
}

// The character in the middle of the area stays at the same place. Without one there, the position stays as it is.
export function setZoom(content, page, zoom) {
    if (!content) return;

    const view = content.getBoundingClientRect();
    const caret = document.caretPositionFromPoint(view.left + content.clientWidth / 2, view.top + content.clientHeight / 2);
    // The character after the caret, and not the caret, which has no rectangle on a blank line.
    const character = document.createRange();

    if (caret?.offsetNode.nodeType === Node.TEXT_NODE && caret.offset < caret.offsetNode.length) {
        character.setStart(caret.offsetNode, caret.offset);
        character.setEnd(caret.offsetNode, caret.offset + 1);
    }

    const before = character.getBoundingClientRect(); // all zeros without a character, and then nothing scrolls

    page.style.setProperty("--zoom", zoom);
    setHeight(page);
    document.fonts.ready.then(() => setHeight(page)); // a font that arrives late changes the height of the text

    const after = character.getBoundingClientRect();

    content.scrollBy(after.x - before.x, after.y - before.y);
}
