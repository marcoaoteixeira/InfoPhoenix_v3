# #100 – Search page before the first search – plan

Ticket: [#100](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/100) (epic #93 "UI redesign") ·
Stack: .NET 11, Blazor Server + MudBlazor 9.16 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (the design is the spec, and the texts are below) · ADR: none.

## Goal

The new look of the page before the first search, with "Pesquisas recentes", and a way back to it. Out of scope: advanced search and
sentence (#101). "Verified" means tried in headless Edge with a prototype of this plan, in a copy of the solution.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Way back | A new `SearchPage.razor` has the route `/` and shows `<Home @key="_visit" />`. `LocationChanged` also comes for a click on a link to the same address, and gives a new key: Blazor creates a new `Home`. Box, focus, results and saved searches start again without code for each, and the answer of a search or document still loading goes to the old one. Menu and logo do not change (verified). | Reset each field in `Home`: about ten, more with #101, and a check after each `await`. `ForceLoad` on the links: loads the whole application again. |
| `h1` | "Pesquisar documentos", always on the page. With the results it has the class `mud-sr-only`, so that the `h2` of groups and document have a title above them. | Remove it: no title for a screen reader. |
| Focus | `Routes.razor` does not change. Coming from another page, `FocusOnNavigate` focuses the `h1` and right after it `AutoFocus` focuses the box, in this order (verified). A new key does not run `FocusOnNavigate`. | Another selector in `Routes.razor`. |
| Box | The same `MudTextField`: `Margin.Normal` (56 px) before, `Margin.Dense` (40 px) with the results. The button follows. | – |
| Help | A text of its own under the form, linked with `aria-describedby`. In a narrow window the button goes below the box, and both have the whole width. | `HelperText`: only as wide as the box, six lines at 500 px. |
| Recent search | A native button that covers its `li`, so the styles of the results apply. A long search wraps and is shown whole. | Cut with "…": two long searches could look the same. |
| Click on it | Text, then focus in the box (the button goes away with the list), then the search. The render comes before the focus, because `MudTextField` does not take a new text while it has the focus. | – |
| Datalist | Only with the results, where it is the only list. Before, it would cover the same list below the box. | Always. |
| Order | Already newest first in `UiPreferences`. The new `Home` reads it, so a search just made is at the top. With the setting at 0 the list is empty, and there is no section. | – |
| No word to search for | As #98: the page changes to the results, with the message under the box, which keeps text and focus. One rule for every answer. | Stay on this page: a second place for messages. |

## Code

The whole prototype is in `.claude/state/work/100/architect-prototype.patch` (applies to this branch); it can be the starting point.

```razor
@page "/"
@using Microsoft.AspNetCore.Components.Routing
@inject NavigationManager Navigation
@implements IDisposable

<Home @key="_visit" />

@code {
    private object _visit = new();

    protected override void OnInitialized() => Navigation.LocationChanged += OnLocationChanged;

    private void OnLocationChanged(object? sender, LocationChangedEventArgs e) {
        _visit = new object();
        StateHasChanged();
    }

    public void Dispose() => Navigation.LocationChanged -= OnLocationChanged;
}
```

**`Home.razor`** loses `@page`. Order: `h1` (`Typo.h3`), description (`Typo.subtitle1`), form, help (`Typo.body2`) or datalist, recent searches, `.body` as today.

```razor
<section class="recent" aria-labelledby="recent-searches">
    <MudText id="recent-searches" Typo="Typo.subtitle2" HtmlTag="h2">@L["Search_Recent"]</MudText>
    <ul> <li><button type="button" class="mono" @onclick="() => SearchAgainAsync(search)">@search</button></li> … </ul>
</section>
```

```csharp
private async Task SearchAgainAsync(string search) {
    if (_searching) {
        return;
    }

    _text = search;
    StateHasChanged(); // before the focus: a box with the focus does not take a new text
    await _box!.FocusAsync(); // the button goes away with the list
    await SearchAsync();
}
```

**`Home.razor.css`**: `.search:not(.searched)` is 760 px wide, centered, with `margin-top: min(8vh, 64px)`; its form wraps (box `flex: 999 1 320px`,
button `flex-grow: 1`, so that a button alone on its line has the whole width; the check showed that the prototype kept it at 151 px).
The rules of `li a` also apply to `li button`. The searches are `.mono` at 14 px.

## Texts (`Strings.resx`)

| Key | Text |
|---|---|
| `Search_Heading` (new) | Pesquisar documentos |
| `Search_Recent` (new) | Pesquisas recentes |
| `Search_Description` (changed) | Encontra, em todas as coleções, os documentos com qualquer um dos termos. Os que têm mais termos vêm primeiro. |
| `Search_Help` (changed) | Use aspas para uma expressão ("casa de praia"), % no lugar de qualquer parte de uma palavra (contrat%, %ilha) e - antes de um termo para deixá-lo de fora (-garagem). |

None goes away: `Search_Title` ("Pesquisa") stays as the title of the browser tab.

## Developer tasks (build order)

1. **Texts.** (AC: help, pt-BR)
2. **`SearchPage.razor`**, and `Home.razor` without the route. (AC: "Pesquisa" brings it back)
3. **`Home.razor`** and its CSS. (AC: the others)
4. **Check in the browser**, below.

## Test strategy

No new unit test: order, limit and setting of the saved searches are already covered in `UiPreferencesStoreTests`. The existing 458 pass.

**`..\99\check.js`** passes with these changes only (verified, 0 failed; done in `.claude/state/work/100/architect-check.js`; the harness does not change):

- S1, "title and help gone": the `h1` is 1 px wide, there is no `.recent` or `#search-help`, and the text to look for is "Use aspas".
- S12, "latest searches": before a search, `.recent button` has them in order and the box has no `list`; after one, the datalist has them.

**In a browser** (`architect-ui.js`, same folder, does 1 to 7, except the setting and "Configurações"):

1. Nothing saved, and the setting changed to 0: no section, focus in the box.
2. Menu and logo with results, with text only typed, twice in a row, and while a search or a large document is loading: empty box with the focus, no message.
3. From "Coleções" and "Configurações": focus in the box.
4. A recent search with the mouse, with Tab and Enter, and after typing something else: text, focus, results, and first in the list on the way back.
5. "de": message with the results layout.
6. 1180, 899 and 500 px; 1000 x 300 px; a search of 200 characters. Five themes, light and dark.
7. After a way back, the panel still follows the 900 px.
8. A screen reader, not tried yet: on arrival it may start to say the title before the box.

## For #101

- The sentence goes under the form, in both layouts, and "Pesquisa avançada" after it. The help text can then go away or move into the fields.
- The sentence of a recent search goes in its `li`, next to the button. The button covers the whole item.
- A field that writes in the box works as `SearchAgainAsync` does: the box must not have the focus when it gets the text.

## Accepted behaviour

- Each click on "Pesquisa" adds an entry to the browser history, and going back to the results shows the empty page.
- A search left while still running is saved, but only appears in the list on the next visit.

No ADR needed: no new library, no database change, and the same structure as today.
