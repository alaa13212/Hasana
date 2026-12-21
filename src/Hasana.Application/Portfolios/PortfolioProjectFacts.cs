using Hasana.Application.People;
using Hasana.Application.Projects;

namespace Hasana.Application.Portfolios;

/// <summary>
///     What the columns of a portfolio's table say of a project beside its team, counting only tasks the reader may read: a Backlog has no <c>Milestones</c>,
///     <c>LastStatusUpdateAt</c> or <c>StartDate</c>, and the two task counts are of open tasks the project lists.
/// </summary>
public sealed record PortfolioProjectFacts(
    PersonSummary? Owner,
    MilestoneProgress? Milestones,
    int LateTaskCount,
    DateTimeOffset? LastStatusUpdateAt,
    DateOnly? StartDate,
    int WaitingInIntakeCount);
