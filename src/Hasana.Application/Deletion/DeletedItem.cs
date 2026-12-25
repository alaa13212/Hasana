using System.Text.Json.Serialization;
using Hasana.Application.People;
using Hasana.Domain.Deletion;

namespace Hasana.Application.Deletion;

/// <summary>One row of the deleted list, with the place it is in, null for an Organisation goal, and the deleted item to restore first while that is deleted too.</summary>
public sealed record DeletedItem(
    DeletedKind Kind,
    long Id,
    string Name,
    string? WithinName,
    PersonSummary DeletedBy,
    DateTimeOffset DeletedAt,
    DateTimeOffset PurgeAt,
    DeletedContainer? DeletedWithin)
{
    /// <summary>Whether something this item belongs to is deleted too.</summary>
    [JsonIgnore]
    public bool IsWithinDeleted => DeletedWithin is not null;

    /// <summary>The row of a deleted item of the kind <paramref name="kind" />.</summary>
    public static DeletedItem From(DeletedKind kind, DeletedReadout readout) =>
        new(kind, readout.Id, readout.Name, readout.WithinName, PersonSummary.From(readout.DeletedBy), readout.DeletedAt, DeletionRetention.PurgeAt(readout.DeletedAt), readout.DeletedWithin);
}
