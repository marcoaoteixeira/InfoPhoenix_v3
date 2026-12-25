# #101 – Advanced search and a sentence that explains the search – plan

Ticket: [#101](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/101) (epic #93 "UI redesign") ·
Stack: .NET 11, Blazor Server + MudBlazor 9.16 (`Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer builds the UI) ·
UX spec: not needed (the design is the spec, and the texts are below) · ADR: none.

## Goal

"Pesquisa avançada" with three fields that write the search, and a sentence that says what the search finds. The search itself does not change.
"Verified" means tried in headless Edge or in a test, with a prototype of this plan, in a copy of the solution.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| One reading | `SearchQuery.ReadTerms(text)` gives every term as typed, with its place in the text. `Parse` adds the analyzed words and leaves out what does not count, as today. The search and the sentence use `Parse`, the fields use `ReadTerms`. | A second pattern for the fields: the two could disagree. |
| A component for the form | New `SearchForm.razor` has box, sentence and fields. Now each key goes to the server, and in `Home` it would render up to 200 results and the document again. 30 fast keys with 151 results: all there within 0.1 s (verified). | Everything in `Home`. |
| Who writes what | Typing in the box: the fields are read from it. Typing in a field: the box gets the terms, and **the field keeps its text as typed** until the box changes or the fields open again, when it is read from the box. So there is no loop, and a space or an open quote stays under the cursor. Two methods, `SetText` and `Write` (verified, also in the middle of a text). | Read the field back from the box after each key: "contrat " would lose its space. |
| Where terms go | The terms of a field take, in order, the places of the ones it had. Extra old ones go away with one space, or leave one between words that had none, and new ones go to the end. With an open quote in the box, all the terms of the field go to the start, because their quotes would close it. | Always remove and add at the end: terms would jump. |
| "Expressão exata" | Without quotes, all the text is one expression. `""` is not shown. Quotes separate expressions: `"casa de praia" "rua tal"` is two. The field shows quotes only when there are two or more. | Only the first expression: the others would be hidden. |
| "Contém parte da palavra" | Each run of letters and digits is a part, and everything else separates, so quotes, `%` and `-` typed here do no harm. It shows only `%x%`. `contrat%`, `%ilha`, `a%b` and `%guarda-chuva%` stay in the box, untouched, and the sentence explains them. | Show `contrat%` too: it would become `%contrat%`. |
| "Deixar de fora" | The same syntax as the box, without the `-` (one typed here, also alone, is ignored): `garagem "casa de praia" contrat%`. | – |
| 200 characters | A text that does not fit is not written: the box stays as it was, and the field shows an error until it fits or the box changes. The room that another field frees writes it. | Cut it: a term cut in half finds something else. |
| Sentence | Terms in the order typed. "com" and "palavras que contêm" are said once for terms of the same kind in a row, and again when the kind changes, so it cannot be read in two ways. Each exclusion has its own "sem". Repeated terms (the same for the search) appear once. As in the search, punctuation at the ends of a `%` term is left out: `%alug%,` says "contêm "alug"". More than one part, or several words with `%`: "palavras na forma". | Group by kind: another order than in the box. |
| Nothing to search for | No sentence. The message after "Pesquisar" already says why. | A second message. |
| Place | Under the box one row: sentence on the left, "Pesquisa avançada" on the right. Then the fields, and before the first search the help. The same in both layouts. | A popover over the results: it closes with a click in the box. |
| With the results | The row costs about 35 px. The sentence is one line, cut with "…", whole in `title` and while the fields are open. The fields are side by side from 900 px, and below each other in a narrower window. While they are open the page is at least 700 px high and scrolls in a low window (verified at 1280, 899, 500 and 1000 x 300). | Whole at all times: up to six lines less to read. |
| After a search | The fields close, and the focus goes to the box if they were open. Enter in a field searches. | Leave them open: 100 to 350 px less for the results. |
| Screen reader | The sentence describes the box (`aria-describedby`), and each recent search. It is not a live region: nothing is said on each key. | `aria-live`, as in the design. |

## Code

The whole prototype is in `.claude/state/work/101/architect-prototype.patch` (applies to this branch) and can be the starting point.

- **`SearchQuery.cs`**: `SearchTerm(string Text, bool IsExpression, bool IsExcluded, int Start, int End)` with `Words` (the analyzed `Phrase`). `Terms` and
  `Excluded` become lists of `SearchTerm`. `DocumentIndex` only changes in three loops, which take `term.Words`.
- **`SearchSentence.cs`** (new): `static string Create(string text, IStringLocalizer<Strings> localizer)`, empty when nothing counts. Less than 0.5 ms for 200
  characters, so it needs no cache.
- **`SearchField.cs`** (new): `Expression`, `Part` and `Excluded`, each with `Read(search)` and `Write(search, value)`. No page and no analyzer.
- **`SearchForm.razor`** (new, with `.css`): parameters `Searched`, `Searching`, `LatestSearches`, `OnSearch`; method `SearchAsync(text)` for a recent search. The
  form rules move here from `Home.razor.css`. The fields are inside the `<form>`. `ErrorId` on each field links its error (verified).
- **`Home.razor`**: `SearchAsync(string text)`; `_text`, `_box` and `SearchAgainAsync` go away. The sentence of a recent search is next to its button in the `li`.

```csharp
// The box was typed in: the fields show what it has.
private void SetText(string? text) { /* _text, _sentence; for each field: Value = Terms.Read(_text), TooLong = false */ }

// A field was typed in: it keeps its text as typed, and the box gets the terms.
private void Write(Field field, string? value) {
    field.Value = value ?? string.Empty;
    var text = field.Terms.Write(_text, field.Value);
    field.TooLong = text.Length > MaxLength;

    if (!field.TooLong) { /* _text = text, _sentence */ }
}
```

`Write` works because a `MudTextField` without the focus takes a new text, and the box does not have it while a field is typed in. On submit, the focus goes to the
box before the fields close.

## Texts (`Strings.resx`)

| Key | Text |
|---|---|
| `Search_Advanced` | Pesquisa avançada |
| `Search_Expression` / `Search_ExpressionHelp` | Expressão exata / Palavras juntas e nesta ordem. Ex.: casa de praia |
| `Search_Part` / `Search_PartHelp` | Contém parte da palavra / Encontra a parte em qualquer lugar da palavra. Ex.: contrat encontra subcontratado |
| `Search_Exclude` / `Search_ExcludeHelp` | Deixar de fora / Documentos com qualquer um destes termos não aparecem. Ex.: garagem "casa de praia" |
| `Search_TooLong` | Não cabe na pesquisa, que tem no máximo {0} caracteres. |
| `Sentence_Documents` / `Sentence_AllDocuments` | Documentos {0}. / Todos os documentos {0}. |
| `Sentence_With` / `Sentence_Without` | com {0} / sem {0} |
| `Sentence_Or` / `Sentence_And` | " ou " / " e " (with the spaces) |
| `Sentence_Term` | "{0}" |
| `Sentence_Contains` | palavras que contêm "{0}" |
| `Sentence_Starts` / `Sentence_Ends` | palavras que começam com "{0}" / palavras que terminam com "{0}" |
| `Sentence_StartsAndEnds` | palavras que começam com "{0}" e terminam com "{1}" |
| `Sentence_Pattern` | palavras na forma "{0}" |
| `Search_Help` (changed) | … e `-&#8288;&#160;antes` de um termo para deixá-lo de fora `(-&#8288;garagem)`. |

In `Search_Help` a no-break space alone is not enough: the browser still breaks after the minus. The word joiner (`&#8288;`) stops it, and one copied into the
box does not change the search (both verified).

## Examples (all verified)

| Search | Sentence | Expressão | Parte | De fora |
|---|---|---|---|---|
| `contrato %alug% -garagem` | Documentos com "contrato" ou com palavras que contêm "alug", sem "garagem". | | `alug` | `garagem` |
| `Contrato de aluguel, casa` | Documentos com "Contrato", "aluguel," ou "casa". | | | |
| `"casa de praia" finalizado` | Documentos com "casa de praia" ou "finalizado". | `casa de praia` | | |
| `"casa de praia" x "rua tal"` | Documentos com "casa de praia", "x" ou "rua tal". | `"casa de praia" "rua tal"` | | |
| `contra%` | Documentos com palavras que começam com "contra". | | | |
| `%ilha` | Documentos com palavras que terminam com "ilha". | | | |
| `con%ato` | Documentos com palavras que começam com "con" e terminam com "ato". | | | |
| `a%b%c` | Documentos com palavras na forma "a%b%c". | | | |
| `guarda-ch%` | Documentos com palavras na forma "guarda-ch%". | | | |
| `%contrat% %alug% casa` | Documentos com palavras que contêm "contrat", "alug" ou com "casa". | | `contrat alug` | |
| `casa %contrat% %alug%` | Documentos com "casa", com palavras que contêm "contrat" ou "alug". | | `contrat alug` | |
| `-garagem` | Todos os documentos sem "garagem". | | | `garagem` |
| `-garagem -"casa de praia" -contrat%` | Todos os documentos sem "garagem", sem "casa de praia" e sem palavras que começam com "contrat". | | | `garagem "casa de praia" contrat%` |
| `%alug%, casa` | Documentos com palavras que contêm "alug" ou com "casa". | | | |
| `alvo Alvo alvos` | Documentos com "alvo" ou "alvos". | | | |
| `contrato "casa de` | Documentos com "contrato" ou "casa". | | | |
| `+(a;b) <i>` | Documentos com "b" ou "<i>". | | | |
| `de`, `% - "" -% -` | (none) | | | |
| `-de` | (none) | | | `de` |

| Box before | Field and what it now has | Box after |
|---|---|---|
| `contrato  %alu% -garagem` | Parte: `alug imob ` | `contrato  %alug% -garagem %imob%` |
| `contrato  %alug% -garagem` | Parte: empty | `contrato  -garagem` |
| `a %x% b %y% c` | Parte: `y` | `a %y% b c` |
| `a` | Parte: `%x% -y "z` | `a %x% %y% %z%` |
| `a` | Expressão: `casa de ` | `a "casa de"` |
| `a "casa de` | Expressão: `rua tal` | `"rua tal" a "casa de` |
| `a` | De fora: `garagem -"casa de praia" x%` | `a -garagem -"casa de praia" -x%` |
| `"casa de -x` | De fora: `"rua tal"` | `-"rua tal" "casa de` |
| `casa"x"praia` | Expressão: empty | `casa praia` |

## Developer tasks (build order)

1. **`SearchQuery` and `DocumentIndex`.** The tests of today pass unchanged. (AC: one reading, the sentence agrees with the search)
2. **`SearchSentence`, `SearchField` and texts**, with their tests. (AC: sentence, more than one term, pt-BR)
3. **`SearchForm`**, and `Home` with it; CSS; the sentence of each recent search. (AC: opens and closes, at once, follows the box, limit)
4. **Check in the browser**, below.

## Test strategy

**xUnit**: both tables above as theories (`SearchSentenceTests`, `SearchFieldTests`). One test that `Write(search, Read(search))`
gives the same search for each row of the first table. The tests of `DocumentIndex` and `SearchService` keep the results of the search.

**`..\100\check.js`**, copied to `..\101\check.js`, with two new parts, `advanced` and `themes` (about 145 s in all). These checks changed, all for the new texts, the new button or the new line:

- S1 and the S8 accessibility tree: `HELP` has the new characters. With a search in the box, its description starts with the sentence.
- S8 Tab, Enter, Space and the outline, S10 (keyboard) and S11 (tab order): one more Tab, "Pesquisa avançada" after "Pesquisar".
- S8 clicks: the name of a row is the text of its `button`, no longer of the whole `li`.

**In a browser** (`architect-ui.js`, same folder, does 1 to 5):

1. Fast typing at the end and in the middle, in the box and in each field: no character or cursor position lost.
2. Box and fields follow each other, with the fields opened before and after the text.
3. A field over 200 characters: error, box unchanged; then a shorter text, and then a change in the box.
4. Enter in a field: results, fields closed, focus in the box. The same with "Pesquisar" and with a search of `de`.
5. Open fields with results at 1280, 899, 500 and 1000 x 300 px. A sentence of 200 characters, cut and whole.
6. The "x" of the box, the list of latest searches, and a recent search with the fields open: sentence and fields follow.
7. Five themes, light and dark. A screen reader: the sentence is not read on each key.

## Accepted behaviour

- While an expression is typed in "Deixar de fora", its words are excluded one by one until the closing quote, as in the box.
- The sentence is about the box, also when the results below are of the search before.
- Removing the expression from `"x"-b` leaves `-b`, which then excludes. The sentence shows it.
- `contrato -contrato` finds nothing, and the sentence says so: com "contrato", sem "contrato".

No ADR needed: no new library, no database change, and the same structure as today.
