using Hasana.Domain.Projects;
using Hasana.Domain.Reviews;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Query;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Finds decisions by whether a standing Recorded decision supersedes them, and reads the standing ones that do.</summary>
internal static class SupersedingQueryExtensions
{
    /// <summary>The <paramref name="decisions" /> a Recorded decision not withdrawn supersedes or, unless <paramref name="isSuperseded" />, that none does.</summary>
    /// <remarks>Each choice is its own <c>EXISTS</c> or <c>NOT EXISTS</c>, which the database joins; comparing one with a bound flag makes it test every row.</remarks>
    public static IQueryable<T> Superseded<T>(this IQueryable<T> decisions, bool isSuperseded = true) where T : class, ISupersedable =>
        isSuperseded
            ? decisions.Where(decision => decision.SupersededBy.Any(link => link.Decision.WithdrawnAt == null))
            : decisions.Where(decision => !decision.SupersededBy.Any(link => link.Decision.WithdrawnAt == null));

    /// <summary>The <paramref name="rounds" /> whose Decision request a Recorded decision not withdrawn supersedes or, unless <paramref name="isSuperseded" />, that none does.</summary>
    public static IQueryable<DecisionRound> OfSupersededRequests(this IQueryable<DecisionRound> rounds, bool isSuperseded = true) =>
        isSuperseded
            ? rounds.Where(round => round.Request.SupersededBy.Any(link => link.Decision.WithdrawnAt == null))
            : rounds.Where(round => !round.Request.SupersededBy.Any(link => link.Decision.WithdrawnAt == null));

    /// <summary>The <paramref name="decisions" /> read with the links of the Recorded decisions not withdrawn that supersede them, and those decisions.</summary>
    public static IIncludableQueryable<T, RecordedDecision> IncludeSuperseding<T>(this IQueryable<T> decisions) where T : class, ISupersedable =>
        decisions.Include(decision => decision.SupersededBy.Where(link => link.Decision.WithdrawnAt == null)).ThenInclude(link => link.Decision);

    /// <summary>As <see cref="IncludeSuperseding{T}" />, for the decisions <paramref name="query" /> includes last.</summary>
    public static IIncludableQueryable<TEntity, RecordedDecision> ThenIncludeSuperseding<TEntity, T>(this IIncludableQueryable<TEntity, T> query) where TEntity : class where T : ISupersedable =>
        query.ThenInclude(decision => decision.SupersededBy.Where(link => link.Decision.WithdrawnAt == null)).ThenInclude(link => link.Decision);
}
