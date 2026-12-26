namespace Hasana.Application.ActivityGrids;

/// <summary>What kind of item an Activity grid is on.</summary>
public enum ActivityGridSubjectKind
{
    Project,

    /// <summary>A team, with the teams below it.</summary>
    Team,

    /// <summary>A portfolio, with the portfolios nested in it at any depth.</summary>
    Portfolio,

    /// <summary>The whole organisation.</summary>
    Organisation,
}
