using Hasana.Application.Decisions;
using Hasana.Domain.Projects;

namespace Hasana.Infrastructure.Projects;

/// <summary>Keeps what Recorded decisions supersede.</summary>
internal interface ISupersededDecisions
{
    /// <summary>
    ///     What <paramref name="form" /> changes in what <paramref name="decision" />, read with its links, supersedes, keeping links to Decisions on tasks
    ///     the caller may not read; refused unless each decision added is another standing one of the project that does not supersede it along a chain.
    /// </summary>
    Task<SupersedingPlan> PlanAsync(RecordedDecision decision, RecordedDecisionContentBase form, CancellationToken cancellationToken);

    /// <summary>Makes <paramref name="plan" /> on <paramref name="decision" />, and while it stands records each decision it comes to supersede in the Project activity and tells of each task Decision it changes.</summary>
    Task ApplyAsync(RecordedDecision decision, SupersedingPlan plan, CancellationToken cancellationToken);

    /// <summary>The links of <paramref name="decision" />, read with its links, to decisions no other standing Recorded decision supersedes, which its withdrawing changes.</summary>
    Task<IReadOnlyList<SupersededDecision>> SoleAsync(RecordedDecision decision, CancellationToken cancellationToken);

    /// <summary>
    ///     Takes off the links of <paramref name="decision" />, withdrawn and read with its links, to decisions another standing Recorded decision came to
    ///     supersede meanwhile, which that one keeps once it is reinstated, and returns them.
    /// </summary>
    Task<IReadOnlyList<SupersededDecision>> DropSupersededElsewhereAsync(RecordedDecision decision, CancellationToken cancellationToken);
}
