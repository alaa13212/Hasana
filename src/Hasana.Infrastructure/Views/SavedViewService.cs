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
        bool canSave = await RequireKnownAsync(target, cancellationToken);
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
        if (!await RequireKnownAsync(form.Target, cancellationToken))
            throw new RefusedException(Refusal.SavedDefaultNotAllowed);

        string? filterText = FilterAddress.Write(Cleared(form.Settings.Where));
        await db.ChangeResolvingConflictsAsync(async () =>
        {
            SavedView view = await DefaultsOf(form.Target).SingleOrDefaultAsync(cancellationToken) ?? Add(form.Target);
            view.FilterText = filterText;
            Fill(view, form.Settings);
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    private static void RequireComplete(SavedViewTarget target)
    {
        if (!target.IsComplete)
            throw new RefusedException(Refusal.InvalidSavedViewTarget);
    }

    private static FilterGroup? Cleared(FilterGroup? filter)
    {
        if (filter is null)
            return null;

        filter.Conditions.ForEach(condition => condition.IsUnavailable = false);
        filter.Groups.ForEach(group => Cleared(group));
        return filter;
    }

    /// <summary>Whether the caller may save the default of <paramref name="target" />; refuses when the page is unknown or unreadable.</summary>
    private async Task<bool> RequireKnownAsync(SavedViewTarget target, CancellationToken cancellationToken)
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
        long? ownerId = target.Page is SavedViewPage.MyTasks or SavedViewPage.Inbox ? session.RequirePersonId() : null;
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
            OwnerId = target.Page is SavedViewPage.MyTasks or SavedViewPage.Inbox ? session.RequirePersonId() : null,
        };
        db.SavedViews.Add(view);
        return view;
    }

    private void Fill(SavedView view, SavedViewSettings settings)
    {
        view.Layout = settings.Layout;
        view.CompletionFilter = settings.CompletionFilter;
        view.WindowDays = settings.WindowDays;
        view.Since = settings.Since;
        view.Sort = settings.Sort;
        view.IsSortDescending = settings.IsSortDescending;
        view.IsDoneGrouped = settings.IsDoneGrouped;
        view.Queue = settings.Queue;
        view.SavedAt = clock.GetUtcNow();
    }
}
