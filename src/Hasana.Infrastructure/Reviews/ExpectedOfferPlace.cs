namespace Hasana.Infrastructure.Reviews;

/// <summary>Where an Expected deliverable that is not on a task yet belongs: to work of the team with <paramref name="TeamId" />.</summary>
internal readonly record struct ExpectedOfferPlace(long TeamId)
{
    /// <summary>The id of the project it is for; null for another place.</summary>
    public long? ProjectId { get; init; }

    /// <summary>The id of the project template it is for; null for another place.</summary>
    public long? ProjectTemplateId { get; init; }
}
