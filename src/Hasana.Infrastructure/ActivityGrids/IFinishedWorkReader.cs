using Hasana.Application.ActivityGrids;

namespace Hasana.Infrastructure.ActivityGrids;

/// <summary>
///     Reads finished work: tasks closed, subtasks among them only when they are assigned to someone other than their parent task's assignee, Milestones reached, Status updates posted, and
///     projects completed or reopened, by people, their Agents or GitHub, each kind once a day per task or project. What Rules, Hasana, guests or an import did is left out, and a task
///     opened again the same day.
/// </summary>
internal interface IFinishedWorkReader
{
    /// <summary>How much <paramref name="query" /> asks for was finished on each day, by kind, what the caller may not read without its kind.</summary>
    Task<IReadOnlyList<FinishedWorkCount>> CountAsync(FinishedWorkQuery query, CancellationToken cancellationToken);

    /// <summary>The years in which anything <paramref name="query" /> asks for was finished, latest first.</summary>
    Task<IReadOnlyList<int>> ReadYearsAsync(FinishedWorkQuery query, CancellationToken cancellationToken);

    /// <summary>What <paramref name="query" /> asks for that was finished and the caller may read, newest first, at most <paramref name="count" />; null for all of it.</summary>
    Task<IReadOnlyList<FinishedWorkView>> ListAsync(FinishedWorkQuery query, int? count, CancellationToken cancellationToken);
}
