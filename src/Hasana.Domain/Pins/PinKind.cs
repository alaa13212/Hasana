namespace Hasana.Domain.Pins;

/// <summary>What a Pin leads to.</summary>
public enum PinKind
{
    Project,

    Portfolio,

    Team,

    /// <summary>A named view of a project, or of a team's Intake or calendar.</summary>
    SavedView,
}
