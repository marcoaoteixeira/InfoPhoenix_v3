# #9 – Reorder collections by drag and drop – plan

Ticket: [#9](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/9) (epic #5 "Document collections") · Stack: .NET 11,
Blazor Server + MudBlazor 9.16.0 (`src/Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer, UI included) ·
UX spec: not needed · ADR: none.

## Goal

Drag a row on the Collections page to a new place; positions are saved as `0..n-1` and survive reload/restart (AC1). Deleting a
collection leaves positions `0..n-1` (AC2). No schema change, no endpoints, no new packages, no concurrency control.

## API

```csharp
// CollectionStore
Task<bool> ReorderAsync(IReadOnlyList<Guid> orderedIds, CancellationToken ct = default);
Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);   // changed: re-compacts

// CollectionService
Task<bool> ReorderAsync(IReadOnlyList<Guid> orderedIds, CancellationToken ct = default);   // pass-through
Task<bool> DeleteAsync(Guid id, CancellationToken ct = default);                            // unchanged signature
```

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Reorder | `CollectionStore.ReorderAsync`: one context, load all rows **tracked**, set `Position = index in orderedIds`, one `SaveChangesAsync` (one transaction). Service passes through. | Send only the moved item + new index – needs shifting logic; the full list is tens of ids. |
| Ids don't match | If `orderedIds` is not exactly the stored set (count differs, unknown id, duplicate id) → return `false`, **change nothing**. The page then reloads and shows an error snackbar. Happens only with a stale page (e.g. second tab). | Apply leniently (append missing, ignore unknown) – more rules for a case that should just reload. |
| AC2 | `CollectionStore.DeleteAsync` re-compacts in the **same context**: load all rows tracked ordered by `Position`, missing id → `false`; `Remove` it, renumber the rest `0..n-1`, one `SaveChangesAsync`. Replaces the `ExecuteDeleteAsync` from #7. Reorder also always writes `0..n-1`, so any old gaps disappear on the first reorder or delete. | Service calls delete then reorder – two transactions, a crash between them leaves a gap. Compact only in reorder – AC2 says "after a delete". |
| Existing data with gaps | No migration. Gaps from #7 deletes are harmless (list orders by `Position`) and vanish on the next delete/reorder. | Data migration – a one-off for a dev-only DB. |
| Create | Unchanged (`max + 1`); with contiguous positions this equals `count`. | – |
| UI container | In `Collections.razor`, the non-empty branch becomes `MudDropContainer T="Collection"` with `Items="_collections"`, `ItemsSelector="(_, _) => true"`, `ItemDropped="OnItemDroppedAsync"`, `ItemRenderer="Row"`, `@ref="_container"`, wrapping one `MudDropZone T="Collection" Identifier="list" AllowReorder="true"`. Empty-state alert stays outside. The `Row` fragment from #8 is reused. | `MudTable`/`SortableJS` interop – rewrite or a new JS dependency. |
| Drag handle | Add `MudDragHandle T="Collection"` with `MudIcon Icon="@Icons.Material.Filled.DragIndicator"` as the **first** element of the row (cursor `grab`, tooltip/`title` = `Collections_DragHandle`). With a handle, only the icon starts a drag, so edit/delete buttons and text selection/tooltip on the path keep working. | Whole row draggable – clicks on icon buttons can start drags. |
| On drop | `OnItemDroppedAsync(MudItemDropInfo<Collection> info)`: copy `_collections`, `Remove(info.Item)`, `Insert(info.IndexInZone, info.Item)` (clamp index to `0..count-1`); **skip** if the resulting order equals the current one. Assign the new list to `_collections` (row stays where it was dropped – no flicker), call `Service.ReorderAsync(ids)`, then `LoadAsync()` + `_container.Refresh()` (DB is the source of truth). | Pure reload without local update – row jumps back briefly. Pure optimistic without reload – UI can drift from DB. |
| Feedback | **Success: no snackbar** (the moved row is the feedback). `false` → `Severity.Error` snackbar `Collections_Reorder_Failed` and the reload shows the real order. Exceptions not caught (same as #7/#8). | Success snackbar on every drag – noise. |
| Keyboard alternative | **None in this ticket.** Single-user desktop app driven by mouse; HTML5 drag events are mouse-only. If needed later, two "move up/down" icon buttons calling the same `ReorderAsync` are a ~20-line addition with no backend change. | Up/down buttons now – two more buttons per row the user did not ask for. |

New `Strings.resx` keys (pt-BR):

| Key | Value |
|---|---|
| `Collections_DragHandle` | `Arrastar para reordenar` |
| `Collections_Reorder_Failed` | `Não foi possível salvar a nova ordem. A lista foi recarregada.` |

## Developer tasks (build order)

1. `CollectionStore.ReorderAsync` + `DeleteAsync` re-compaction; `CollectionService.ReorderAsync`. (AC1, AC2)
2. Store/service tests below; update the #7 test `WhenDeletingMiddleThenAdding_ThenNewGetsMaxPlusOne` (now expects positions
   `[0, 1, 2]`, new one at `2`; rename e.g. `WhenDeletingMiddleThenAdding_ThenPositionsStayContiguous`). (AC1, AC2)
3. `Strings.resx` keys above. (AC1)
4. `Collections.razor`: drop container/zone, drag handle in `Row`, `OnItemDroppedAsync`. (AC1)
5. Manual pass (below).

## Test strategy

Integration tests with real SQLite via `InfoPhoenixWebFactory` (as in #7). No bUnit (decided in #8).

Must:
- Reorder `[A, B, C]` → `[C, A, B]` returns `true`; `ListAsync` (new context = persisted) returns `C, A, B` with positions
  `0, 1, 2`. (AC1)
- Reorder with a missing id, an unknown id, or a duplicate id → `false`, positions unchanged. (safety)
- Delete the middle of three → remaining positions `[0, 1]`, order kept. (AC2)
- Delete the first of three → `[0, 1]`, order kept. (AC2)
- Delete unknown id → `false`, positions unchanged. (existing test, still holds)
- Updated #7 test: delete middle, then create → positions `[0, 1, 2]`, new collection last. (AC2)
- Rows created with gaps (store `AddAsync` with positions `0, 5, 9`), then delete one → `[0, 1]`. (old data heals)

Should:
- Reorder of an empty list on an empty DB → `true`, nothing changes.
- Reorder keeps `Name`, `DirectoryPath`, `LastIndexedAt` unchanged.
- `StringsTests` key coverage picks up the two new keys (existing test, no change).

Manual checklist (AC1 end to end):
- Drag icon visible at the start of each row; cursor shows grab; tooltip "Arrastar para reordenar".
- Drag first → last, last → first, one step down, one step up: row lands where dropped (verifies `IndexInZone` semantics).
- Drop at the same place: nothing happens, no error.
- F5 after reorder → same order; stop and restart Web (or the App) → same order.
- Clicking edit/delete and selecting text in a row does not start a drag; edit/delete still work after a reorder.
- Delete a middle row, then reorder → order correct; create a new one → appears last.
- Two tabs: reorder in tab 1, delete in tab 1, then drag in tab 2 → error snackbar, list reloads with the real order.
- Single collection: dragging does nothing harmful.

## Risks

- **`IndexInZone` off-by-one when moving downward** (MudBlazor reports the index in the zone; semantics have varied across
  versions). The manual moves above catch it; fix by adjusting the insert index, not by changing the store.
- **Upward drag placeholder (MudBlazor 9.16)**: when dragging upward over a row, the placeholder appears BELOW that row.
  To land between A and B, hover A; to reach the very top, hover above the first row. The saved order always matches the preview.
- **Container not re-rendering** after `_collections` is replaced – call `_container.Refresh()` after load (documented use of `Refresh`).
- **Delete now loads all rows** instead of `ExecuteDeleteAsync` – irrelevant at tens of rows.
- No keyboard/touch reordering – accepted for now (see decision).

No ADR needed: behavior inside an existing feature; no framework, external API or schema change (`Position` already exists).
