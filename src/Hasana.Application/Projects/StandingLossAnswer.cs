namespace Hasana.Application.Projects;

/// <summary>What a person answered when a change of a project was to take the Project role or required review of others.</summary>
public sealed class StandingLossAnswer
{
    /// <summary>The ids of the people the question listed.</summary>
    public IReadOnlyList<long> ListedPersonIds { get; set; } = [];

    /// <summary>Whether those who would lose something become Project members, which keeps it for them.</summary>
    public bool ShouldAddAsMembers { get; set; }

    /// <summary>The answer to a question that listed <paramref name="losses" />.</summary>
    public static StandingLossAnswer To(IReadOnlyList<StandingLoss> losses, bool shouldAddAsMembers) =>
        new() { ListedPersonIds = losses.Select(loss => loss.Person.Id).ToList(), ShouldAddAsMembers = shouldAddAsMembers };
}
