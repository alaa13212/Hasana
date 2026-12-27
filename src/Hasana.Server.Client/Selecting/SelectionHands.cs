namespace Hasana.Server.Client.Selecting;

/// <summary>Whom every task of a Selection goes to: a person, in the team when it is given, a team alone, or nobody when both are null.</summary>
public readonly record struct SelectionHands(long? PersonId, long? TeamId)
{
    /// <summary>The name of the person; null for nobody.</summary>
    public string? PersonName { get; init; }

    /// <summary>The name of the team; null when none is given.</summary>
    public string? TeamName { get; init; }
}
