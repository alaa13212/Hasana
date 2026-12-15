using Hasana.Application.People;

namespace Hasana.Application.Deletion;

/// <summary>One row of the deleted list, with the place it is in, which has to be restored first when it is deleted too.</summary>
public sealed record DeletedItem(
    DeletedKind Kind,
    long Id,
    string Name,
    string WithinName,
    PersonSummary DeletedBy,
    DateTimeOffset DeletedAt,
    DateTimeOffset PurgeAt,
    bool IsWithinDeleted);
