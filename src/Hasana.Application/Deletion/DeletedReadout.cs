using Hasana.Domain.People;

namespace Hasana.Application.Deletion;

/// <summary>What is read of one deleted item for the deleted list: its name, the name of the place it belongs to, null for an Organisation goal, who deleted it and when.</summary>
public sealed record DeletedReadout(long Id, string Name, string? WithinName, Person DeletedBy, DateTimeOffset DeletedAt)
{
    /// <summary>The deleted comment, task, project or project template to restore first; null while none is deleted.</summary>
    public DeletedContainer? DeletedWithin { get; init; }
}
