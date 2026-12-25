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

// The point of the sheet in the middle of the area stays there.
export function setZoom(content, page, zoom) {
    if (!content) return;

    const view = content.getBoundingClientRect();
    const x = view.left + content.clientWidth / 2;
    const y = view.top + content.clientHeight / 2;
    const before = page.getBoundingClientRect();

    page.style.setProperty("--zoom", zoom);
    setHeight(page);
    document.fonts.ready.then(() => setHeight(page)); // a font that arrives late changes the height of the text

    const after = page.getBoundingClientRect();
    const scale = after.width / before.width;

    content.scrollBy(after.left + (x - before.left) * scale - x, after.top + (y - before.top) * scale - y);
}
