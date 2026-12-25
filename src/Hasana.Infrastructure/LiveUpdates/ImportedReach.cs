using Hasana.Domain.Goals;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.LiveUpdates;

/// <summary>What an import brought in, whose reach is wanted.</summary>
internal sealed record ImportedReach(IQueryable<Project> Projects, IQueryable<Portfolio> Portfolios, IQueryable<Goal> Goals, IQueryable<TaskItem> Tasks);
