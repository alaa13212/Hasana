using Hasana.Application.People;

namespace Hasana.Application.Projects;

/// <summary>A Status update of a project or a goal as a line of its history.</summary>
public interface IStatusUpdateSummary<out TValue> where TValue : struct, Enum
{
    long Id { get; }

    TValue Value { get; }

    /// <summary>The title; empty for one that closed a goal and was given none.</summary>
    string Title { get; }

    /// <summary>The person who posted it; null for a Former Asana user, and for the update an import made to close a goal, which is not <see cref="IsImported" />.</summary>
    PersonSummary? Author { get; }

    DateTimeOffset PostedAt { get; }

    bool IsEdited { get; }

    /// <summary>Whether it came from Asana.</summary>
    bool IsImported { get; }
}
