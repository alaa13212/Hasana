using Hasana.Domain.Extensions;
using Hasana.Server.Client.Components;
using Hasana.Server.Client.Localisation;
using Hasana.Server.Client.Shortcuts;
using Microsoft.Extensions.Localization;

namespace Hasana.Server.Client.Extensions;

/// <summary>The keys of Shortcuts as hints and screen readers name them.</summary>
public static class ShortcutText
{
    private const string CONTROL_KEY = "Ctrl";
    private const string COMMAND_KEY = "Cmd";
    private const string SHIFT_KEY = "Shift";
    private const string ARIA_CONTROL_KEY = "Control";
    private const string ARIA_COMMAND_KEY = "Meta";
    private const string JOINT = "+";

    /// <summary>The keycaps held together for <paramref name="key" />, such as Ctrl and /.</summary>
    public static IReadOnlyList<string> CapsOf(this IShortcuts shortcuts, ShortcutKey key) =>
        [.. key.IsWithControl ? [shortcuts.ControlCap()] : Array.Empty<string>(), .. key.IsWithShift ? [SHIFT_KEY] : Array.Empty<string>(), CapOf(key.Key)];

    /// <summary>The keycap of Ctrl, or of Cmd on a Mac.</summary>
    public static string ControlCap(this IShortcuts shortcuts) => shortcuts.IsMac ? COMMAND_KEY : CONTROL_KEY;

    /// <summary>What is printed on the key the browser calls <paramref name="key" />.</summary>
    public static string CapOf(string key) => key switch
    {
        KeyNames.ESCAPE => "Esc",
        KeyNames.ARROW_UP => "↑",
        KeyNames.ARROW_DOWN => "↓",
        KeyNames.ARROW_LEFT => "←",
        KeyNames.ARROW_RIGHT => "→",
        _ => key.Length == 1 ? key.ToUpperInvariant() : key,
    };

    /// <summary>The first working key of <paramref name="shortcut" />; null while none works.</summary>
    public static ShortcutKey? WorkingKeyOf(this IShortcuts shortcuts, Shortcut shortcut) => WorkingKeys(shortcuts, shortcut).FirstOrDefault();

    /// <summary>The hint that names the first working key of <paramref name="shortcut" />; null while none works.</summary>
    public static string? HintOf(this IStringLocalizer<Strings> localizer, IShortcuts shortcuts, Shortcut shortcut)
    {
        if (shortcuts.WorkingKeyOf(shortcut) is not { } key)
            return null;

        string caps = string.Join(JOINT, shortcuts.CapsOf(key));
        string keys = key.After is { } first ? localizer["ShortcutThen", CapOf(first).Isolated(), caps.Isolated()] : caps;
        return localizer["ShortcutHint", keys.Isolated()];
    }

    /// <summary>The working keys of <paramref name="shortcut" /> as <c>aria-keyshortcuts</c> writes them; null when there are none, or only one key after another, which it cannot write.</summary>
    public static string? AriaKeysOf(this IShortcuts shortcuts, Shortcut shortcut)
    {
        string keys = string.Join(' ', WorkingKeys(shortcuts, shortcut).Where(key => key.After is null)
            .Select(key => (key.IsWithControl ? (shortcuts.IsMac ? ARIA_COMMAND_KEY : ARIA_CONTROL_KEY) + JOINT : null) + (key.IsWithShift ? SHIFT_KEY + JOINT : null) + key.Key));
        return keys.Length == 0 ? null : keys;
    }

    private static IEnumerable<ShortcutKey> WorkingKeys(IShortcuts shortcuts, Shortcut shortcut) =>
        ShortcutKey.Of(shortcut).Where(key => shortcuts.HasLetters || !key.IsPlainCharacter);
}
