namespace Hasana.Server.Client.Shortcuts;

/// <summary>One press of the key of <paramref name="Shortcut" />, and whether it was typed in a field of the pane.</summary>
public readonly record struct ShortcutPress(Shortcut Shortcut, bool IsInPaneField);
