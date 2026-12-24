export function showMatch(content) {
    content.querySelector("mark[aria-current]").scrollIntoView({ block: "center", inline: "nearest" });
}

// The point of the sheet in the middle of the area stays there.
export function setZoom(content, page, zoom) {
    const view = content.getBoundingClientRect();
    const x = view.left + content.clientWidth / 2;
    const y = view.top + content.clientHeight / 2;
    const before = page.getBoundingClientRect();

    page.style.setProperty("--zoom", zoom);
    page.style.height = `${page.firstElementChild.offsetHeight * zoom / 100}px`; // offsetHeight ignores the transform

    const after = page.getBoundingClientRect();
    const scale = after.width / before.width;

    content.scrollBy(after.left + (x - before.left) * scale - x, after.top + (y - before.top) * scale - y);
}
