using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Views;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Views;

internal sealed class SavedViewService(HasanaDbContext db, IProjectAccess access, ITeamRights rights, IStaleConditions stale, ICurrentSession session, TimeProvider clock) : ISavedViewService
{
    public async Task<PageDefault> GetDefaultAsync(SavedViewTarget target, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(target);
        RequireComplete(target);
        bool canSave = await MaySaveAsync(target, cancellationToken);
        SavedView? view = await DefaultsOf(target).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (view is null)
            return new PageDefault(null, canSave);

        FilterGroup? where = FilterAddress.Read(view.FilterText);
        await stale.MarkAsync(where, view.ProjectId, cancellationToken);
        return new PageDefault(SavedViewSummary.From(view, where), canSave);
    }

    public async Task SaveDefaultAsync(SaveDefaultForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form.Target);
        RequireComplete(form.Target);
        RefusalRules.Enforce(form.Settings);
        FilterRules.Enforce(form.Settings.Where);
        if (!await MaySaveAsync(form.Target, cancellationToken))
            throw new RefusedException(Refusal.SavedDefaultNotAllowed);

        SavedViewSettings settings = form.Settings.ForPage(form.Target.Page);
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            SavedView view = await DefaultsOf(form.Target).SingleOrDefaultAsync(cancellationToken) ?? Add(form.Target);
            settings.WriteTo(view);
            view.SavedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    private static void RequireComplete(SavedViewTarget target)
    {
        if (!target.IsComplete)
            throw new RefusedException(Refusal.InvalidSavedViewTarget);
    }

    /// <summary>Whether the caller may save the default of <paramref name="target" />; refuses when the page is unknown or the caller may not read it.</summary>
    private async Task<bool> MaySaveAsync(SavedViewTarget target, CancellationToken cancellationToken)
    {
        switch (target.Page)
        {
            case SavedViewPage.Project:
                Project project = await access.RequireReadAsync(target.ProjectId!.Value, cancellationToken);
                return await access.CanWorkAsync(project.TeamId, cancellationToken);
            case SavedViewPage.Intake:
                if (!await db.Teams.AnyAsync(team => team.Id == target.TeamId, cancellationToken))
                    throw new RefusedException(Refusal.UnknownTeam);

                return TriageRule.MayTriage(await rights.GetAsync(session.RequirePersonId(), target.TeamId!.Value, cancellationToken));
            default:
                return true;
        }
    }

    private IQueryable<SavedView> DefaultsOf(SavedViewTarget target)
    {
        long? ownerId = OwnerOf(target);
        return db.SavedViews.Where(view => view.IsDefault && view.Page == target.Page && view.ProjectId == target.ProjectId && view.TeamId == target.TeamId && view.OwnerId == ownerId);
    }

    private SavedView Add(SavedViewTarget target)
    {
        SavedView view = new()
        {
            IsDefault = true,
            Page = target.Page,
            ProjectId = target.ProjectId,
            TeamId = target.TeamId,
            OwnerId = OwnerOf(target),
        };
        db.SavedViews.Add(view);
        return view;
    }

    /// <summary>The person a page's default belongs to: the caller for their own My Tasks and Inbox, nobody for a shared page.</summary>
    private long? OwnerOf(SavedViewTarget target) => target.Page is SavedViewPage.MyTasks or SavedViewPage.Inbox ? session.RequirePersonId() : null;
}
