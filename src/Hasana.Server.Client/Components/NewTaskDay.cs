namespace Hasana.Server.Client.Components;

/// <summary>The day a new task begun on a calendar is due at first, and the element id of the button that began it.</summary>
public sealed record NewTaskDay(DateOnly Day, string ButtonId)
{
    /// <summary>The ids of the teams whose projects the task can go to.</summary>
    public IReadOnlyList<long> TeamIds { get; init; } = [];
}
