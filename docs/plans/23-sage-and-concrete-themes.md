# #23 – Quiet Sage and Warm Concrete themes – plan

Ticket: [#23](https://github.com/marcoaoteixeira/InfoPhoenix_v3/issues/23) · Stack: .NET 11, Blazor Server + MudBlazor 9.16.0
(`src/Nameless.InfoPhoenix.Web`) · Split: **BACKEND-ONLY** (one .NET developer, UI included) · UX spec: not needed · ADR: none.

## Goal

Two more themes in the picker, light and dark, built like the existing ones. Only data is added: no change to the picker, the
preferences store, `AppTheme` or `Create`. The existing themes and the default stay as they are.

## Decisions

| Topic | Decision | Alternative (rejected) |
|---|---|---|
| Light `Primary` | Color 03 darkened: keeps the theme's hue on buttons and links. Color 04 is the app bar and `Secondary`. | Color 04 as `Primary` – passes, but both themes would look almost the same dark gray. |
| Three accents | Each source palette has one hue, so the accents differ by **lightness**, not hue. | Invent other hues – not faithful to the source. |
| `Secondary` | Must pass 4.5:1 as text: pages use `Color.Secondary` for descriptions. | – |
| `Tertiary` | Not used in the app today. Light mode keeps 03 light (3:1 on Background/Surface) with **dark** contrast text. Good for fills and icons, **not for text**. | Darken to 4.5:1 – indistinguishable from `Primary`. |
| Dark neutrals | Derived from each theme's own 04 and written inline, as Antwarp Blue does. | Shared slate constants – bluish, and both themes would share the same dark background. |

## Palettes

Sources: Quiet Sage – 01 Fog `#f1f3ef`, 02 Sage Mist `#d5dbd2`, 03 Eucalyptus `#929f91`, 04 Forest Slate `#414c43`.
Warm Concrete – 01 Linen `#f5f2ed`, 02 Pebble `#ded9d1`, 03 Taupe `#a69e93`, 04 Charcoal `#514b45`.

`Swatch`: color 03 as is – `#929f91` and `#a69e93`.

### PaletteLight

| Property | Quiet Sage | Warm Concrete | Source color (both themes) |
|---|---|---|---|
| `Primary` | `#5a6b59` | `#716456` | 03, darkened |
| `PrimaryContrastText` | `#ffffff` | `#ffffff` | white |
| `Secondary` | `#414c43` | `#514b45` | 04 |
| `SecondaryContrastText` | `#ffffff` | `#ffffff` | white |
| `Tertiary` | `#828f81` | `#928a7f` | 03, darkened slightly |
| `TertiaryContrastText` | `#1a201b` | `#211e1b` | 04, darkened |
| `AppbarBackground` | `#414c43` | `#514b45` | 04 |
| `AppbarText` | `#f1f3ef` | `#f5f2ed` | 01 |
| `Background` | `#f1f3ef` | `#f5f2ed` | 01 |
| `Surface` | `#ffffff` | `#ffffff` | white |
| `DrawerBackground` | `#e3e8e1` | `#ebe7e1` | 02, lightened |
| `DrawerText` | `#414c43` | `#514b45` | 04 |
| `DrawerIcon` | `#5a6b59` | `#716456` | = Primary |
| `TextPrimary` | `#2b332d` | `#35302b` | 04, darkened |
| `TextSecondary` | `#566157` | `#655e56` | 04, lightened |

### PaletteDark

| Property | Quiet Sage | Warm Concrete | Source color (both themes) |
|---|---|---|---|
| `Primary` | `#a5b5a3` | `#bdb09f` | 03, lightened |
| `PrimaryContrastText` | `#1a201b` | `#211e1b` | = Background |
| `Secondary` | `#d5dbd2` | `#ded9d1` | 02 |
| `SecondaryContrastText` | `#1a201b` | `#211e1b` | = Background |
| `Tertiary` | `#7b8c79` | `#948876` | 03, darkened |
| `TertiaryContrastText` | `#1a201b` | `#211e1b` | = Background |
| `AppbarBackground` | `#414c43` | `#514b45` | 04 |
| `AppbarText` | `#f1f3ef` | `#f5f2ed` | 01 |
| `Background` | `#1a201b` | `#211e1b` | 04, darkened |
| `Surface` | `#242c26` | `#2d2925` | 04, darkened |
| `DrawerBackground` | `#1f2621` | `#272320` | 04, darkened |
| `DrawerText` | `#f1f3ef` | `#f5f2ed` | 01 |
| `DrawerIcon` | `#a5b5a3` | `#bdb09f` | = Primary |
| `TextPrimary` | `#f1f3ef` | `#f5f2ed` | 01 |
| `TextSecondary` | `#b3bcb1` | `#beb7ad` | 02, darkened |

## Contrast (computed, WCAG 2.1, rounded down)

Minimum 4.5, except `DrawerIcon` and `Tertiary` as a foreground (3.0).

| Pair | Sage light | Sage dark | Concrete light | Concrete dark |
|---|---|---|---|---|
| TextPrimary on Background | 11.65 | 14.85 | 11.68 | 14.85 |
| TextPrimary on Surface | 13.01 | 12.85 | 13.05 | 12.92 |
| TextSecondary on Background | 5.79 | 8.48 | 5.71 | 8.34 |
| DrawerText on DrawerBackground | 7.22 | 13.85 | 6.98 | 13.95 |
| AppbarText on AppbarBackground | 8.03 | 8.03 | 7.70 | 7.70 |
| PrimaryContrastText on Primary | 5.70 | 7.69 | 5.73 | 7.79 |
| SecondaryContrastText on Secondary | 8.97 | 11.76 | 8.59 | 11.80 |
| TertiaryContrastText on Tertiary | 4.89 | 4.63 | 4.86 | 4.77 |
| Primary on Background | 5.10 | 7.69 | 5.13 | 7.79 |
| TextSecondary on Surface (not tested) | 6.47 | 7.34 | 6.38 | 7.25 |
| Primary on Surface (not tested) | 5.70 | 6.65 | 5.73 | 6.78 |
| DrawerIcon on DrawerBackground (not tested) | 4.58 | 7.17 | 4.65 | 7.32 |
| Primary on DrawerBackground (not tested) | 4.58 | 7.17 | 4.65 | 7.32 |
| Secondary on Background (not tested) | 8.03 | 11.76 | 7.70 | 11.80 |
| Secondary on Surface (not tested) | 8.97 | 10.17 | 8.59 | 10.27 |
| Tertiary on Background (not tested) | 3.03 | 4.63 | 3.05 | 4.77 |
| Tertiary on Surface (not tested) | 3.38 | 4.01 | 3.40 | 4.15 |

## Developer tasks (build order)

1. `ThemeCatalogTests`: rename `WhenListingThemes_ThenThereAreThreeWithUniqueKeys` to `…ThenThereAreFiveWithUniqueKeys` and
   expect 5. The contrast, key and name tests already iterate the catalog. (AC1, AC3)
2. `Strings.resx`, after `Theme_antwarp-blue`: `Theme_quiet-sage` = `Sálvia Serena`, `Theme_warm-concrete` = `Concreto Quente`. (AC1)
3. `ThemeCatalog`: add `QuietSage` (`quiet-sage`) and `WarmConcrete` (`warm-concrete`) after `AntwarpBlue`, with the values above
   and comments naming the source color; append both to `All`. In the class summary, say that the first three palettes come from
   Sanzo Wada's dictionary; the summary of each new theme lists its four colors. (AC1–AC4)
4. Manual pass (below).

## Test strategy

- Automated: existing theories cover the new keys (contrast in both modes, lookup by key, translated name). The diff must not
  touch the three existing themes or `Default`. (AC3, AC4)
- Manual, each theme in light and dark: five entries in the picker with swatch and name; readable app bar, drawer (selected and
  other links), page descriptions, collection dialog; restart the Web and the theme and mode are kept. (AC1, AC2)

## Risks

- The selected drawer link sits on a hover tint that lowers its contrast to about 4.3:1 in light mode (Raw and Burnt Sienna: 4.0 and 4.2).
- The two themes are both muted by design; the difference is green against brown. Compare them side by side on the real screen.
- `Color.Tertiary` as text would fail AA (light mode, and on `Surface` in dark mode); use it only for fills and icons.
