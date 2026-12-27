using Hasana.Application.Pins;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Visibility;
using Hasana.Domain.Extensions;
using Hasana.Domain.Pins;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Positions;
using Hasana.Domain.Projects;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Pins;

internal sealed class PinService(HasanaDbContext db, ICurrentSession session, IVisibility visibility) : IPinService
{
    public async Task<IReadOnlyList<PinListing>> GetPinsAsync(CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<Project> projects = db.Projects.Where(scope.Projects);
        IQueryable<Portfolio> portfolios = db.Portfolios.Where(scope.Portfolios);
        return await InOrder(session.RequirePersonId())
            .Where(pin => pin.TeamId != null
                          || projects.Any(project => project.Id == pin.ProjectId || project.Id == pin.SavedView!.ProjectId)
                          || portfolios.Any(portfolio => portfolio.Id == pin.PortfolioId)
                          || pin.SavedView!.TeamId != null)
            .Select(PinListing.FROM_PIN).ToListAsync(cancellationToken);
    }

    public async Task PinAsync(NewPinForm form, CancellationToken cancellationToken)
    {
        await RequirePinnableAsync(form.Subject, cancellationToken);
        long personId = session.RequirePersonId();
        await db.ChangeHoldingPersonAsync(personId, async () =>
        {
            List<Pin> own = await InOrder(personId).ToListAsync(cancellationToken);
            if (Find(own, form.Subject) is not null)
                return;

            Pin added = new()
            {
                PersonId = personId,
                Position = own.Count + 1,
                ProjectId = form.Subject.ProjectId,
                PortfolioId = form.Subject.PortfolioId,
                TeamId = form.Subject.TeamId,
                SavedViewId = form.Subject.SavedViewId,
            };
            Pin? before = form.Before is { } next ? Find(own, next) : null;
            own.Insert(before is null ? own.Count : own.IndexOf(before), added);
            PositionedList.Number(own);
            db.Pins.Add(added);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public Task UnpinAsync(PinSubject subject, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            if (await db.Pins.SingleOrDefaultAsync(Pin.IsOf(personId, subject), cancellationToken) is not { } pin)
                return;

            db.Pins.Remove(pin);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public Task MovePinAsync(MovePinForm form, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        return db.ChangeHoldingPersonAsync(personId, async () =>
        {
            List<Pin> own = await InOrder(personId).ToListAsync(cancellationToken);
            if (Find(own, form.Subject) is not { } moved || Find(own, form.PlaceOf) is not { } there)
                return;

            own.Move(moved, own.IndexOf(there) - own.IndexOf(moved));
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    private static Pin? Find(List<Pin> own, PinSubject subject) =>
        own.Find(pin => (pin.ProjectId, pin.PortfolioId, pin.TeamId, pin.SavedViewId) == (subject.ProjectId, subject.PortfolioId, subject.TeamId, subject.SavedViewId));

    private IQueryable<Pin> InOrder(long personId) => db.Pins.Where(pin => pin.PersonId == personId).OrderBy(pin => pin.Position).ThenBy(pin => pin.Id);

    /// <summary>Refuses what is unknown to the caller, and a view that no link opens.</summary>
    private async Task RequirePinnableAsync(PinSubject subject, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<Project> projects = db.Projects.Where(scope.Projects);
        (bool isKnown, Refusal refusal) = subject.Kind switch
        {
            PinKind.Project => (await projects.AnyAsync(project => project.Id == subject.Id, cancellationToken), Refusal.UnknownProject),
            PinKind.Portfolio => (await db.Portfolios.Where(scope.Portfolios).AnyAsync(portfolio => portfolio.Id == subject.Id, cancellationToken), Refusal.UnknownPortfolio),
            PinKind.Team => (await db.Teams.AnyAsync(team => team.Id == subject.Id, cancellationToken), Refusal.UnknownTeam),
            _ => (await db.SavedViews.AnyAsync(view => view.Id == subject.Id && (view.TeamId != null || projects.Any(project => project.Id == view.ProjectId)), cancellationToken), Refusal.UnknownNamedView),
        };
        if (!isKnown)
            throw new RefusedException(refusal);
    }
}
