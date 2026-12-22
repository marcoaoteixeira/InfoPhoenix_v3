using MudBlazor;

namespace Nameless.InfoPhoenix.Web.Theming;

/// <summary>
///     A selectable UI theme (light and dark palettes).
/// </summary>
/// <param name="Key">Stable identifier, persisted in the user preferences.</param>
/// <param name="DisplayName">Name shown in the theme picker.</param>
/// <param name="Swatch">Representative color shown next to the name in the picker.</param>
/// <param name="Theme">The MudBlazor theme.</param>
public sealed record AppTheme(string Key, string DisplayName, string Swatch, MudTheme Theme);
