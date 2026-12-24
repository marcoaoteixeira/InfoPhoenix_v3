# #55 – Latest searches in the search box – plan

Ticket: [#55](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/55) (epic #48 "Search the index", D3, D19, D20, F14, F15) ·
Stack: .NET 11, Blazor Server + MudBlazor 9.16 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (a native list on an existing field, and one field on "Configurações") · ADR: none.

## Goal

The search box offers the latest searches that had results. How many is changed in "Configurações": 10 by default, from 0 to 50.
Out of scope: a button to clear the list (D20).

"Verified" means tried in a copy of the solution, in Chrome, or read in the source of MudBlazor 9.16.0 or Chromium, as noted.

## API

```csharp
// Theming/UiPreferences.cs – new members
public const int LatestSearchesLimit = 50;

public int MaxLatestSearches { get; set; } = 10;
public IReadOnlyList<string> LatestSearches { get; set; } = [];   // newest first

public void AddLatestSearch(string text);        // trims, removes the repetition, puts it first, keeps MaxLatestSearches
public void SetMaxLatestSearches(int max);       // sets the number and keeps only the newest
```

Both methods only change the object. The pages call them inside `UiPreferencesStore.Update`, which does not change. A file without the new
properties gets the defaults (verified).

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Where to store | `ui-preferences.json`, both the searches and the number. At most 50 texts of 200 characters. It survives a restart, and failures are already logged and ignored. | SQLite: a table and a migration for a short list. It would also put the searches in the database backups. |
| Several tabs | No lock, as today. `Update` reads the file again, so a tab adds to what the others saved, and an old tab does not bring erased searches back. Only two saves in the same instant could lose one. | A lock: protects one user from clicking in two tabs in the same millisecond. |
| Repetition | Same text without outer spaces, ignoring case (F15), with `OrdinalIgnoreCase`. The newest spelling is kept. Accents and inner spaces count as different. | Comparing the parsed search: hides texts that look different to the user. |
| How to offer | Native `<datalist>`, linked by `list` on the existing `MudTextField`. | `MudAutocomplete`: while its list is open, it takes Enter to pick an item, so Enter does not search; when closed, Enter also opens the list (verified in its source). A `MudMenu` next to the box: one more control, and outside the box. |
| When to save the number | With "Salvar". A lower number erases searches, so it must not happen while the user is still changing it. | Saving on each change: going from 10 to 20 with the arrow keys is safe, but one step too low erases. |

### What the native list does

| Behaviour | Checked |
|---|---|
| `list` and `autocomplete` reach the `<input>`, and `type="search"` accepts them | Chrome |
| The field becomes a `combobox` with a `listbox` for screen readers, and keeps its label and help text | Chrome, accessibility tree |
| Enter with typed text searches, once | Chrome |
| Choosing sets the value and fires `input` and `change`, which is what `@bind-Value` listens to. Nothing submits the form. | Chromium source |
| Typing shows only the searches that contain the words typed, in the order of the page | Chromium source |
| Opening the list with the mouse or the arrow, choosing in it, and Escape | **By hand**: the list is drawn by the browser, and could not be driven in the experiment |

`autocomplete="off"` keeps the browser's own history of the field from mixing with the list.

## Pages

**`Home.razor`**

```razor
<MudTextField … list="latest-searches" autocomplete="off" />
<datalist id="latest-searches">
    @foreach (var search in _latestSearches) {
        <option value="@search"></option>
    }
</datalist>
```

- `OnInitialized` reads the preferences once, for `_grouped` and `_latestSearches`.
- In `SearchAsync`, after the message is set, and only when `_results.Count > 0`:

  ```csharp
  PreferencesStore.Update(preferences => {
      preferences.AddLatestSearch(text);
      _latestSearches = preferences.LatestSearches;
  });
  ```

**`Settings.razor`**: below the description, a form with the number and "Salvar".

```razor
<form @onsubmit="Save" novalidate>
    <MudNumericField T="int?" @ref="_field" @bind-Value="_maxLatestSearches" Min="0" Max="UiPreferences.LatestSearchesLimit"
                     Required="true" Label=… HelperText=… RequiredError=… />
    <MudButton ButtonType="ButtonType.Submit" …>@L["Common_Save"]</MudButton>
</form>
```

- `int?`, not `int`: an empty field must be an error, not 0, which would erase the searches. When the value is null, `Save` calls
  `_field.ValidateAsync()` and returns. Without that call, Enter shows no error until the field loses the focus.
- `novalidate`: otherwise the browser also shows its own message, which does not come from `Strings.resx`.
- Out of range: `MudNumericField` changes the value to the nearest limit before `Save` runs (verified: 60 and Enter saves 50, and the field
  shows 50). An empty field shows the error and is not saved (verified, with the call above). The mouse wheel does not change the value
  (verified).
- `Save` calls `SetMaxLatestSearches` and shows `Settings_Saved` in a snackbar, as "Coleções" does.

`Strings.resx` (`{0}` is `LatestSearchesLimit`):

| Key | Text |
|---|---|
| `Settings_Description` (changed) | `Configurações do aplicativo.` |
| `Settings_LatestSearches` (new) | `Número de pesquisas recentes` |
| `Settings_LatestSearchesHelp` (new) | `De 0 a {0}. São as últimas pesquisas que encontraram documentos, oferecidas no campo de pesquisa. Ao diminuir o número, as mais antigas são apagadas. Com 0, nenhuma é guardada.` |
| `Settings_LatestSearchesRequired` (new) | `Digite um número de 0 a {0}.` |
| `Settings_Saved` (new) | `Configurações salvas.` |

## Search text and the logs (AC7)

- **No new log message**, and the text is never a parameter of one.
- **Preferences file:** the two warnings have the path and the exception. The `JsonException` of a damaged file has the position and at most
  one character, never the text (verified with seven kinds of damage).
- **EF Core:** the text never reaches the database. The queries of a search have only document ids.
- **Search failure:** as in #30. The query is built in code, without Lucene's parser, whose errors quote the text.

The searches are in plain text in the user's own data folder, next to the index with the text of the documents.

## Developer tasks (build order)

1. **`UiPreferences`**: the members above, with their tests. (AC2, AC4, AC5, AC6)
2. **`Strings.resx`**. (AC8)
3. **`Home.razor`**: the list, and saving after a search with results. (AC1, AC2, AC3)
4. **`Settings.razor`**. (AC5, AC6)
5. **Test of the logs**. (AC7)
6. **Check by hand**, below.

## Test strategy

In `UiPreferencesStoreTests`, through `Update` and a new store, so the file is tested too:

| AC | Test |
|---|---|
| AC2 | Three searches come newest first. |
| AC2 | Theory: `contrato`, `CONTRATO` and `  contrato ` after `contrato` and `aluguel` give two searches, with the new spelling, trimmed, first. |
| AC4 | A new store reads the same searches, with accents and `+(a;b)`. Changing the theme keeps them. |
| AC5 | 10 by default, also for a file without the new properties. The 11th search removes the oldest. |
| AC6 | From 10 to 2 keeps the two newest, and going back to 10 does not bring the others back. |
| AC6 | 0 erases them, the file no longer has the text, and a new search is not stored. |
| AC7 | With a logger that collects message and exception: a damaged file with a search in it, and a save that fails (a folder named `ui-preferences.json.tmp`). There is a warning each time, and none has the text. |
| AC8 | The existing `StringsTests`. |

The pages have no automated test, as in #30 and #52.

**By hand**, in Chrome or Edge, with a separate data directory (`-- --InfoPhoenix:DataDirectory=…`):

1. A search with results is offered. One without results, and one with only `-(a)`, are not. (AC1)
2. With the arrow keys and Enter: the choice fills the box and does not search; Enter again searches **the chosen text**. (AC3)
3. The same with the mouse and "Pesquisar". (AC3)
4. With the list open and nothing chosen in it, Enter searches what was typed. (AC3)
5. Restart, and the searches are still there. (AC4)
6. In "Configurações": 2, 0, 60 and empty. After 0, the box offers nothing. (AC5, AC6)
7. The log has none of the texts searched. (AC7)

**If step 2 or 4 fails, stop and report**: the choice of the native list depends on them.

## Accepted behaviour

- With text in the box, only the searches that contain it are offered. After a search, the user clears the box to see them all.
- The browser draws the list, so it does not follow the InfoPhoenix theme.
- Another open tab offers its old list until it searches or is reloaded.
- A negative number becomes 0, which erases the searches when saved. `2,5` and `2.5` become 25.
- When the file cannot be saved, this is only logged, as with the theme. "Configurações salvas." is shown anyway.
- The searches are not in the database backup.

No ADR needed: no new package, no database change, and the same structure as today.
