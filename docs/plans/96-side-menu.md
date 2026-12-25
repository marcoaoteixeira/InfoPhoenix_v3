# #96 – Side menu that collapses to icons – plan

Ticket: [#96](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/96) (epic #93 "UI redesign") ·
Stack: .NET 11, Blazor Server + MudBlazor 9.16 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (the design is the spec, and the texts are below) · ADR: none.

## Goal

The side menu of the design replaces the top bar and the drawer. Theme, mode and version are only in the settings page.
Out of scope: the document page without a menu (#97) and the new look of the pages.

"Verified" means tried in headless Edge with a prototype of this plan, in a copy of the solution.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Drawer | `MudDrawer` Mini with `Breakpoint.Xs`: no window is below it, so it never hides. | `None` and `Always`: MudBlazor closes or opens the drawer at the first load and at each resize, and the saved state is lost. |
| Below 1180 px | Only CSS: in a narrow window the variable with the open width gets the collapsed width. The state in C# does not change, so a larger window shows it again. No flash, because no JavaScript is involved. | The viewport service of MudBlazor: it answers after the first render (flash), and has no breakpoint at 1180. |
| Labels | A container query on the width of the menu hides them. One rule covers both cases, collapsed and narrow window. | The rules of MudBlazor, which only know the collapsed state, plus a copy for the narrow window. |
| Tooltips | `MudTooltip`, always there. While the menu is open as saved, a CSS class hides them in a wide window. | `title`, as in the design: it also shows when the menu is open, and never with the keyboard. |
| Current page | Soft accent, weight 600, and the line of `Bordered`, which is the mark that is not only color. `NavLink` already sets `aria-current="page"`. | Only the colors of the design. |
| Button | The name changes: "Recolher menu" and "Expandir menu", without `aria-expanded`. | The same name in both states, as in the design. |
| Space of the top bar | `Class="pt-0"` on `MudMainContent`, and the default `ClipMode` (`Never`) on the drawer. | `AppbarHeight` of the theme: one more thing in the catalog. |
| `MudContainer` | Stays in the layout. A page that fills the window opts out in `app.css`, as the document page does with `:has(.document)`. #98 adds its class to that rule. | A container in each page now: changes all the pages for one of them. |

## Code

`Theming/UiPreferences.cs`: `public bool IsMenuCollapsed { get; set; }`, "Whether the user collapsed the side menu, which then shows only icons."

`Components/Layout/SideMenu.razor` (new, replaces `NavMenu.razor`):

```razor
@* Breakpoint.Xs: no window is below it, so the menu never hides. With None or Always, MudBlazor closes or opens it by itself.
   In a narrow window only the CSS changes (app.css), and the state stays as saved. *@
<MudDrawer Open="!_collapsed" Variant="DrawerVariant.Mini" Breakpoint="Breakpoint.Xs" Width="232px" MiniWidth="68px" Elevation="0"
           Style="border-inline-end: 1px solid var(--mud-palette-lines-default);">
    <div class="menu">
        <MudTooltip Text="InfoPhoenix" Placement="Placement.Right" Inline="false" Class="@TooltipClass">
            <a href="" class="brand">
                <img src="@Assets["img/logo.png"]" alt="" width="32" height="32" />
                <MudText Typo="Typo.h6" HtmlTag="span" Class="menu-label">InfoPhoenix</MudText>
            </a>
        </MudTooltip>
        <MudNavMenu Bordered="true" aria-label="@L["Nav_Main"]">
            @* The three links of NavMenu.razor, each with IconColor="Color.Inherit" and inside a MudTooltip like the one above. *@
        </MudNavMenu>
        <div class="toggle">
            <MudTooltip Text="@ToggleText" Placement="Placement.Right" Inline="false" Class="@TooltipClass">
                <MudButton FullWidth="true" Color="Color.Secondary" StartIcon="@ToggleIcon" OnClick="Toggle">
                    <span class="menu-label">@ToggleText</span>
                </MudButton>
            </MudTooltip>
        </div>
    </div>
</MudDrawer>
```

- `_collapsed` is read in `OnInitialized` (synchronous, no flash). `Toggle` changes it and saves it with `PreferencesStore.Update`.
- `ToggleIcon`: `KeyboardDoubleArrowLeft` when open, `KeyboardDoubleArrowRight` when collapsed (`Icons.Material.Filled`).
- `TooltipClass => _collapsed ? null : "narrow-window-only"`.

`SideMenu.razor.css`:

```css
/* A container, so that the labels follow the width of the menu: collapsed by the user, or in a narrow window. */
.menu { container-type: inline-size; display: flex; flex-direction: column; gap: 24px; height: 100%; padding: 16px 12px; }

.brand { display: flex; align-items: center; gap: 10px; min-height: 44px; padding: 0 6px; border-radius: 6px; color: inherit; }

/* The links and the button look the same. The icon is in the middle of the collapsed menu. */
.menu ::deep :is(.mud-nav-link, .mud-button-root) {
    justify-content: flex-start; min-width: 0; min-height: 44px; margin: 0; padding: 0 10px; border-radius: 6px; white-space: nowrap;
}

.menu ::deep .mud-nav-link.active { background-color: var(--app-accent-soft) !important; font-weight: 600 !important; }

.toggle { margin-top: auto; }
.toggle ::deep .mud-button-root { font-weight: 400; }
.toggle ::deep .mud-button-icon-start { margin: 0 14px 0 2px; }

/* Out of sight, but still the name for screen readers. */
@container (width < 150px) {
    .menu ::deep :is(.menu-label, .mud-nav-link-text) { position: absolute; width: 1px; height: 1px; overflow: hidden; clip-path: inset(50%); }
}

@media (width < 1180px) { .toggle { display: none; } }
```

`app.css`, global because it also reaches the content, the popovers and every button:

```css
/* MudBlazor marks the keyboard focus only with a slightly different background. */
.mud-button-root:focus-visible, .mud-nav-link:focus-visible, .brand:focus-visible {
    outline: 2px solid var(--mud-palette-primary); outline-offset: 2px;
}

/* In a narrow window the menu shows only icons, also when it is open as saved. */
@media (width < 1180px) { .mud-layout > * { --mud-drawer-width-left: var(--mud-drawer-width-mini-left); } }
@media (width >= 1180px) { .narrow-window-only { display: none !important; } }
```

The focus rule of `.options`, with an offset of 1px, stays: 2px would touch the border of the group.

`MainLayout.razor`: the three providers, `<MudLayout>` with `<SideMenu />` and `<MudMainContent Class="pt-0">` around the same `MudContainer`,
and `blazor-error-ui`. No `@code`.

`MainLayout.razor.css`: goes away. MudBlazor already styles `#blazor-error-ui`, with a `z-index` above the menu. The rules of our file
overrode only the background, and the message was white on light yellow in light mode.

`ThemeCatalog.cs`: `AppbarBackground` and `AppbarText` go away from the ten palettes. Nothing uses them anymore.

## Texts (`Strings.resx`)

| Key | Text |
|---|---|
| `Layout_CollapseMenu` (new) | Recolher menu |
| `Layout_ExpandMenu` (new) | Expandir menu |
| `Nav_Main` (new) | Principal |

Go away: `Layout_ToggleMenu`, `Layout_ToggleDarkMode`, `Layout_SwitchToLight`, `Layout_SwitchToDark`, `Layout_ChooseTheme`, `Layout_Version`.
Stay: `Nav_Search`, `Nav_Collections`, `Nav_Settings`, `Layout_UnhandledError`, `Layout_Reload`, `Theme_*`. "InfoPhoenix" is a name, as today.

## Developer tasks (build order)

1. **Preference** `IsMenuCollapsed` and its tests. (AC: same after a reload and a restart)
2. **`SideMenu`** with its CSS, the texts, `MainLayout` without its CSS file, and the two width rules in `app.css`. (AC: all of the menu, narrow window, pages)
3. **What the top bar leaves behind**: keys, `NavMenu.razor`, app bar colors, and their tests. (AC: version, theme and mode only in settings)
4. **Focus rule** in `app.css`.
5. **Check by hand**, below.

## Test strategy

- `UiPreferencesStoreTests`: false when nothing was saved; kept when another field changes (add it to `WhenUpdatingOneField_…`).
- `StringsTests.WhenRenderingVersionCaption_…`: use `Settings_Version`.
- `ThemeCatalogTests.AssertReadable`: the line of the app bar goes away. The pairs of the menu are already there.

**In a browser**, with a separate data directory:

1. 1280 px: open is 232 px and collapsed is 68 px, and the content starts where the menu ends. The state is in `ui-preferences.json`, and is the
   same after a reload and after the Web restarts, without a frame of the other width.
2. 1179 px with the saved state open: 68 px, no button, tooltips. 1180 px: 232 px, button, no tooltips. The file does not change.
3. 400 px: the menu is there, also after a click on a link.
4. Collapsed: a tooltip on each icon, with the mouse and with Tab. The accessibility tree has the four names, and the current page.
5. Only with the keyboard: Tab shows the outline on the logo, links, button and "Salvar". Enter on the button collapses, and the focus stays.
6. Search, collections, document (fills the window, one scroll bar), "not found" and error pages, at 1280 and 700 px.
7. The five themes, light and dark: the current item is easy to see, open and collapsed.

## What the prototype showed (verified)

- Items 1 to 6. Not tried: the restart of the Web, the tooltip and the focus outline of the logo, and at 700 px any page but the document.
- From item 7, only Raw Sienna, light and dark.
- The build has no warnings, `@container` works in a `.razor.css`, and the 457 tests of the Web pass.
- After a resize across 1180 px the width takes 225 ms to change: a check script must wait for it.

## Accepted behaviour

- The error page has no circuit, so "Recolher menu" does nothing there, as the buttons of the top bar today.
- On the document page no item of the menu is current, as today.
- In a very narrow window the content has 68 px less than today, because the menu stays. At 400 px the row of a collection
  does not fit in it: #102 redesigns that page and asks for a narrow window that works.

No ADR needed: no new library, no database change, and the same structure as today.
