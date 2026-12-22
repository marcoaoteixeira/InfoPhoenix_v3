# #4 – UI in Brazilian Portuguese (pt-BR) – plan

Ticket: [#4](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/4) · Stack: .NET 11, Blazor Server + MudBlazor 9.16.0
(`src/Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer) · UX spec: not needed · ADR: none.

## Goal

Every text the user sees (pages, layout, dialogs, validation, MudBlazor built-ins) is pt-BR; dates and numbers are
formatted as pt-BR; UI strings come from `.resx` resources through `IStringLocalizer`. Single language – no culture
switching, no language picker.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Resource layout | **One shared resource**: `Resources/Strings.cs` (empty marker class) + `Resources/Strings.resx`. The app is small; one file is easiest to review and translate. | One `.resx` per component – more files, no benefit with a single language. |
| Resource language | **Neutral resources are pt-BR** (`Strings.resx`, no `.pt-BR.resx`) and `<NeutralLanguage>pt-BR</NeutralLanguage>` in the Web csproj. No fallback-to-English gap is possible. | `Strings.resx` in English + `Strings.pt-BR.resx` – a second file to keep in sync for a language nobody uses. |
| Keys | Stable English keys, `Area_Name` style (e.g. `Nav_Search`, `Search_Title`, `Layout_Version`). Values may use format placeholders (`Versão {0}`). | English sentences as keys – brittle when wording changes. |
| Injection | `@using Microsoft.Extensions.Localization`, `@using Nameless.InfoPhoenix.Web.Resources` and `@inject IStringLocalizer<Strings> L` in `Components/_Imports.razor`; Razor uses `@L["Key"]`. | Per-component `@inject` – repetitive. |
| Culture | `builder.Services.AddLocalization()` + `Configure<RequestLocalizationOptions>` with default, supported and UI culture **only** `pt-BR`; `app.UseRequestLocalization()` early in the pipeline (before antiforgery / `MapRazorComponents`). Every request – including the `_blazor` circuit connection – runs as pt-BR whatever the browser's `Accept-Language`. Options live in DI so a test can assert them. | `CultureInfo.DefaultThreadCurrentCulture` in `Main` – not the documented Blazor Server mechanism and harder to assert; not needed in addition. |
| `<html lang>` | `App.razor`: `lang="pt-BR"` (screen readers, browser spellcheck). | – |
| MudBlazor built-ins | **`MudBlazor.Translations` 3.7.0** (MIT, MudBlazor org; 3.x targets MudBlazor 9.x, depends on `MudBlazor >= 9.0.0`; ships `pt-BR` and `pt` satellites). Add to `Directory.Packages.props`, reference from Web, `builder.Services.AddMudTranslations()` after `AddMudServices()`. It reads `CurrentUICulture`, which the request localization sets. | Custom `MudLocalizer` backed by our resx – we would have to copy and maintain every MudBlazor key ourselves. |
| Theme names | **User-visible → translated.** Drop `DisplayName` from `AppTheme`; the picker shows `L[$"Theme_{theme.Key}"]`. Resource entries: `Theme_raw-sienna` = "Siena Natural", `Theme_burnt-sienna` = "Siena Queimada", `Theme_antwarp-blue` = "Azul Antuérpia". Code comments keep the Wada English names. | Keep English names as proper nouns – violates the AC "no English text visible". |
| App name | "InfoPhoenix" stays as-is (literal in Razor is fine; it is a brand, not text to translate). | – |
| Version caption | Drawer footer: `L["Layout_Version", AppInfo.Version]` with value `Versão {0}`. | – |
| CSS text | `wwwroot/app.css` `.blazor-error-boundary::after { content: "An error has occurred." }` cannot use resx – translate in place to `"Ocorreu um erro."` (documented exception: not Razor). | – |

## CLAUDE.md rule (add under "Language")

> - **User-visible text** (UI, dialogs, validation, tooltips, `aria-label`, page titles) is in **Portuguese (Brazil)**
>   and comes from `Resources/Strings.resx` via `IStringLocalizer<Strings>` – never hard-coded in Razor/C#.
>   Code, identifiers, resource keys, comments and docs stay in English. The UI culture is fixed to `pt-BR`.

## Developer tasks (build order)

1. **Infrastructure** – `MudBlazor.Translations` 3.7.0 in `Directory.Packages.props` + Web csproj; `<NeutralLanguage>pt-BR</NeutralLanguage>`;
   `Resources/Strings.cs` + `Strings.resx`; `AddLocalization`, `RequestLocalizationOptions` (pt-BR only), `UseRequestLocalization`,
   `AddMudTranslations` in `Program.cs`; `_Imports.razor` usings + `@inject`; `App.razor` `lang="pt-BR"`. (AC2, AC3)
2. **Translate everything currently visible** via resources (AC1, AC3):
   - `MainLayout.razor`: `aria-label`s (menu toggle, dark mode, theme picker), dark/light tooltip, theme names, version caption,
     `#blazor-error-ui` text ("An unhandled error has occurred." / "Reload").
   - `NavMenu.razor`: Search / Collections / Settings → Pesquisa / Coleções / Configurações.
   - Pages `Home`, `Collections`, `Settings`, `Error`, `NotFound`: `<PageTitle>` (keep the "· InfoPhoenix" suffix), headings, body text, "Request ID".
   - `ReconnectModal.razor`: all six messages and the Retry/Resume buttons.
   - `app.css` error-boundary text (see above).
   - `AppTheme`/`ThemeCatalog`: remove `DisplayName`.
3. **CLAUDE.md** rule above. (AC3)
4. **Tests** (below), and update `PageRoutingTests` assertions that check English text ("Something went wrong", "Application settings").

## Test strategy

Interactive pages are not prerendered, so HTTP tests only see statically rendered markup (`/Error`, `App.razor`,
`ReconnectModal`). That is enough when combined with a key-coverage test; no bUnit dependency is added.

| AC | Test | Type |
|---|---|---|
| AC1/AC2 | `GET /Error` with `Accept-Language: en-US` → HTML contains the pt-BR heading, `lang="pt-BR"` and the pt-BR reconnect texts; does not contain "Something went wrong". Proves the forced culture end to end. | Integration (`WebApplicationFactory`) |
| AC2 | Resolve `IOptions<RequestLocalizationOptions>` from the factory: default culture and UI culture `pt-BR`, supported cultures = `[pt-BR]` only. | Integration |
| AC1 | Resolve `MudLocalizer` from the factory, under `pt-BR` UI culture a known MudBlazor key (pick one from `MudBlazor.Resources.LanguageResource`, e.g. a `MudDataGrid_*` or `MudPagination_*` key) returns the Portuguese text, not the English one. Proves `AddMudTranslations` is wired. | Integration |
| AC3 | **Key coverage (fitness function)**: scan `src/Nameless.InfoPhoenix.Web/**/*.razor` for `L["…"]` keys and assert each exists in `Strings.resx`; assert `Theme_{key}` exists for every `ThemeCatalog.All` entry. A missing key would otherwise render the key name silently. | Unit (reads source files relative to the repo root) |
| AC1 | Manual pass: run the app in Development, open every page, toggle theme/dark mode, open the theme menu; check tooltips and the reconnect modal (stop the process). | Manual (QA) |

## Risks

- **Missing key renders the key name** (`IStringLocalizer` does not throw) – covered by the key-coverage test.
- **Incomplete community translations** in `MudBlazor.Translations` pt-BR fall back to `pt`, then to English. Today the UI only uses
  components with few built-in texts; QA should check any MudBlazor built-in text visible in the manual pass and report gaps.
- **Culture outside requests** (future background work such as indexing) still uses the OS culture; irrelevant to UI text, but any
  user-facing message produced off-request must take culture `pt-BR` explicitly. Not designed for now.
- **Self-contained publish** includes satellites for all MudBlazor.Translations languages (a few hundred KB). Accepted; trimming with
  `SatelliteResourceLanguages` is optional and not required by the ticket.

No ADR needed: routine localization following the documented ASP.NET Core/MudBlazor approach; no framework, external API or data-model
change. The rule is recorded in `CLAUDE.md`.
