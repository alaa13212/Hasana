using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Tells those whose task Decisions come to be superseded or stand again.</summary>
internal interface ISupersedingNotices
{
    /// <summary>Tells of each task Decision among <paramref name="links" /> that it is superseded again, or, when <paramref name="isStandingAgain" />, that it stands again.</summary>
    Task TellAsync(IReadOnlyList<SupersededDecision> links, bool isStandingAgain, CancellationToken cancellationToken);
}
