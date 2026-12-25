# #68 – Document sheet with zoom – plan

Ticket: [#68](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/68) (epic #48 "Search the index") ·
Stack: .NET 11, Blazor Server + MudBlazor 9.16 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (layout and texts are below) · ADR: none.

## Goal

The document page shows the text on an A4 sheet, with a bar at the bottom that makes only the sheet bigger or smaller, from 50% to 150%.
Out of scope: original layout (#56), page numbers, Ctrl + mouse wheel, "fit to width".

"Verified" means tried in headless Chrome, at normal screen scale unless noted. Page behaviour was tried with a prototype of this plan in a
copy of the solution. Edge was not tried.

## API

```csharp
// Theming/UiPreferences.cs – new members
public const int MinZoom = 50;
public const int MaxZoom = 150;
public const int ZoomStep = 10;

public int Zoom { get; set; } = 100;   // percentage
```

`UiPreferencesStore` does not change. New files, all in `Components/Pages`: `ZoomBar.razor`, `ZoomBar.razor.css`, `Document.razor.js`.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| How to scale | `transform: scale` on a sheet that is always laid out at 210 mm. The browser never breaks the lines again. | CSS `zoom`: some lines break elsewhere (below), and a 5 MB text takes about 1 s for each step. |
| Space of the sheet | `transform` does not change the space the sheet takes, so a wrapper (`.page`) has the scaled width, by CSS, and height, by script. | None: at 50%, half of the scroll area would be empty. |
| Who scrolls | An area inside the page (`.content`), in both directions. The zoom bar is **below** it, not over it, so it cannot hide the text. | The window scrolls, as today: its sideways scroll bar would run under the menu, and the sheet would slide behind it. |
| Title and path | Inside `.content`: they scroll away, as today, and do not move sideways. | Always visible: they take about 110 px of the height. |
| Where the zoom runs | A small script (`Document.razor.js`) changes the sheet. The value lives in `ZoomBar`, a separate component, so a step does not render the text again on the server. | The value in `Document.razor`: each step would compare the whole text. |
| What stays in view | The point in the middle of the area. The page opens with the match there. | The line at the top: from 50% to 150%, a match in the middle would leave the window. |
| Scale | `MudSlider` with `TickMarks`: a native range input with the colors of the theme. | A plain `<input type="range">`: the same behaviour, plus our own CSS. |
| Saving | On each step, before the sheet changes. The slider only reports a new value every 10%, so a full drag saves at most 10 times. | A delay after the last step: more code to save a few small writes. |

### Lines break at the same places (verified)

Lines that start at a different word than at 100%, in 17,111 lines of random words, with the font and size of the page:

| | 50 | 60 | 70 | 80 | 90 | 110 | 120 | 130 | 140 | 150 |
|---|---|---|---|---|---|---|---|---|---|---|
| CSS `zoom` | 226 | 48 | 48 | 17 | 11 | 48 | 48 | 29 | 29 | 31 |
| `transform` | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 | 0 |

- `transform` was also 0 with 1,057 lines of the sample documents, at screen scales of 100% and 125%. CSS `zoom` was 0 there too, so a
  **small test does not show the problem**.
- In the prototype, the 258 matches of a document kept their place on the sheet at all 11 values.

### Time (verified, debug build)

A 4.9 MB text with 21,414 matches: from the click to the sheet painted at the new size, less than 0.1 s.

## Page

```
| normal.docx                               ^|
| C:\Docs\normal.docx [copy] [Abrir …]       |   scroll away
| [^ Anterior] [v Próxima]                   |   stays at the top
|        +--------------------------+        |
|        |   text on the sheet      |       v|
| <================================>         |   only when the sheet is wider
| (-) --|--|--|--|--o--|--|--|--|-- (+) 100% |   ZoomBar, always there
```

### `Document.razor`

```razor
<div class="document">
    <div class="content" tabindex="-1" role="region" aria-label="@_fileName" @ref="_content">
        <div class="canvas">
            <div class="header">@* title, path, notice, "Abrir arquivo original" – as today *@</div>
            <div class="toolbar py-2" …>@* as today *@</div>
            <div class="desk"><div class="page" style="--zoom: @_zoom" @ref="_page"><div class="sheet mud-typography-body1" tabindex="0" role="document" aria-label="@L["Document_Text"]">@* the text, on one line *@</div></div></div>
        </div>
    </div>
    <ZoomBar Zoom="_zoom" OnZoom="SetZoomAsync" />
</div>
```

```csharp
protected override async Task OnAfterRenderAsync(bool firstRender) {
    if (_document is null) {
        return;
    }

    if (!_ready) {
        _ready = true;
        await SetZoomAsync(_zoom);                         // the height of the sheet
        await CallScriptAsync("focusContent", _content);   // Page Down and the arrows scroll the text
    }

    if (_scroll) {
        _scroll = false;
        await CallScriptAsync("showMatch", _content);
    }
}

private Task SetZoomAsync(int zoom) {
    return CallScriptAsync("setZoom", _content, _page, zoom);
}

private async Task CallScriptAsync(string function, params object?[] args) {
    try {
        await using var module = await JS.InvokeAsync<IJSObjectReference>("import", "./Components/Pages/Document.razor.js");
        await module.InvokeVoidAsync(function, args);
    }
    catch (JSException ex) {
        Logger.LogDocumentScriptFailure(ex, Id);
    }
}
```

- `_zoom` is the **initial** value, read with `PreferencesStore.Read().Zoom` where `_fileName` is set. It never changes in this component:
  Blazor then leaves `--zoom` alone when "Próxima" renders the page again (verified). The current value is in `ZoomBar`.
- `--zoom` is a whole percentage and the CSS divides it. A fraction written from C# would have a comma, because of pt-BR.
- The focus goes through the script too. `FocusAsync` outside a `try` ended the circuit when the user left while the page was still
  opening (reproduced by holding the script back). The three functions return at
  once when the element is null, so leaving at that moment logs nothing.
- The browser keeps the module, so `import` on each call is cheap, and there is nothing to dispose with the page.
- `IScrollManager` is no longer used here: it always puts the match at the left edge when the area scrolls sideways (read in its source).
- New in `DocumentLog`: `LogDocumentScriptFailure`, Error, `The script of the page failed for the document {DocumentId}.`
- The "not found" and "failed" messages stay as they are, without the sheet and the bar.

### `Document.razor.js`

```js
// In the three functions an element is null when the user left the page before the call arrived: there is nothing to do.
export function focusContent(content) {
    if (!content) return;

    content.focus({ preventScroll: true });
}

export function showMatch(content) {
    if (!content) return;

    content.querySelector("mark[aria-current]").scrollIntoView({ block: "center", inline: "nearest" });
}

// The point of the sheet in the middle of the area stays there.
export function setZoom(content, page, zoom) {
    if (!content) return;

    const view = content.getBoundingClientRect();
    const x = view.left + content.clientWidth / 2;
    const y = view.top + content.clientHeight / 2;
    const before = page.getBoundingClientRect();

    page.style.setProperty("--zoom", zoom);
    setHeight(page); // offsetHeight * zoom / 100: offsetHeight ignores the transform
    document.fonts.ready.then(() => setHeight(page));

    const after = page.getBoundingClientRect();
    const scale = after.width / before.width;

    content.scrollBy(after.left + (x - before.left) * scale - x, after.top + (y - before.top) * scale - y);
}
```

The height is measured again when the fonts are loaded: with DM Sans arriving 4 s late, the sheet grew from 13581 to 14253 px and
one measurement left no space under it.

### `Document.razor.css`

`.text` is replaced by `.sheet`. The colors of `mark` do not change.

```css
.document { display: flex; flex-direction: column; height: 100%; }

/* The vertical scroll bar is always there: 100cqw only leaves its width out in that case. */
.content { flex: 1; min-height: 0; overflow: auto scroll; container-type: inline-size; outline: none; }

/* As wide as the sheet, so that the header and the toolbar can stay in place when it scrolls sideways. */
.canvas { display: flex; flex-direction: column; width: max-content; min-width: 100%; min-height: 100%; }

.header, .toolbar {
    position: sticky;
    left: 0;
    width: 100cqw;
    padding-inline: max(24px, (100cqw - 1280px) / 2 + 24px); /* the same place as on the other pages */
}
.header { padding-top: 24px; }
.toolbar { top: 0; z-index: 1; background-color: var(--mud-palette-background); }

.desk { flex: 1; padding: 24px; background-color: color-mix(in srgb, var(--mud-palette-background), black 8%); }
.page { width: calc(210mm * var(--zoom) / 100); margin: 0 auto; }

/* Always laid out at 100%, so the lines break at the same places at any zoom. */
.sheet {
    width: 210mm;
    padding: 25mm;
    transform: scale(calc(var(--zoom) / 100));
    transform-origin: 0 0;
    background-color: var(--mud-palette-surface);
    box-shadow: var(--mud-elevation-4);
    white-space: pre-wrap;
    overflow-wrap: anywhere;
}

mark[aria-current] { scroll-margin-inline: 48px; /* plus the rules of today */ }

/* See "Back to the text with the keyboard". */
.content { border: 2px solid transparent; }
.content:has(.sheet:focus-visible) { border-color: var(--mud-palette-primary); }
.sheet { outline: none; scroll-margin-top: 100vh; }
```

### Back to the text with the keyboard

The sheet is the last stop of Tab before the zoom bar, so Shift+Tab from the bar reaches it, and Page Down and the arrows scroll again.
`.content` cannot be that stop: Shift+Tab would go to the last button inside it, and without matches that is "Abrir arquivo original",
at the top.

- `scroll-margin-top`: without it, the focus at the top of a document scrolls up to the start of the sheet (about 200 px). With it,
  nothing moves at the top or in the middle. In the last 24 px of a text, the focus still moves it by 24 px at most. A bottom margin was
  tried and rejected: near the end, Chrome then jumps to the start.
- The focus color is on the border of `.content`: the edges of the sheet are often outside the window, and the sticky header and
  toolbar cover an inner outline.
- Name for screen readers: document "Texto do documento". The region keeps the file name.

`.toolbar` needs `z-index`, because a transformed sheet is drawn over it otherwise (verified).

`wwwroot/app.css`, because these elements belong to `MainLayout`:

```css
/* The document page fills the content area, and scrolls inside it. */
.mud-main-content:has(.document) { height: 100dvh; }
.mud-main-content:has(.document) > .mud-container { height: 100%; max-width: none; padding: 0 !important; }
```

### `ZoomBar.razor`

```razor
@inject UiPreferencesStore PreferencesStore

<div class="bar" role="group" aria-label="@L["Zoom_Title"]">
    <MudIconButton Icon="@Icons.Material.Filled.ZoomOut" aria-label="@L["Zoom_Out"]" title="@L["Zoom_Out"]"
                   Disabled="_zoom == UiPreferences.MinZoom" OnClick="() => ChangeAsync(_zoom - UiPreferences.ZoomStep)" />
    <MudSlider T="int" Value="_zoom" ValueChanged="ChangeAsync" Min="UiPreferences.MinZoom" Max="UiPreferences.MaxZoom"
               Step="UiPreferences.ZoomStep" TickMarks="true" Style="width: 220px;"
               aria-label="@L["Zoom_Title"]" aria-valuetext="@($"{_zoom}%")" />
    <MudIconButton Icon="@Icons.Material.Filled.ZoomIn" aria-label="@L["Zoom_In"]" title="@L["Zoom_In"]"
                   Disabled="_zoom == UiPreferences.MaxZoom" OnClick="() => ChangeAsync(_zoom + UiPreferences.ZoomStep)" />
    <MudText Typo="Typo.body2" Style="min-width: 3rem; text-align: end;">@($"{_zoom}%")</MudText>
</div>
```

- Parameters `int Zoom` (copied to `_zoom` in `OnInitialized`) and `Func<int, Task> OnZoom`. Not an `EventCallback`: that renders
  `Document`, with the whole text, on each step (measured: 4 renders for 2 steps; with `Func`, none).
- `ChangeAsync(int zoom)`: limits the value to `MinZoom`..`MaxZoom` with `Math.Clamp` (a held key or a second click already on its
  way must not go past the ends), sets `_zoom`, saves with `PreferencesStore.Update`, then calls `OnZoom`.
- `ZoomBar.razor.css`: `.bar { display: flex; align-items: center; justify-content: center; gap: 8px; border-top: 1px solid
  var(--mud-palette-divider); background-color: var(--mud-palette-background); }`
- Sizes of MudBlazor components use `Style`: the CSS of a component does not reach their elements by itself.
- The marks of the scale are dots of 2px in MudBlazor, hard to see. `ZoomBar.razor.css` makes them lines of 2 × 10px in the color of
  secondary text, through `.bar ::deep .mud-slider-track-tick` (contrast with the bar 5.5:1 or more in all themes).

### `Strings.resx` (all new)

| Key | Text |
|---|---|
| `Zoom_Title` | `Zoom` |
| `Zoom_Out` | `Diminuir zoom` |
| `Zoom_In` | `Aumentar zoom` |
| `Document_Text` | `Texto do documento` |

## What the prototype showed (verified)

| Behaviour | Result |
|---|---|
| Buttons, drag, arrows, Page Down, Home and End on the scale | Each changes and saves the value. "+" is disabled at 150%. |
| Names for screen readers (accessibility tree) | Group and slider "Zoom", with "150%" as the value; buttons "Diminuir zoom" and "Aumentar zoom" |
| Sheet wider than the area | Only `.content` scrolls sideways. The window, the menu, the title, the toolbar and the bar do not move. |
| Opens at the first match, at 50%, 100% and 150% | In the middle, or as near as the start of the text allows |
| "Próxima" at 150% in a window of 1000 px | The match is visible with 48 px to spare at the side |
| Zoom from 100% to 150% by dragging, with the match in the middle | The match moves about 3 px |
| End of the text at 50% and 150% | Above the bar |
| Menu open and closed, at 50% and 150% | The bar and the area follow the width |
| Page Down right after opening | Scrolls the text |

**Contrast**, in the five themes, light and dark: text on the sheet at least 10.6:1, text on yellow 14:1, on orange 8:1, outline of the
current match at least 10.6:1. The sheet is `#ffffff` in every light theme. It differs little from the desk (about 1.2:1), so the shadow
helps in light mode; in dark mode the shadow is hardly visible and the color does the work.

## Developer tasks (build order)

1. **`UiPreferences`**: the members above, with their tests. (AC: same zoom after a restart, starts at 100%)
2. **`Strings.resx`**. (AC: pt-BR)
3. **Sheet**: markup and CSS of `Document.razor`, `app.css`, and the script with `showMatch` and `setZoom`. (AC: Sheet, first match)
4. **`ZoomBar`**, connected to the page. (AC: Zoom, keyboard, names)
5. **Check by hand**, below.

## Test strategy

In `UiPreferencesStoreTests`:

- With no file, and with a file without the property, `Zoom` is 100.
- A new store reads back the saved zoom, and changing the theme keeps it.

The existing `StringsTests` cover the texts. The pages have no automated test, as in #49 and #55.

**In a browser**, in Chrome and Edge, with a separate data directory (`-- --InfoPhoenix:DataDirectory=…`):

1. The sheet is centered, with title, path and buttons outside it, in the five themes, light and dark.
2. From 50% to 150% with "+", and back with the scale: the first and last word of some lines stay the same, and the menu, the title and the
   buttons do not change size. Each button is disabled at its end.
3. In the middle of a long document, the text in the middle of the window stays there at each step.
4. At 150% in a narrow window: only the area of the sheet scrolls sideways. "Próxima" shows each match, also at the end of a line.
5. At 50% and 150%, with the menu open and closed: the last line can be read above the bar.
6. Only with the keyboard: Tab to the bar, arrows on the scale, Enter and Space on the buttons.
7. Set 120%, open another document, then restart InfoPhoenix: it is still 120%.
8. A document with the notice of #50, one opened without a match, and a very short one.
9. After `dotnet publish`, the page opens and the zoom works (the script is one more static file).

## Accepted behaviour

- **Printing from the browser (Ctrl+P) prints only the part on the screen** (verified: 1 page), because the text scrolls inside the
  page. "Abrir arquivo original" is the way to print. Accepted by the owner.
- What stays in place is the middle of the area. A match near the top or bottom edge can leave the window when the zoom grows.
- At the very start or end of the document there is nothing more to scroll, so the text there moves a little.
- When a button reaches its end it is disabled, so it stops answering to Enter.
- Below about 1090 px of window with the menu open, the sheet is wider than the area already at 100%.
- Another open tab keeps its zoom until it is reloaded.
- When the file cannot be saved, this is only logged, as with the theme.

No ADR needed: no new package, no database change, and the same structure as today.
