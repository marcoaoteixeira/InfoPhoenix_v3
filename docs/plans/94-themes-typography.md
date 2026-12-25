# #94 – Themes and typography of the new design – plan

Ticket: [#94](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/94) (epic #93 "UI redesign") ·
Stack: .NET 11, Blazor Server + MudBlazor 9.16 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (the design is the spec) · ADR: none.

## Goal

The five themes give every color role of the design, the font sizes live in `MudTheme`, and DM Mono is bundled. The pages keep their
layout: #95 to #102 redesign them.

"Verified" means tried in headless Edge with a prototype of this plan, in a copy of the solution.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Base colors | Page, surface, text, accent and app bar colors stay as they are. They already fit the roles, and keep each theme recognizable. | The cool grays of the design in all themes: the themes would lose their character. |
| Roles without a name in MudBlazor | Use palette slots that the application does not use (next table). `MudThemeProvider` already writes them as CSS variables, for each theme and mode, in every layout that has it (#97 too). | A `<style>` of our own from new `AppTheme` members: more code, repeated in each layout. |
| Names in CSS | Three aliases in `app.css`, so that no page writes `tertiary` for a highlight. | The MudBlazor names in the pages: hard to read. |
| Highlight and danger colors | The same in the five themes, one set for light and one for dark, as in the design. | A set for each theme: ten more colors to choose, without a gain. |
| `Color.Secondary` | Becomes the secondary text color. The pages already use it for that, and the design has only one accent. | Keep olive, green and so on as text: a second accent that the design does not have. |
| `mark` | Goes from `Document.razor.css` to `app.css`, because #98 also needs it in the list. | Only change the colors in `Document.razor.css`. |

## Color roles

| Design | Palette member | CSS variable |
|---|---|---|
| `--fundo`, `--superficie` | `Background`, `Surface` | `--mud-palette-background`, `--mud-palette-surface` |
| `--texto`, `--texto-2` | `TextPrimary`, `TextSecondary` (and `Secondary`, for `Color.Secondary`) | `--mud-palette-text-primary`, `--mud-palette-text-secondary` |
| `--linha` | `LinesDefault` (and `Divider`, `TableLines`) | `--mud-palette-lines-default` |
| `--linha-forte` | `LinesInputs`, already the border of the fields | `--mud-palette-lines-inputs` |
| `--acento`, `--sobre-acento` | `Primary`, `PrimaryContrastText` | `--mud-palette-primary`, `--mud-palette-primary-text` |
| `--acento-hover` | `PrimaryDarken`, already the hover of filled buttons. In dark mode it is lighter, as in the design. | `--mud-palette-primary-darken` |
| `--acento-suave` | `PrimaryLighten`. MudBlazor uses it only in tabs and button groups, which the application does not have. | **`--app-accent-soft`** |
| `--marca`, `--marca-texto` | `Tertiary`, `TertiaryContrastText` | **`--app-highlight`**, **`--app-highlight-text`** |
| `--perigo` | `Error`, `ErrorContrastText` | `--mud-palette-error`, `--mud-palette-error-text` |
| Menu | `DrawerBackground` = `Surface`, `DrawerText` = `TextPrimary`, `DrawerIcon` = `Primary` | – |

### New values for each theme

| Theme, mode | `PrimaryDarken` | `PrimaryLighten` | `LinesDefault` | `LinesInputs` |
|---|---|---|---|---|
| Raw Sienna, light | `#7d4913` | `#f8efe2` | `#dee0e1` | `#879093` |
| Raw Sienna, dark | `#e9bf8f` | `#42382b` | `#414c50` | `#7d878a` |
| Burnt Sienna, light | `#8b421d` | `#fbefe8` | `#dee0e1` | `#879093` |
| Burnt Sienna, dark | `#f3cba6` | `#46382e` | `#414c50` | `#7d878a` |
| Antwarp Blue, light | `#005a73` | `#e3f1f5` | `#dbdfe1` | `#7d8d92` |
| Antwarp Blue, dark | `#b6dfc4` | `#254d50` | `#33555f` | `#718e94` |
| Quiet Sage, light | `#485647` | `#e6ece4` | `#dddfdd` | `#828a83` |
| Quiet Sage, dark | `#c0cbbf` | `#354037` | `#414942` | `#7d857c` |
| Warm Concrete, light | `#5a5045` | `#f0ebe4` | `#e0dfdd` | `#8d8882` |
| Warm Concrete, dark | `#d1c8bc` | `#433c34` | `#4a4540` | `#878179` |

All themes: highlight `#ffe2ad` with text `#1f2a2e` (light), `#6d4713` with `#fff3df` (dark); danger `#b3261e` with `#ffffff` (light),
`#ff9c93` with `#1b1b1b` (dark).

### Contrast (computed, WCAG 2.1, rounded down)

L = light, D = dark. Minimum 4.5 for text, 3 for borders and outlines.

| Pair | Raw L | Raw D | Burnt L | Burnt D | Antwarp L | Antwarp D | Sage L | Sage D | Concrete L | Concrete D |
|---|---|---|---|---|---|---|---|---|---|---|
| TextPrimary / Background | 11.49 | 13.14 | 11.54 | 13.14 | 13.79 | 13.04 | 11.65 | 14.85 | 11.68 | 14.85 |
| TextPrimary / Surface | 12.27 | 11.28 | 12.27 | 11.28 | 14.18 | 10.57 | 13.01 | 12.85 | 13.05 | 12.92 |
| TextPrimary / soft accent | 10.78 | 9.52 | 10.88 | 9.35 | 12.26 | 8.08 | 10.83 | 9.69 | 11.00 | 9.72 |
| TextSecondary / Background | 5.53 | 8.19 | 5.56 | 8.19 | 6.38 | 8.01 | 5.79 | 8.48 | 5.71 | 8.34 |
| TextSecondary / Surface | 5.91 | 7.03 | 5.91 | 7.03 | 6.56 | 6.49 | 6.47 | 7.34 | 6.38 | 7.25 |
| TextSecondary / soft accent | 5.19 | 5.94 | 5.24 | 5.83 | 5.67 | 4.96 | 5.39 | 5.53 | 5.38 | 5.46 |
| Primary / Background | 5.00 | 7.20 | 4.89 | 8.63 | 5.42 | 8.57 | 5.10 | 7.69 | 5.13 | 7.79 |
| Primary / Surface | 5.35 | 6.18 | 5.20 | 7.41 | 5.57 | 6.95 | 5.70 | 6.65 | 5.73 | 6.78 |
| Primary / soft accent | 4.69 | 5.22 | 4.61 | 6.15 | 4.82 | 5.31 | 4.74 | 5.01 | 4.83 | 5.10 |
| PrimaryContrastText / Primary | 5.35 | 7.20 | 5.20 | 8.63 | 5.57 | 8.57 | 5.70 | 7.69 | 5.73 | 7.79 |
| PrimaryContrastText / PrimaryDarken | 7.40 | 9.27 | 7.25 | 10.46 | 7.74 | 10.24 | 7.78 | 9.89 | 7.87 | 10.02 |
| PrimaryDarken / Surface | 7.40 | 7.95 | 7.25 | 8.98 | 7.74 | 8.31 | 7.78 | 8.56 | 7.87 | 8.72 |
| Highlight text / highlight | 11.71 | 7.47 | 11.71 | 7.47 | 11.71 | 7.47 | 11.71 | 7.47 | 11.71 | 7.47 |
| Error / Background | 6.11 | 7.85 | 6.14 | 7.85 | 6.36 | 7.45 | 5.85 | 8.23 | 5.85 | 8.23 |
| Error / Surface | 6.53 | 6.73 | 6.53 | 6.73 | 6.53 | 6.04 | 6.53 | 7.12 | 6.53 | 7.16 |
| ErrorContrastText / Error | 6.53 | 8.55 | 6.53 | 8.55 | 6.53 | 8.55 | 6.53 | 8.55 | 6.53 | 8.55 |
| Primary / highlight (outline) | 4.26 | 3.73 | 4.15 | 4.48 | 4.44 | 4.68 | 4.54 | 3.80 | 4.57 | 3.85 |
| LinesInputs / Surface | 3.26 | 3.68 | 3.26 | 3.68 | 3.44 | 3.47 | 3.55 | 3.77 | 3.51 | 3.74 |
| LinesInputs / Background | 3.05 | 4.29 | 3.06 | 4.29 | 3.35 | 4.28 | 3.18 | 4.35 | 3.14 | 4.30 |

The app bar pairs do not change. The selected menu item of today has at least 4.57 (accent on the gray of MudBlazor).

## Typography

The design is in px; the theme uses rem (16 px), as MudBlazor does. `Typo` is only the look: `HtmlTag` gives the heading level.

| `Typo` | Size / line / weight | Use |
|---|---|---|
| `h3` | 2rem (32) / 1.2 / 600, spacing -.01em | Title of the search start page (#100), with `HtmlTag="h1"` |
| `h4` | 1.75rem (28) / 1.25 / 600, spacing -.01em | Page title, with `HtmlTag="h1"` in the redesigned pages. The pages of today already use `h4`. |
| `h5` | 1.25rem (20) / 1.3 / 600 | Name of the document in the panel (#98), title of the new dialogs (#102) |
| `h6` | 1.0625rem (17) / 1.3 / 600 | Section title (#95), logo name (#96), document name in the page header (#97, 18 in the design). MudBlazor uses it for the dialog title. |
| `subtitle1` | 1rem (16) / 1.5 / 400 | Intro of the start page; name of a result (#98), which adds weight 600. Not 600 here: it is also the label of every field. |
| `subtitle2` | .875rem (14) / 1.5 / 600 | Group name and small headings (#99); MudBlazor uses it for table headers |
| `body1`, `Default` | .9375rem (15) / 1.5 / 400 | Main text |
| `body2` | .875rem (14) / 1.5 / 400 | Secondary text, with `Color="Color.Secondary"` |
| `caption` | .8125rem (13) / 1.5 / 400 | Small text |
| `button` | .9375rem (15) / 1.75 / 600, no upper case | Buttons. `Size.Small` stays at 13 px. |
| class `mono` | .8125rem (13), DM Mono | Paths and search text; #100 uses 14 px in the list of searches |

`h1`, `h2` and `overline` are not used and keep the MudBlazor values. The sheet of the document stays at 16 px.

## DM Mono

From the npm package **`@fontsource/dm-mono` 6.0.0** (the Google Fonts files, one for each subset; the repository of the font has only
TTF): `https://registry.npmjs.org/@fontsource/dm-mono/-/dm-mono-6.0.0.tgz`. The download works (verified). SHA-256 of the package:
`09e9f9fcdab4c988fe66eac42359f44f0683da01bad9046a9c26d38d9fe165d1`.

Copy to `wwwroot/fonts/dm-mono/`:

| File in the package | Name |
|---|---|
| `files/dm-mono-latin-400-normal.woff2`, `files/dm-mono-latin-500-normal.woff2` | the same |
| `files/dm-mono-latin-ext-400-normal.woff2`, `files/dm-mono-latin-ext-500-normal.woff2` | the same |
| `LICENSE` (SIL OFL 1.1) | `OFL.txt` |

Four `@font-face` in `app.css`, like the ones of DM Sans, with `format("woff2")` and the `unicode-range` of `400.css` and `500.css` in the
package. Keep the order of the package, `latin-ext` before `latin`: both ranges have the space, and the last one wins.

## Code

`ThemeCatalog.cs`: each palette loses `Secondary*`, `Tertiary*` and `Drawer*`, and gains the four values above. `DarkDrawer` goes away.

```csharp
// Before the themes: static members are initialized in order.
private static readonly Typography Typography = new() {
    Default = new DefaultTypography { FontFamily = FontFamily, FontSize = ".9375rem", LineHeight = "1.5", LetterSpacing = "0" },
    H3 = Font<H3Typography>("2rem", "1.2", "600", "-.01em"),
    …
    Caption = Font<CaptionTypography>(".8125rem")
};

private static MudTheme Create(PaletteLight light, PaletteDark dark) {
    SetSharedRoles(light, highlight: "#ffe2ad", highlightText: "#1f2a2e", error: "#b3261e", errorText: "#ffffff");
    SetSharedRoles(dark, highlight: "#6d4713", highlightText: "#fff3df", error: "#ff9c93", errorText: "#1b1b1b");

    return new MudTheme { PaletteLight = light, PaletteDark = dark, Typography = Typography };
}

// Sets the roles that are the same in every theme, or that repeat another role.
private static void SetSharedRoles(Palette palette, string highlight, string highlightText, string error, string errorText) {
    palette.Secondary = palette.TextSecondary; // Color.Secondary is the secondary text
    palette.SecondaryContrastText = palette.Surface;
    palette.Tertiary = highlight;
    palette.TertiaryContrastText = highlightText;
    palette.Error = error;
    palette.ErrorContrastText = errorText;
    palette.DrawerBackground = palette.Surface;
    palette.DrawerText = palette.TextPrimary;
    palette.DrawerIcon = palette.Primary;
    palette.Divider = palette.LinesDefault;
    palette.TableLines = palette.LinesDefault;
}

private static T Font<T>(string size, string lineHeight = "1.5", string weight = "400", string letterSpacing = "0")
    where T : BaseTypography, new() {
    return new T { FontSize = size, LineHeight = lineHeight, FontWeight = weight, LetterSpacing = letterSpacing, TextTransform = "none" };
}
```

`wwwroot/app.css`, plus the four `@font-face`:

```css
/* Roles of the design without a name in MudBlazor. ThemeCatalog sets them in the slots below. */
:root {
    --app-accent-soft: var(--mud-palette-primary-lighten);
    --app-highlight: var(--mud-palette-tertiary);
    --app-highlight-text: var(--mud-palette-tertiary-text);
}

/* No padding: it would move the text around the word. */
mark { border-radius: 2px; background-color: var(--app-highlight); color: var(--app-highlight-text); }

.mono { font-family: "DM Mono", Consolas, monospace; font-size: .8125rem; }
```

`Document.razor.css`: the rule `mark` and its comment go away, and `.sheet` gets `font-size: 1rem`.

```css
mark[aria-current] { scroll-margin-inline: 48px; outline: 2px solid var(--mud-palette-primary); outline-offset: 1px; }
```

`MainLayout.razor`, on `MudDrawer`: `Style="border-inline-end: 1px solid var(--mud-palette-lines-default);"`.

## Developer tasks (build order)

1. **`ThemeCatalogTests`**: the new pairs, below. (AC: contrast)
2. **`ThemeCatalog`**: colors, then typography. (AC: five themes, roles, font sizes)
3. **DM Mono**: files, license, `@font-face`, class `mono`, and its test. (AC: DM Mono)
4. **CSS and menu**: aliases, `mark`, `Document.razor.css`, line of the menu. (AC: menu, highlight)
5. **Check by hand**, below. (AC: current pages)

## Test strategy

- `AssertReadable` also covers, at 4.5: `TextSecondary` on `Surface`; `Primary` on `Surface`; `Primary`, `TextPrimary` and `TextSecondary` on
  `PrimaryLighten`; `PrimaryContrastText` on `PrimaryDarken`; `Error` on `Surface` and `Background`; `ErrorContrastText` on `Error`. The pair
  `TertiaryContrastText` on `Tertiary` is already there and is now the highlight.
- At 3 (WCAG 1.4.11): `LinesInputs` on `Surface` and `Background`, and `Primary` on `Tertiary`, the outline of the current match.
- `PageRoutingTests`: add `/fonts/dm-mono/dm-mono-latin-400-normal.woff2` and `/fonts/dm-mono/OFL.txt` to the static files.
- The tests of keys, order, default and unknown key do not change.

**In a browser**, with a separate data directory, in the five themes, light and dark:

1. Search with results, in a list and by collection; document with matches; collections, with the dialogs; settings. All readable.
2. The menu has the color of the surface and the line, open and closed.
3. In a document, "Próxima" moves the outline, and all matches have the highlight color.
4. A field with an error, in the dialog of a collection, is in the danger color.
5. With `class="mono"` put on an element in the developer tools, the font is DM Mono and comes from `127.0.0.1` or `localhost`.
6. A theme chosen before this change is still the one in use.

## What the prototype showed (verified)

- Build without warnings, and the 442 existing tests pass.
- Search and document in the ten combinations, and collections, dialogs and settings in Raw Sienna, light and dark: readable, nothing out of place.
- Sizes and weights reach the page as in the table; the aliases follow the theme and mode; DM Mono loads, also for `Ł` and `ő`.

## For the later tickets

- Selected item: background `var(--app-accent-soft)`, text `var(--mud-palette-primary)`. The menu of today keeps the gray of MudBlazor: #96
  replaces it.
- The snippets of the search page keep the words in bold until #98 uses `<mark>`.

## Accepted behaviour

- The current match now differs from the others by the outline only, as in the design. Before, it was also orange.
- The titles of today's dialogs are 17 px, not 20, until #102.
- Olive, turquoise and the other secondary colors of the palettes are no longer in the pages.

No ADR needed: no new library, no database change, and the same structure as today.
