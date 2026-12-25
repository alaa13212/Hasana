using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Shortcuts;

/// <summary>An action that everything selected allows, by the key of its name in <see cref="Localisation.Strings" />.</summary>
public sealed record SelectionOption(string NameKey, IconName Icon, Func<Task> ActAsync)
{
    /// <summary>The Shortcut that does the same now; null for none.</summary>
    public Shortcut? Shortcut { get; init; }
}
