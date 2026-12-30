using Hasana.Application.Projects;
using Hasana.Application.Refusals;

namespace Hasana.Server.Client.Components;

/// <summary>A move of a project to another team that the person is asked about.</summary>
internal sealed class TeamMove(long teamId, string teamName)
{
    public long TeamId { get; } = teamId;

    public string TeamName { get; } = teamName;

    /// <summary>Who loses their Project role or required review by it; null while that is not known.</summary>
    public IReadOnlyList<StandingLoss>? Losses { get; set; }

    /// <summary>Why it can not be told who loses something; null when it can.</summary>
    public Refusal? Refusal { get; set; }

    /// <summary>Whether looking for who loses something failed or took too long.</summary>
    public bool IsUnchecked { get; set; }

    /// <summary>Whether those who would lose something become Project members instead.</summary>
    public bool ShouldKeep { get; set; } = true;
}
