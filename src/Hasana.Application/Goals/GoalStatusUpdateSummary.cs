using System.Linq.Expressions;
using Hasana.Application.People;
using Hasana.Application.Projects;
using Hasana.Domain.Goals;

namespace Hasana.Application.Goals;

/// <summary>A goal's Status update as a line of its history; <c>Author</c> is null for an imported one that names nobody Hasana knows and for one an import made to close the goal.</summary>
public sealed record GoalStatusUpdateSummary(long Id, GoalStatus Value, string Title, PersonSummary? Author, DateTimeOffset PostedAt, bool IsEdited) : IStatusUpdateSummary<GoalStatus>
{
    /// <summary>The summary of a goal's Status update, as the database reads it without the update's text.</summary>
    public static readonly Expression<Func<GoalStatusUpdate, GoalStatusUpdateSummary>> FROM_STATUS_UPDATE = update =>
        new GoalStatusUpdateSummary(update.Id, update.Value, update.Title, update.Author == null ? null : PersonSummary.From(update.Author), update.PostedAt, update.IsEdited)
        {
            IsImported = update.IsImported,
        };

    /// <summary>The summary of a goal's Status update whose author, when it has one, is loaded.</summary>
    internal static readonly Func<GoalStatusUpdate, GoalStatusUpdateSummary> SUMMARY_OF = FROM_STATUS_UPDATE.Compile();

    /// <summary>Whether the update came from Asana.</summary>
    public bool IsImported { get; init; }
}
