using Hasana.Application.LiveUpdates;
using Microsoft.EntityFrameworkCore.Query;

namespace Hasana.Infrastructure.Changes;

/// <summary>The rows, property updates and live-update targets of a bulk update.</summary>
internal readonly record struct BulkUpdate<T>(IQueryable<T> Rows, Action<UpdateSettersBuilder<T>> Set, IReadOnlyList<LiveItem> Reaches);
