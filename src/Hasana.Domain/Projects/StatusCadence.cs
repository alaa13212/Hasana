namespace Hasana.Domain.Projects;

/// <summary>How often a Delivery project or a goal owes a Status update, in calendar periods.</summary>
public enum StatusCadence
{
    Off,
    Weekly,
    EveryTwoWeeks,
    Monthly,

    /// <summary>In quarters of the goal year, for a goal only.</summary>
    Quarterly,
}
