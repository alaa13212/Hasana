namespace Hasana.Server.Client.Shortcuts;

/// <summary>A row the person moves one place up or down with a Shortcut, by the id of what it shows; the first or last of those selected that move with it.</summary>
public readonly record struct RowMove(long Id, bool IsUp);
