namespace Hasana.Application.Goals;

/// <summary>Whose goals a list shows.</summary>
public enum GoalScope
{
    /// <summary>The Organisation goals.</summary>
    Organisation,

    /// <summary>The goals of one team.</summary>
    Team,

    /// <summary>The goals the caller owns.</summary>
    Mine,
}
