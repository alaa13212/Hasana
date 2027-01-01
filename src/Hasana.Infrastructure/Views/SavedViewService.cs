using Hasana.Application.Filtering;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Teams;
using Hasana.Application.Validation;
using Hasana.Application.Views;
using Hasana.Application.Visibility;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Views;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Projects;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Views;

internal sealed class SavedViewService(HasanaDbContext db, IVisibility visibility, IProjectAccess access, ITeamRights rights, IStaleConditions stale, ICurrentSession session, TimeProvider clock) : ISavedViewService
{
    public async Task<PageDefault> GetDefaultAsync(SavedViewTarget target, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(target);
        RequireComplete(target);
        bool canSave = await MaySaveAsync(target, cancellationToken);
        SavedView? view = await DefaultsOf(target).AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (view is null)
            return new PageDefault(null, canSave);

        await LeaveOutGoneFieldsAsync(view, cancellationToken);
        return new PageDefault(SavedViewSummary.From(view, await ReadFilterAsync(view, cancellationToken)), canSave);
    }

    public async Task SaveDefaultAsync(SaveDefaultForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form.Target);
        RequireComplete(form.Target);
        RefusalRules.Enforce(form.Settings);
        FilterRules.EnforceTasks(form.Settings.Where);
        if (!await MaySaveAsync(form.Target, cancellationToken))
            throw new RefusedException(Refusal.SavedDefaultNotAllowed);

