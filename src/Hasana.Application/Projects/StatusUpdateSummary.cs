using Hasana.Application.People;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>A Status update as a line of its project's history; <c>Author</c> is null for a Former Asana user.</summary>
public sealed record StatusUpdateSummary(long Id, StatusUpdateValue Value, string Title, PersonSummary? Author, DateTimeOffset PostedAt, bool IsEdited)
{
    /// <summary>Whether the update came from Asana.</summary>
    public bool IsImported { get; init; }

    /// <summary>The summary of <paramref name="update" />, whose author, when it has one, must be loaded.</summary>
    public static StatusUpdateSummary From(StatusUpdate update) =>
        new(update.Id, update.Value, update.Title, update.Author is null ? null : PersonSummary.Of(update.Author, update.IsByAgent), update.PostedAt, update.IsEdited)
        {
            IsImported = update.IsImported,
        };
}
