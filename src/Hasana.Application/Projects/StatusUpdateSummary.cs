using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A Status update as a line of its project's history.</summary>
public sealed record StatusUpdateSummary(long Id, StatusUpdateValue Value, string Title, PersonSummary Author, DateTimeOffset PostedAt, bool IsEdited, bool IsImported)
{
    /// <summary>The summary of <paramref name="update" />, whose author must be loaded.</summary>
    public static StatusUpdateSummary From(StatusUpdate update) =>
        new(update.Id, update.Value, update.Title, PersonSummary.Of(update.Author, update.IsByAgent), update.PostedAt, update.IsEdited, update.IsImported);
}
