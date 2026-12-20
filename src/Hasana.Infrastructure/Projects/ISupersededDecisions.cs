using Hasana.Application.Decisions;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Keeps what Recorded decisions supersede, and tells those whose task Decisions come to be superseded or stand again.</summary>
internal interface ISupersededDecisions
{
    /// <summary>
    ///     What <paramref name="form" /> changes in what <paramref name="decision" />, read with its links, supersedes, keeping links to Decisions on tasks
    ///     the caller may not read; refused unless each decision added is another standing one of the project that does not supersede it along a chain.
    /// </summary>
    Task<SupersedingPlan> PlanAsync(RecordedDecision decision, RecordedDecisionContentBase form, CancellationToken cancellationToken);

    /// <summary>Makes <paramref name="plan" /> on <paramref name="decision" />, and while it stands records each decision it comes to supersede in the Project activity and tells of each task Decision it changes.</summary>
    Task ApplyAsync(RecordedDecision decision, SupersedingPlan plan, CancellationToken cancellationToken);

    /// <summary>The links of <paramref name="decision" />, read with its links, to decisions no other standing Recorded decision supersedes, which its withdrawing or reinstating changes.</summary>
    Task<IReadOnlyList<SupersededDecision>> SoleAsync(RecordedDecision decision, CancellationToken cancellationToken);

    /// <summary>Tells of each task Decision among <paramref name="links" /> that it is superseded again, or, when <paramref name="isStandingAgain" />, that it stands again.</summary>
    Task TellAsync(IReadOnlyList<SupersededDecision> links, bool isStandingAgain, CancellationToken cancellationToken);

    /// <summary>Names the Recorded decisions with <paramref name="decisionIds" /> and the Decisions of the requests with <paramref name="requestIds" /> as the caller sees them.</summary>
    Task<SupersededNames> ReadNamesAsync(IReadOnlyCollection<long> decisionIds, IReadOnlyCollection<long> requestIds, CancellationToken cancellationToken);
}
