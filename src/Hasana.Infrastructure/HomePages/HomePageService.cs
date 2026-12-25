using Hasana.Application.HomePages;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.HomePages;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.HomePages;

internal sealed class HomePageService(HasanaDbContext db, ICurrentSession session) : IHomePageService
{
    public async Task<WidgetArrangement> GetArrangementAsync(CancellationToken cancellationToken) =>
        ArrangementOf(await FindAsync(session.RequirePersonId(), cancellationToken));

    public Task MoveWidgetAsync(MoveWidgetForm form, CancellationToken cancellationToken) =>
        ChangeHeldAsync(form, held => held.Moved(form.Kind, form.Before), cancellationToken);

    public Task SizeWidgetAsync(SizeWidgetForm form, CancellationToken cancellationToken) =>
        ChangeHeldAsync(form, held => held.Sized(form.Kind, form.IsFullWidth), cancellationToken);

    public async Task TickTeamsAsync(WidgetTeamsForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TeamTree tree = await db.ReadTeamTreeAsync(cancellationToken);
        if (!form.TeamIds.All(tree.Contains))
            throw new RefusedException(Refusal.UnknownTeam);

        bool isInNoTeam = tree.TeamsWith(TeamRight.WorkOnProjects, await db.ReadStandingAsync(session.RequirePersonId(), cancellationToken)).Length == 0;
        await ChangeTeamsAsync(form, held => isInNoTeam && held.HasNoneTicked(form.Kind) ? held.WithFirstPick(form.TeamIds) : held.WithTeamsTicked(form.Kind, form.TeamIds), cancellationToken);
    }

    public Task UntickTeamAsync(WidgetTeamForm form, CancellationToken cancellationToken) =>
        ChangeTeamsAsync(form, held => held.WithTeamUnticked(form.Kind, form.TeamId), cancellationToken);

    public Task FollowOwnTeamsAsync(WidgetForm form, CancellationToken cancellationToken) =>
        ChangeTeamsAsync(form, held => held.FollowingOwnTeams(form.Kind), cancellationToken);

    public Task AddWidgetAsync(WidgetForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return ChangeAsync(held => held.Added(form.Kind), cancellationToken);
    }

    public Task<WidgetArrangement> RemoveWidgetAsync(WidgetForm form, CancellationToken cancellationToken) =>
        ChangeHeldAsync(form, held => held.Without(form.Kind), cancellationToken);

    public Task PutWidgetBackAsync(PutWidgetBackForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (!form.Earlier.Holds(form.Kind))
            throw new RefusedException(Refusal.UnknownWidget);

        return ChangeAsync(held => held.PutBack(form.Kind, form.Earlier), cancellationToken);
    }

    public Task<WidgetArrangement> ResetAsync(CancellationToken cancellationToken) => ChangeAsync(_ => WidgetArrangement.START, cancellationToken);

    public Task UndoResetAsync(UndoHomePageResetForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return ChangeAsync(held => held.IsChanged ? throw new RefusedException(Refusal.HomePageChangedSince) : form.Earlier, cancellationToken);
    }

    private static WidgetArrangement ArrangementOf(HomePage? page) => page?.ToArrangement() ?? WidgetArrangement.START;

    private Task<HomePage?> FindAsync(long personId, CancellationToken cancellationToken) =>
        db.HomePages.Include(page => page.Widgets).SingleOrDefaultAsync(page => page.PersonId == personId, cancellationToken);

    /// <summary>As <see cref="ChangeHeldAsync" />, for a Widget about teams only.</summary>
    private Task<WidgetArrangement> ChangeTeamsAsync(WidgetForm form, Func<WidgetArrangement, WidgetArrangement> change, CancellationToken cancellationToken) =>
        form.Kind.IsAboutTeams() ? ChangeHeldAsync(form, change, cancellationToken) : throw new RefusedException(Refusal.UnknownWidget);

    /// <summary>As <see cref="ChangeAsync" />, once the page is found to hold the Widget <paramref name="form" /> names.</summary>
    private Task<WidgetArrangement> ChangeHeldAsync(WidgetForm form, Func<WidgetArrangement, WidgetArrangement> change, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        return ChangeAsync(held => held.Holds(form.Kind) ? change(held) : throw new RefusedException(Refusal.WidgetNotOnHomePage), cancellationToken);
    }

    /// <summary>Holds the caller's Home page while <paramref name="change" /> arranges it anew, keeping nothing of one that is as every page begins, and returns the arrangement it had.</summary>
    private async Task<WidgetArrangement> ChangeAsync(Func<WidgetArrangement, WidgetArrangement> change, CancellationToken cancellationToken)
    {
        long personId = session.RequirePersonId();
        WidgetArrangement earlier = WidgetArrangement.START;
        await db.ChangeHoldingPersonAsync(personId, async () =>
        {
            HomePage? page = await FindAsync(personId, cancellationToken);
            earlier = ArrangementOf(page);
            WidgetArrangement next = change(earlier);
            if (next.IsChanged)
                (page ?? db.HomePages.Add(new HomePage { PersonId = personId }).Entity).Arrange(next);
            else if (page is not null)
                db.HomePages.Remove(page);

            await db.SaveChangesAsync(cancellationToken);
        });
        return earlier;
    }
}
