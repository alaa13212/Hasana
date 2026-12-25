using System.Linq.Expressions;

namespace Hasana.Infrastructure.Teams;

/// <summary>Things that may keep a team from being deleted or retired, which of them the caller may read, and the path of the page of one, given its id; null when they have none.</summary>
internal readonly record struct Sought<T>(IQueryable<T> Items, Expression<Func<T, bool>> Readable, Func<long, string>? PathOf = null) where T : class;
