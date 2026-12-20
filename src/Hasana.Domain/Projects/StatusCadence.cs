namespace Hasana.Domain.Projects;

/// <summary>How often a Delivery project owes a Status update, in calendar weeks and months.</summary>
public enum StatusCadence
{
    Off,
    Weekly,
    EveryTwoWeeks,
    Monthly,
}
