using Hasana.Application.Search;

namespace Hasana.Infrastructure.Search;

/// <summary>The rows a search looks through for one kind of result and how a row is shown.</summary>
internal sealed record SearchSource<TRow, TResult>(SearchKind Kind, IQueryable<TRow> Rows, Func<TRow, TResult> Show);
