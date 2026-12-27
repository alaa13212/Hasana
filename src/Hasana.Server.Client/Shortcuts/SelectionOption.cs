using Hasana.Application.Selections;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Shortcuts;

/// <summary>An action on everything selected, by the key of its name in <see cref="Localisation.Strings" />.</summary>
public sealed record SelectionOption(string NameKey, IconName Icon, Func<Task> ActAsync)
{
    /// <summary>The Shortcut that does the same now; null for none.</summary>
    public Shortcut? Shortcut { get; init; }

    public ActGroup Group { get; init; }

    /// <summary>Whether a menu lists it before it is known what the tasks allow; running it finds out.</summary>
    public bool IsListedAtOnce { get; init; }

    /// <summary>The element id of its button in the bar; null for one that has none of its own.</summary>
    public string? ButtonId { get; init; }

    /// <summary>The tasks that stop it, which running it names; none when all allow it.</summary>
    public IReadOnlyList<BlockingTask> Blocking { get; init; } = [];

    /// <summary>Whether it would change anything, as far as is known.</summary>
    public bool IsOffered { get; init; } = true;

    /// <summary>Whether it changes something and nothing stops it.</summary>
    public bool IsOpen => IsOffered && Blocking.Count == 0;
}
