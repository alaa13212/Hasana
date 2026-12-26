using Hasana.Application.Reports;
using Hasana.Application.SignIn;
using Hasana.Domain.Reviews;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Reports;

internal sealed class ReportAskReader(HasanaDbContext db, ICurrentSession session) : IReportAskReader
{
    public Task<IReadOnlyList<ReviewerAsk>> ReadAsync(IQueryable<RoundAsk> asks, CancellationToken cancellationToken) => ReadAsync(new ReviewerAsks(asks, db.People), cancellationToken);

    public Task<IReadOnlyList<ReviewerAsk>> ReadPassedAsync(IQueryable<RoundAsk> firstAsks, CancellationToken cancellationToken)
    {
        IQueryable<long> counted = firstAsks.Select(ask => ask.Id);
        return ReadAsync(db.RoundAsks.Where(ask => counted.Contains(ask.FirstAskId ?? ask.Id)), cancellationToken);
    }

    public Task<IReadOnlyList<ReviewerAsk>> ReadGivenAsync(IReadOnlyCollection<long> teamIds, ReportWindow window, CancellationToken cancellationToken)
    {
        IQueryable<long> counted = db.RoundAsks.Where(ask => ask.FirstAskId == null).AskedIn(window.Start, window.End).Select(ask => ask.Id);
        IQueryable<TeamMembership> seats = db.TeamMemberships.Where(membership => teamIds.Contains(membership.TeamId) && membership.Role != TeamRole.Guest);
        IQueryable<RoundAsk> asks = db.RoundAsks.Where(ask => counted.Contains(ask.FirstAskId ?? ask.Id)
                                                              && ((ask.TeamId != null && teamIds.Contains(ask.TeamId.Value))
                                                                  || seats.Any(seat => seat.PersonId == ask.PersonId)
                                                                  || db.TeamDepartures.Any(departure => departure.PersonId == ask.PersonId && teamIds.Contains(departure.TeamId)
                                                                                                                                          && departure.LeftAt >= ask.AskedAt)));
        return ReadAsync(new ReviewerAsks(asks, db.People.Where(person => seats.Any(seat => seat.PersonId == person.Id))), cancellationToken);
    }

    private async Task<IReadOnlyList<ReviewerAsk>> ReadAsync(ReviewerAsks reviewers, CancellationToken cancellationToken)
    {
        IQueryable<long> current = reviewers.People.Where(person => person.DeactivatedAt == null).Select(person => person.Id);
        IQueryable<long> nameable = await NameableAsync(cancellationToken);
        List<ReviewerReading> asks = await reviewers.Asks.OrderBy(ask => ask.Id)
            .Select(ask => new ReviewerReading(
                ask.TaskId,
                ask.FirstAskId ?? ask.Id,
                new AskTimes(ask.Id, ask.AskedAt, ask.DueDate, ask.EndedAt, ask.AnsweredAt, ask.IsPassedOn),
                new ReviewerReadout(
                    new Askee(ask.PersonId, ask.TeamId),
                    ask.PersonId != null ? ask.Person!.Name : ask.Team!.Name,
                    ask.PersonId != null && current.Contains(ask.PersonId.Value),
                    ask.PersonId != null && nameable.Contains(ask.PersonId.Value))))
            .ToListAsync(cancellationToken);
        return asks.Select(ask => ask.ToAsk()).ToList();
    }

    /// <summary>The ids of the people whose figures the caller may see: their own and, while named figures are on, those of the people but Guests of the teams they lead and below, or everyone's for a workspace admin.</summary>
    private async Task<IQueryable<long>> NameableAsync(CancellationToken cancellationToken)
    {
        long callerId = session.RequirePersonId();
        IQueryable<long> own = db.People.Where(person => person.Id == callerId).Select(person => person.Id);
        if (!await db.Organisations.AnyAsync(organisation => organisation.HasNamedFigures, cancellationToken))
            return own;

        WorkspaceStanding standing = await db.ReadStandingAsync(callerId, cancellationToken);
        if (standing.IsWorkspaceAdmin)
            return db.People.Select(person => person.Id);

        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        long[] led = tree.TeamIds.Where(teamId => tree.RightsIn(teamId, standing).Has(TeamRight.Lead)).ToArray();
        return db.People.Where(person => person.Id == callerId || db.TeamMemberships.Any(membership => membership.PersonId == person.Id && membership.Role != TeamRole.Guest && led.Contains(membership.TeamId)))
            .Select(person => person.Id);
    }
}
