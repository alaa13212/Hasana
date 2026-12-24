using System.Linq.Expressions;
using Hasana.Domain.Reviews;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reports;

/// <summary>The asks a Report counts, each once, and the times it counts each by.</summary>
internal readonly record struct CountedAsks(IQueryable<RoundAsk> Asks, Expression<Func<RoundAsk, AskTimes>> TimesOf)
{
    /// <summary>
    ///     The reviews and decisions asked on the tasks with <paramref name="taskIds" />, each once however many it was handed over or routed to: asked when it
    ///     was first, and due, ended and answered as its last ask was.
    /// </summary>
    public static CountedAsks OfReviews(HasanaDbContext db, IQueryable<long> taskIds) => new(
        db.RoundAsks.Where(ask => ask.FirstAskId == null && taskIds.Contains(ask.TaskId)),
        first => db.RoundAsks.Where(ask => ask.Id == first.Id || ask.FirstAskId == first.Id)
            .OrderByDescending(ask => ask.EndedAt == null).ThenByDescending(ask => ask.EndedAt).ThenByDescending(ask => ask.Id)
            .Select(last => new AskTimes(first.Id, first.AskedAt, last.DueDate, last.EndedAt, last.AnsweredAt, last.IsPassedOn))
            .First());

    /// <summary>The times of the first <paramref name="count" /> asks after the one with the id <paramref name="after" />, by id.</summary>
    public Task<List<AskTimes>> ReadPageAsync(long after, int count, CancellationToken cancellationToken) =>
        Asks.Where(ask => ask.Id > after).OrderBy(ask => ask.Id).Select(TimesOf).Take(count).ToListAsync(cancellationToken);
}