        SavedViewSettings settings = form.Settings.ForPage(form.Target.Page);
        await ChangeHoldingPageAsync(form.Target, async () =>
        {
            SavedView? current = await DefaultsOf(form.Target).SingleOrDefaultAsync(cancellationToken);
            if (current is not null && !SavedView.IsDefaultName(current.Name))
            {
                await UnmarkDefaultAsync(current, cancellationToken);
                current = null;
            }

            SavedView view = current ?? await AddDefaultAsync(form.Target, cancellationToken);
            settings.WriteTo(view);
            view.SavedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
        });
    }

    public async Task<PageViews> GetViewsAsync(SavedViewTarget target, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(target);
        RequireViews(target);
        bool canSave = await MaySaveAsync(target, cancellationToken);
        List<SavedView> views = await Scope(target).AsNoTracking().OrderByDescending(view => view.IsDefault).ThenBy(view => view.Name.ToLower()).ThenBy(view => view.Id).ToListAsync(cancellationToken);
        return new PageViews(views.Select(ViewListing.From).ToList(), canSave);
    }

    public async Task<FoundView> GetViewAsync(ViewReference reference, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(reference.Target);
        RequireViews(reference.Target);
        await RequireReadAsync(reference.Target, cancellationToken);
        SavedView? view = await Scope(reference.Target).AsNoTracking().SingleOrDefaultAsync(found => found.Id == reference.ViewId, cancellationToken);
        if (view is null)
            return FoundView.None;

        await LeaveOutGoneFieldsAsync(view, cancellationToken);
        return FoundView.From(view, await ReadFilterAsync(view, cancellationToken));
    }

    public async Task<long> CreateViewAsync(NewViewForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form.Target);
        RequireViews(form.Target);
        RefusalRules.Enforce(form);
        RefusalRules.Enforce(form.Settings);
        FilterRules.EnforceTasks(form.Settings.Where);
        await RequireMaySaveAsync(form.Target, cancellationToken);
        long id = 0;
        await ChangeHoldingPageAsync(form.Target, async () =>
        {
            SavedView view = await AddNamedAsync(form.Target, form.Name.Trim(), cancellationToken);
            form.Settings.ForPage(form.Target.Page).WriteTo(view);
            view.SavedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
            id = view.Id;
        });
        return id;
    }

    public async Task ChangeViewAsync(ChangeViewForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form.Settings);
        FilterRules.EnforceTasks(form.Settings.Where);
        await ChangeExistingAsync(form, async view =>
        {
            form.Settings.ForPage(form.Target.Page).WriteTo(view);
            view.SavedAt = clock.GetUtcNow();
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    public async Task RenameViewAsync(RenameViewForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await ChangeExistingAsync(form, async view =>
        {
            string name = form.Name.Trim();
            await RequireNameFreeAsync(new NameCheck(form.Target, view.Id, name), cancellationToken);
            view.Name = name;
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);
    }

    public Task DeleteViewAsync(ViewReference reference, CancellationToken cancellationToken) =>
        ChangeExistingAsync(reference, async view =>
        {
            db.SavedViews.Remove(view);
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);

    public Task SetDefaultViewAsync(ViewReference reference, CancellationToken cancellationToken) =>
        ChangeExistingAsync(reference, async view =>
        {
            if (view.IsDefault)
                return;

            SavedView? current = await DefaultsOf(reference.Target).SingleOrDefaultAsync(cancellationToken);
            if (current is not null)
                await UnmarkDefaultAsync(current, cancellationToken);

            view.IsDefault = true;
            await db.SaveChangesAsync(cancellationToken);
        }, cancellationToken);

    /// <summary>The filter of <paramref name="view" />, its conditions marked that name something gone or that the caller may not read; null for none.</summary>
    private async Task<FilterGroup?> ReadFilterAsync(SavedView view, CancellationToken cancellationToken)
    {
        if (FilterAddress.Read(view.FilterText) is not { } where)
            return null;

        await stale.MarkAsync(where, new ThingBounds(await visibility.GetScopeAsync(cancellationToken), view.ProjectId) { IsTaskAnywhere = true }, cancellationToken);
        return where;
    }

    /// <summary>Takes the Custom fields that the project of <paramref name="view" /> does not list out of what it shows, sorts and groups by, as it was read.</summary>
    private async Task LeaveOutGoneFieldsAsync(SavedView view, CancellationToken cancellationToken)
    {
        if (view.ProjectId is not { } projectId)
            return;

        if (view.GroupFieldId is { } groupedBy && !await db.GroupFieldsListedBy(projectId).AnyAsync(field => field.Id == groupedBy, cancellationToken))
            (view.GroupBy, view.GroupFieldId) = TaskGrouping.NONE;

        if (view.SortFieldId is { } sortedBy && !await db.FieldsListedBy([projectId]).AnyAsync(field => field.Id == sortedBy, cancellationToken))
            (view.Sort, view.IsSortDescending, view.SortFieldId) = TaskOrdering.NONE;

        if (view.FieldIds is not { Count: > 0 } fieldIds)
            return;

        view.FieldIds = await db.FieldsListedBy([projectId]).Where(field => fieldIds.Contains(field.Id)).OrderBy(field => field.Id).Select(field => field.Id).ToListAsync(cancellationToken);
    }

    private async Task ChangeExistingAsync(ViewReference reference, Func<SavedView, Task> change, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(reference.Target);
        RequireViews(reference.Target);
        await RequireMaySaveAsync(reference.Target, cancellationToken);
        await ChangeHoldingPageAsync(reference.Target, async () =>
        {
            SavedView view = await Scope(reference.Target).SingleOrDefaultAsync(found => found.Id == reference.ViewId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownNamedView);
            await change(view);
        });
    }

    private Task ChangeHoldingPageAsync(SavedViewTarget target, Func<Task> change) => target.Page switch
    {
        SavedViewPage.Project => db.ChangeHoldingAsync($"SELECT 1 FROM projects WHERE id = {target.ProjectId} FOR NO KEY UPDATE", change),
        SavedViewPage.Intake or SavedViewPage.TeamCalendar => db.ChangeHoldingTeamAsync(target.TeamId!.Value, change),
        SavedViewPage.MyTasks => db.ChangeHoldingPersonAsync(session.RequirePersonId(), change),
        _ => db.ChangeResolvingConflictsAsync(change),
    };

    private async Task RequireMaySaveAsync(SavedViewTarget target, CancellationToken cancellationToken)
    {
        if (!await MaySaveAsync(target, cancellationToken))
            throw new RefusedException(Refusal.SavedDefaultNotAllowed);
    }

    private static void RequireViews(SavedViewTarget target)
    {
        RequireComplete(target);
        if (target.Page is not (SavedViewPage.Project or SavedViewPage.Intake or SavedViewPage.TeamCalendar or SavedViewPage.MyTasks))
            throw new RefusedException(Refusal.InvalidSavedViewTarget);
    }

    private static void RequireComplete(SavedViewTarget target)
    {
        if (!target.IsComplete)
            throw new RefusedException(Refusal.InvalidSavedViewTarget);
    }

    /// <summary>Whether the caller may save the default of <paramref name="target" />; refuses as <see cref="RequireReadAsync" /> does.</summary>
    private async Task<bool> MaySaveAsync(SavedViewTarget target, CancellationToken cancellationToken)
    {
        long? teamId = await RequireReadAsync(target, cancellationToken);
        return target.Page switch
        {
            SavedViewPage.Project => await access.CanWorkAsync(teamId!.Value, cancellationToken),
            SavedViewPage.Intake or SavedViewPage.TeamCalendar => TriageRule.MayTriage(await rights.GetAsync(session.RequirePersonId(), teamId!.Value, cancellationToken)),
            _ => true,
        };
    }

    /// <summary>Refuses when the page is unknown or the caller may not read it; returns the team a shared page belongs to, null for a personal one.</summary>
    private async Task<long?> RequireReadAsync(SavedViewTarget target, CancellationToken cancellationToken)
    {
        switch (target.Page)
        {
            case SavedViewPage.Project:
                Project project = await access.RequireReadAsync(target.ProjectId!.Value, cancellationToken);
                return project.TeamId;
            case SavedViewPage.Intake or SavedViewPage.TeamCalendar:
                if (!await db.Teams.AnyAsync(team => team.Id == target.TeamId, cancellationToken))
                    throw new RefusedException(Refusal.UnknownTeam);

                return target.TeamId;
            default:
                return null;
        }
    }

    private IQueryable<SavedView> Scope(SavedViewTarget target)
    {
        long? ownerId = OwnerOf(target);
        return db.SavedViews.Where(view => view.Page == target.Page && view.ProjectId == target.ProjectId && view.TeamId == target.TeamId && view.OwnerId == ownerId);
    }

    private IQueryable<SavedView> DefaultsOf(SavedViewTarget target) => Scope(target).Where(view => view.IsDefault);

    /// <summary>Leaves <paramref name="view" /> as a view that is no longer its page's default.</summary>
    private Task UnmarkDefaultAsync(SavedView view, CancellationToken cancellationToken)
    {
        view.IsDefault = false;
        return db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>Adds the page's default, under the first free name from <see cref="SavedView.DEFAULT_NAME" />.</summary>
    private async Task<SavedView> AddDefaultAsync(SavedViewTarget target, CancellationToken cancellationToken)
    {
        SavedView view = NewView(target, true);
        view.Name = await FreeDefaultNameAsync(target, cancellationToken);
        db.SavedViews.Add(view);
        return view;
    }

    /// <summary>Adds a named view of <paramref name="target" /> named <paramref name="name" />, which no other view of the page may have.</summary>
    private async Task<SavedView> AddNamedAsync(SavedViewTarget target, string name, CancellationToken cancellationToken)
    {
        await RequireNameFreeAsync(new NameCheck(target, null, name), cancellationToken);
        SavedView view = NewView(target, false);
        view.Name = name;
        db.SavedViews.Add(view);
        return view;
    }

    private SavedView NewView(SavedViewTarget target, bool isDefault) => new()
    {
        IsDefault = isDefault,
        Page = target.Page,
        ProjectId = target.ProjectId,
        TeamId = target.TeamId,
        OwnerId = OwnerOf(target),
    };

    private async Task<string> FreeDefaultNameAsync(SavedViewTarget target, CancellationToken cancellationToken)
    {
        int number = 1;
        while (await IsNameTakenAsync(new NameCheck(target, null, SavedView.DefaultNameOf(number)), cancellationToken))
            number++;

        return SavedView.DefaultNameOf(number);
    }

    private async Task RequireNameFreeAsync(NameCheck check, CancellationToken cancellationToken)
    {
        if (await IsNameTakenAsync(check, cancellationToken))
            throw new RefusedException(Refusal.ViewNameTaken);
    }

    private Task<bool> IsNameTakenAsync(NameCheck check, CancellationToken cancellationToken)
    {
        string lowered = check.Name.ToLowerInvariant();
        return Scope(check.Target).AnyAsync(view => view.Id != check.OwnId && view.Name.ToLower() == lowered, cancellationToken);
    }

    /// <summary>The person a page's default belongs to: the caller for their own My Tasks and Inbox, nobody for a shared page.</summary>
    private long? OwnerOf(SavedViewTarget target) => target.IsPersonal ? session.RequirePersonId() : null;

    /// <summary>A name to look for among the views of a page, leaving out the view with <paramref name="OwnId" />.</summary>
    private readonly record struct NameCheck(SavedViewTarget Target, long? OwnId, string Name);
}
