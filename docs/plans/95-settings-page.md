# #95 – Settings page – plan

Ticket: [#95](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/95) (epic #93 "UI redesign") ·
Stack: .NET 11, Blazor Server + MudBlazor 9.16 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (the design is the spec, and the texts are below) · ADR: none.

## Goal

The settings page gets the new look and the choice of theme and of light or dark mode. The top bar keeps its controls until #96.
Out of scope: a way back to "follow Windows", which the owner accepted.

"Verified" means tried in headless Edge with a prototype of this plan, in a copy of the solution.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Where the theme lives | A component around the router, `AppearanceProvider`, with the `MudThemeProvider` and the state. It gives itself as a cascading value, so a change renders the layout and the page. #96 only deletes the controls of the top bar; the layout of #97 gets the theme without any code. | A scoped service with an event: each layout and page subscribes and unsubscribes, and each layout repeats the `MudThemeProvider` and the question to Windows. |
| Follow Windows | `ObserveSystemDarkModeChange` is on only until the user chooses. Today it is always on, so a change in Windows also changes a mode that the user chose. | Leave it: against "until the user chooses". |
| Number | `MudTextField` of text with `InputType.Number`, read with `int.TryParse`. | `MudNumericField`: with `Min` and `Max` it changes 99 to 50 without a message. |
| Warning | Compares the number with the **saved searches**, not with the saved number. With 6 searches, going from 10 to 8 erases nothing and warns nothing. | As in the design, which warns for any lower number. |
| Choices | `MudButton` with `aria-pressed` in a `role="group"`, as the search page does, with a small CSS class `options`. | `MudToggleGroup`: its items are announced as check boxes, and its columns of equal width do not wrap. |
| Names | "Modo" for light or dark and "Tema" for the five themes, the words of the ticket. The design has "Tema" and "Cor de destaque", but a theme changes more than the accent. | The words of the design. |
| Page title and card | `MudText Typo="Typo.h4" HtmlTag="h1"` and `MudPaper Outlined="true" Class="rounded-lg"`. #100 and #102 use the same, without a component of our own. | Components for the title and for the card. |

## Code

`Components/Layout/AppearanceProvider.razor` (new). The code comes from `MainLayout`, which loses it:

```razor
@inject UiPreferencesStore PreferencesStore

@* Around the router, so that every layout and page has the same theme and mode, and can change them. *@
<MudThemeProvider @ref="_themeProvider" Theme="Theme.Theme" @bind-IsDarkMode="IsDarkMode" ObserveSystemDarkModeChange="_followsWindows" />
<CascadingValue Value="this">
    @ChildContent
</CascadingValue>
```

```csharp
[Parameter, EditorRequired]
public required RenderFragment ChildContent { get; set; }

public AppTheme Theme { get; private set; } = ThemeCatalog.Default;
public bool IsDarkMode { get; private set; }

public void SetTheme(AppTheme theme);       // applies, saves, StateHasChanged
public void SetDarkMode(bool isDarkMode);   // the same, and _followsWindows = false
```

- `OnInitialized` and `OnAfterRenderAsync` are the ones of `MainLayout`, with `_followsWindows` in place of `_followSystemDarkMode`.
- The `CascadingValue` must not be `IsFixed`: the value is always the same object, and only without it do the layout and the page render again.
- `Routes.razor`: `<AppearanceProvider>` around `<Router>`.
- `MainLayout.razor`: no `MudThemeProvider`, store or theme state. It has `[CascadingParameter] private AppearanceProvider Appearance`, and
  the top bar uses `Appearance.IsDarkMode`, `Appearance.Theme`, `SetDarkMode(!…)` and `SetTheme(theme)`. The providers of popovers, dialogs and
  snackbars stay.

`Settings.razor`, from top to bottom:

- `<div class="settings">`, the title, two `<section>` with an `h2` (`Typo.h6`) and a card, and the version (`Typo.body2`, secondary color).
- Each setting is a row: on the left its name in bold and a description in the secondary color; on the right the control. In "Aparência" a
  `MudDivider` is between the two rows.
- The number is in a `<form>`, so Enter saves. Its name is a `<label for="latest-searches">`. A `<div id="latest-searches-help">` holds the
  description and the message, which is in a `<div role="status">` that is always on the page.

```razor
@* Not MudNumericField: it changes 99 to 50 without a word. *@
<MudTextField T="string" InputId="latest-searches" @bind-Value="_text" Immediate="true" InputType="InputType.Number"
              min="0" max="@UiPreferences.LatestSearchesLimit" aria-describedby="latest-searches-help" Error="Number is null"
              Variant="Variant.Outlined" Margin="Margin.Dense" Style="width: 96px;" />
```

```csharp
private UiPreferences _saved = null!;   // read in OnInitialized, and set again by Save
private string? _text;

// Null when the text is not a number that can be saved.
private int? Number => int.TryParse(_text, out var number) && number is >= 0 and <= UiPreferences.LatestSearchesLimit ? number : null;

private bool CanSave => Number is { } number && number != _saved.MaxLatestSearches;

private LocalizedString? Notice => Number switch {
    null => L["Settings_LatestSearchesInvalid", UiPreferences.LatestSearchesLimit],
    { } number when number >= _saved.LatestSearches.Count => null,
    0 => L["Settings_LatestSearchesEraseAll"],
    1 => L["Settings_LatestSearchesKeepOne"],
    { } number => L["Settings_LatestSearchesKeep", number]
};
```

`Save` returns when `CanSave` is false (Enter can arrive before the button is disabled), and keeps the snackbar "Configurações salvas."

`Settings.razor.css`: `.settings` (column, gap 32px, `max-width: 840px`, centered), the row (flex, wraps, gap 12px 40px, padding 20px 24px, left
side `flex: 1 1 340px`), the message (padding 10px 14px, radius 6px, `--app-highlight` and `--app-highlight-text`) and the color sample (14px circle,
`AppTheme.Swatch`).

`app.css`, global because #98 and #99 also have choices:

```css
/* A choice of one among a few buttons; aria-pressed marks the selected one. */
.options { display: flex; flex-wrap: wrap; gap: 4px; padding: 3px; border: 1px solid var(--mud-palette-lines-inputs); border-radius: 8px; }
.options .mud-button-root { min-height: 44px; padding: 0 11px; border-radius: 5px; color: var(--mud-palette-text-secondary); font-weight: 500; }
.options .mud-button-root[aria-pressed="true"] { background-color: var(--app-accent-soft); color: var(--mud-palette-primary); font-weight: 600; }
.options .mud-button-root:focus-visible { outline: 2px solid var(--mud-palette-primary); outline-offset: 1px; }
```

The padding is 11px, not the 14px of the design, so that the five themes fit in one line. They wrap in a narrow window.

## Texts (`Strings.resx`)

| Key | Text |
|---|---|
| `Settings_Search` | Pesquisa |
| `Settings_LatestSearches` (changed) | Pesquisas recentes guardadas |
| `Settings_LatestSearchesHelp` (changed) | De 0 a {0}. Só entram as pesquisas que encontraram documentos. Com 0, nenhuma é guardada. |
| `Settings_LatestSearchesInvalid` | Digite um número inteiro de 0 a {0}. |
| `Settings_LatestSearchesKeep` | Ao salvar, ficam só as {0} mais recentes. O resto é apagado. |
| `Settings_LatestSearchesKeepOne` | Ao salvar, fica só a mais recente. O resto é apagado. |
| `Settings_LatestSearchesEraseAll` | Ao salvar, todas as pesquisas recentes são apagadas. |
| `Settings_Appearance` | Aparência |
| `Settings_Mode`, `Settings_ModeHelp` | Modo · Vale assim que você escolhe. |
| `Settings_ModeLight`, `Settings_ModeDark` | Claro · Escuro |
| `Settings_Theme`, `Settings_ThemeHelp` | Tema · Muda as cores de todas as páginas. |
| `Settings_Version` | InfoPhoenix, versão {0} |

Goes away: `Settings_Description`. Stay: `Settings_Title`, `Settings_Saved`, `Common_Save`, `Theme_*`, and the `Layout_*` keys, which #96 removes with the
top bar.

## Developer tasks (build order)

1. **`AppearanceProvider`**, `Routes` and `MainLayout`. The top bar works as before. (AC: applies at once, follows Windows)
2. **Texts and `PageRoutingTests`**, below. (AC: pt-BR)
3. **`Settings.razor`** with its CSS, and `.options` in `app.css`. (AC: number, warning, choices, version, keyboard)
4. **Check by hand**, below.

## Test strategy

- `PageRoutingTests.WhenRequestingInteractivePage_ThenItIsNotPrerendered` looks for the text that goes away: use "Pesquisas recentes guardadas".
- The existing tests already cover the keys in Razor, the names of the themes, and what `SetMaxLatestSearches` erases. The project has no
  component tests, so the page is checked in the browser.

**In a browser**, with a separate data directory and 6 saved searches:

1. 8 and 6: no warning. 5, 1 and 0: a warning with how many stay. 99, 12,5, -5 and empty: the message, with "Salvar" disabled. 10, the saved number: disabled.
2. Enter saves 2: only two searches are left in `ui-preferences.json`, and "Salvar" is disabled. Enter with 99 saves nothing.
3. Without a choice, the page follows Windows, also when Windows changes with the page open. After a choice, it does not follow anymore.
4. A choice changes the top bar, the menu and the page at once, and is in the file. A choice in the top bar changes the page. A number not saved yet stays.
5. Only with the keyboard: Tab goes to each option with a visible focus, Enter and Space choose, and the focus stays on the option.
6. The accessibility tree has the groups "Modo" and "Tema" with one pressed button each, and the number with its name and description.
7. The five themes, light and dark, at 1280 and 480 px. The search, collections, document, error and "not found" pages have the right theme.

## What the prototype showed (verified)

- Items 1 to 6 as described. From item 7, only the collections, document, error and "not found" pages, in Warm Concrete, dark, and 480 px in Raw Sienna, dark. The build has no warnings and the 457 tests of the Web pass.
- The default selector of the shared browser harness (`h4`) does not find the title of this page, now an `h1`.
- The warning moves the rest of the page down: a check script must wait for it before the next click.

## Accepted behaviour

- A choice reaches another tab that is already open only after a reload, as today.
- The title is now an `h1`, so it gets the focus when the menu opens the page, and screen readers announce it (`FocusOnNavigate` in `Routes`).

No ADR needed: no new library, no database change, and the same structure as today.
