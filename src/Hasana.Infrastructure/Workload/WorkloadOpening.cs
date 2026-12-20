using Hasana.Application.Workload;
using Hasana.Infrastructure.Extensions;

namespace Hasana.Infrastructure.Workload;

/// <summary>
///     A Workload the caller may open: its team or portfolio and that one's name, the ids of the projects in its view that the caller may read, and on a
///     team's Workload the team with every team below it; null on a portfolio's.
/// </summary>
internal sealed record WorkloadOpening(WorkloadScope Scope, string Name, IQueryable<long> ViewedProjectIds, TeamSubtree? Teams);
