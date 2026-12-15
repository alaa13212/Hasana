using Hasana.Application.Deletion;

namespace Hasana.Infrastructure.Deletion;

/// <summary>An expired item that could not be purged, and why.</summary>
internal readonly record struct PurgeFailure(DeletedKind Kind, long Id, Exception Reason);
