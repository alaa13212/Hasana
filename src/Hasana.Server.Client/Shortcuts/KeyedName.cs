namespace Hasana.Server.Client.Shortcuts;

/// <summary>What a button is called on hover, null for one whose words show, and the Shortcut that does the same, null for none.</summary>
public readonly record struct KeyedName(Shortcut? Shortcut, string? Name = null);
