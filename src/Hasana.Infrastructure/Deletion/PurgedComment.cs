using Hasana.Application.LiveUpdates;

namespace Hasana.Infrastructure.Deletion;

/// <summary>A deleted comment being purged: its id, its rows and what watches its place.</summary>
internal sealed record PurgedComment<TComment>(long Id, IQueryable<TComment> Rows, LiveItem Watcher);
