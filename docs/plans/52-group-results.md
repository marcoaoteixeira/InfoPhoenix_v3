# #52 – Show results as a list or grouped by collection – plan

Ticket: [#52](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/52) (epic #48 "Search the index").

## Goal

The user switches the results between one list and groups by collection, and the choice is remembered.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Where to group | In `Home.razor`, with `GroupBy` over the results already on the page. It keeps the order, so groups come by their best result and switching does not search again. | In `SearchService`: a second result shape for the same data. |
| Choice | `GroupResults` in `ui-preferences.json`; `false` (list) by default. | – |
| Switch | Two buttons with `aria-pressed`, shown only when there are results. | A setting on the "Configurações" page: far from the results. |
| Groups | Native `<details>`: keyboard and screen readers work without code. The number of documents is next to the name. | `MudExpansionPanels`: more markup and state. |
| Collapsed groups | Not remembered: groups are expanded again after a new search or a switch. | – |

## Tests

- `UiPreferencesStoreTests`: the default, and the choice is kept when another preference changes.
- On the real page: order of the groups, switching, collapsing, a new search and a restart.
