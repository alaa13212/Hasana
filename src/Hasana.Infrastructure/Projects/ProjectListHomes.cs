using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Projects;

/// <summary>The homes a project's List shows, with the completion filter chosen and the window days.</summary>
internal sealed record ProjectListHomes(IQueryable<TaskHome> Homes, TaskFilter Filter, int WindowDays)
{
    /// <summary>The completion filter the homes were narrowed by.</summary>
    public required TaskFilter Applied { get; init; }

    /// <summary>The Backlog completion window; null where neither the filter nor the query uses a window.</summary>
    public int? OwnWindowDays { get; init; }
}
