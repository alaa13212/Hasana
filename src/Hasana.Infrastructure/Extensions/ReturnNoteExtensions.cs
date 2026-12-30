using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Reads the notes with which assignees returned tasks to an Intake.</summary>
internal static class ReturnNoteExtensions
{
    /// <summary>The kinds of entry that return a task to an Intake or end that, which sending it on to another team does not.</summary>
    private static readonly ActivityKind[] RETURNING_OR_ENDING = ActivityKindExtensions.PLACING_KINDS.Except([ActivityKind.AssignedToTeam, ActivityKind.Forwarded]).ToArray();

    /// <summary>The note each of the tasks with <paramref name="taskIds" />, all in an Intake, was last returned with, by its id; nothing for one not returned since it was last with a person.</summary>
    public static async Task<IReadOnlyDictionary<long, string>> ReadReturnNotesAsync(this HasanaDbContext db, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return new Dictionary<long, string>();

        return await db.TaskActivities.AsNoTracking()
            .Where(entry => taskIds.Contains(entry.TaskId) && entry.Kind == ActivityKind.ReturnedToIntake
                                                           && !db.TaskActivities.Any(later => later.TaskId == entry.TaskId && later.Id > entry.Id && RETURNING_OR_ENDING.Contains(later.Kind)))
            .ToDictionaryAsync(entry => entry.TaskId, entry => entry.To ?? string.Empty, cancellationToken);
    }
}
