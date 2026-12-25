using System.Linq.Expressions;
using Hasana.Application.ActivityGrids;
using Hasana.Application.Visibility;
using Hasana.Domain.Activity;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Domain.Teams;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.ActivityGrids;

internal sealed class FinishedWorkReader(HasanaDbContext db, IVisibility visibility) : IFinishedWorkReader
{
    private static readonly string REJECTED_NAME = nameof(WorkStatus.Rejected);

    /// <summary>The entries that closed a task or completed a Rejected one.</summary>
    private static readonly Expression<Func<TaskActivity, bool>> IS_CLOSING = entry =>
        entry.Kind == ActivityKind.StatusChanged && WorkStatusExtensions.CLOSED_NAMES.Contains(entry.To!)
                                                 && (entry.From == REJECTED_NAME || !WorkStatusExtensions.CLOSED_NAMES.Contains(entry.From!));

    /// <summary>The entries that reopened a task.</summary>
    private static readonly Expression<Func<TaskActivity, bool>> IS_REOPENING = entry =>
        entry.Kind == ActivityKind.StatusChanged && WorkStatusExtensions.CLOSED_NAMES.Contains(entry.From!) && !WorkStatusExtensions.CLOSED_NAMES.Contains(entry.To!);

    /// <summary>The people who are guests and nothing more: a guest of a team, with no other role in any and no workspace admin.</summary>
    private IQueryable<long?> GuestIds => db.People
        .Where(person => !person.IsWorkspaceAdmin && db.TeamMemberships.Any(membership => membership.PersonId == person.Id)
                                                  && !db.TeamMemberships.Any(membership => membership.PersonId == person.Id && membership.Role != TeamRole.Guest))
        .Select(person => (long?)person.Id);

    public async Task<IReadOnlyList<FinishedWorkCount>> CountAsync(FinishedWorkQuery query, CancellationToken cancellationToken) =>
        await Finished(query, await visibility.GetScopeAsync(cancellationToken))
            .GroupBy(finished => new { finished.Day, Kind = finished.IsReadable ? (FinishedWorkKind?)finished.Kind : null })
            .Select(group => new FinishedWorkCount(group.Key.Day, group.Key.Kind, group.Count()))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<int>> ReadYearsAsync(FinishedWorkQuery query, CancellationToken cancellationToken) =>
        await Finished(query, await visibility.GetScopeAsync(cancellationToken)).Select(finished => finished.Day.Year).Distinct().OrderDescending().ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<FinishedWorkView>> ListAsync(FinishedWorkQuery query, int? count, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<FinishedEntry> newestFirst = Finished(query, scope).Where(finished => finished.IsReadable)
            .OrderByDescending(finished => finished.At).ThenBy(finished => finished.Kind).ThenByDescending(finished => finished.EntryId);
        List<FinishedEntry> listed = await (count is { } most ? newestFirst.Take(most) : newestFirst).ToListAsync(cancellationToken);
        ILookup<FinishedEntrySource, long> ids = listed.ToLookup(finished => finished.Source, finished => finished.EntryId);
        long[] closingIds = ids[FinishedEntrySource.TaskActivity].ToArray();
        long[] changeIds = ids[FinishedEntrySource.ProjectActivity].ToArray();
        long[] updateIds = ids[FinishedEntrySource.StatusUpdate].ToArray();
        List<TaskActivity> closings = await db.TaskActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.Task).Where(entry => closingIds.Contains(entry.Id)).ToListAsync(cancellationToken);
        List<ProjectActivity> changes = await db.ProjectActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.Project).Where(entry => changeIds.Contains(entry.Id)).ToListAsync(cancellationToken);
        List<StatusUpdate> updates = await db.StatusUpdates.AsNoTracking().Include(update => update.Author).Include(update => update.Project).Where(update => updateIds.Contains(update.Id)).ToListAsync(cancellationToken);
        Dictionary<long, long?> pages = (await db.ReadTaskPagesAsync(scope, closings.Select(entry => entry.TaskId).Distinct().ToArray(), cancellationToken)).ToDictionary(page => page.Id, page => page.PageProjectId);
        Dictionary<(FinishedEntrySource, long), FinishedWorkView> views = closings.Select(entry => ((FinishedEntrySource.TaskActivity, entry.Id), FinishedWorkView.FromClosing(entry, pages.GetValueOrDefault(entry.TaskId))))
            .Concat(changes.Select(entry => ((FinishedEntrySource.ProjectActivity, entry.Id), FinishedWorkView.FromProject(entry))))
            .Concat(updates.Select(update => ((FinishedEntrySource.StatusUpdate, update.Id), FinishedWorkView.FromUpdate(update))))
            .ToDictionary();
        return listed.Select(finished => views.GetValueOrDefault((finished.Source, finished.EntryId))).OfType<FinishedWorkView>().ToList();
    }

    /// <summary>Every piece of finished work <paramref name="query" /> asks for, with whether <paramref name="scope" /> may read it.</summary>
    private IQueryable<FinishedEntry> Finished(FinishedWorkQuery query, ReadScope scope)
    {
        IQueryable<long> readableProjectIds = db.Projects.Where(scope.Projects).Select(project => project.Id);
        return Closings(query, scope).Concat(ProjectChanges(query, readableProjectIds)).Concat(Updates(query, readableProjectIds));
    }

    /// <summary>The last closing of each task on each day it was not opened again on.</summary>
    private IQueryable<FinishedEntry> Closings(FinishedWorkQuery query, ReadScope scope)
    {
        (HeldWork work, FinishedWorkSpan span) = query;
        string zone = span.TimeZone;
        IQueryable<TaskActivity> entries = db.TaskActivities.Where(entry => entry.At >= span.From && entry.At < span.Until);
        var closings = entries.Where(IS_CLOSING)
            .Where(entry => entry.ActorKind == ActorKind.GitHub || ((entry.ActorKind == ActorKind.Person || entry.ActorKind == ActorKind.Agent) && !GuestIds.Contains(entry.ActorId)))
            .Select(entry => new { Entry = entry, Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(entry.At.UtcDateTime, zone)) });
        var reopenings = entries.Where(IS_REOPENING)
            .Select(entry => new { Entry = entry, Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(entry.At.UtcDateTime, zone)) });
        IQueryable<long> readableIds = db.Tasks.Where(scope.Tasks).Select(task => task.Id);
        IQueryable<long> ownWorkIds = db.Tasks.Where(TaskItem.IS_WORK_OF_ITS_OWN).Select(task => task.Id);
        return closings
            .Where(closing => !closings.Any(later => later.Entry.TaskId == closing.Entry.TaskId && later.Day == closing.Day && later.Entry.Id > closing.Entry.Id)
                              && !reopenings.Any(later => later.Entry.TaskId == closing.Entry.TaskId && later.Day == closing.Day && later.Entry.Id > closing.Entry.Id))
            .Join(db.Tasks.Where(task => work.TaskIds.Contains(task.Id)), closing => closing.Entry.TaskId, task => task.Id,
                (closing, task) => new { closing.Entry, closing.Day, Task = task, IsReached = task.IsMilestone && closing.Entry.To != REJECTED_NAME })
            .Where(closed => closed.IsReached || ownWorkIds.Contains(closed.Task.Id))
            .Select(closed => new FinishedEntry
            {
                Source = FinishedEntrySource.TaskActivity,
                EntryId = closed.Entry.Id,
                Kind = closed.IsReached ? FinishedWorkKind.MilestoneReached : FinishedWorkKind.TaskClosed,
                At = closed.Entry.At,
                Day = closed.Day,
                IsReadable = readableIds.Contains(closed.Task.Id),
            });
    }

    /// <summary>The last completion and the last reopening of each project on each day.</summary>
    private IQueryable<FinishedEntry> ProjectChanges(FinishedWorkQuery query, IQueryable<long> readableProjectIds)
    {
        (HeldWork work, FinishedWorkSpan span) = query;
        string zone = span.TimeZone;
        var changes = db.ProjectActivities.Where(entry => entry.At >= span.From && entry.At < span.Until && (entry.Kind == ProjectActivityKind.Completed || entry.Kind == ProjectActivityKind.Reopened))
            .Where(entry => (entry.ActorKind == ActorKind.Person || entry.ActorKind == ActorKind.Agent) && !GuestIds.Contains(entry.ActorId))
            .Select(entry => new { Entry = entry, Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(entry.At.UtcDateTime, zone)) });
        return changes.Where(change => work.ProjectIds.Contains(change.Entry.ProjectId))
            .Where(change => !changes.Any(later => later.Entry.ProjectId == change.Entry.ProjectId && later.Entry.Kind == change.Entry.Kind && later.Day == change.Day && later.Entry.Id > change.Entry.Id))
            .Select(change => new FinishedEntry
            {
                Source = FinishedEntrySource.ProjectActivity,
                EntryId = change.Entry.Id,
                Kind = change.Entry.Kind == ProjectActivityKind.Completed ? FinishedWorkKind.ProjectCompleted : FinishedWorkKind.ProjectReopened,
                At = change.Entry.At,
                Day = change.Day,
                IsReadable = readableProjectIds.Contains(change.Entry.ProjectId),
            });
    }

    /// <summary>The last Status update posted in each project on each day.</summary>
    private IQueryable<FinishedEntry> Updates(FinishedWorkQuery query, IQueryable<long> readableProjectIds)
    {
        (HeldWork work, FinishedWorkSpan span) = query;
        string zone = span.TimeZone;
        var updates = db.StatusUpdates.Where(update => update.PostedAt >= span.From && update.PostedAt < span.Until && !update.IsImported && !GuestIds.Contains(update.AuthorId))
            .Select(update => new { Update = update, Day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeBySystemTimeZoneId(update.PostedAt.UtcDateTime, zone)) });
        return updates.Where(posted => work.ProjectIds.Contains(posted.Update.ProjectId))
            .Where(posted => !updates.Any(later => later.Update.ProjectId == posted.Update.ProjectId && later.Day == posted.Day && later.Update.Id > posted.Update.Id))
            .Select(posted => new FinishedEntry
            {
                Source = FinishedEntrySource.StatusUpdate,
                EntryId = posted.Update.Id,
                Kind = FinishedWorkKind.StatusUpdatePosted,
                At = posted.Update.PostedAt,
                Day = posted.Day,
                IsReadable = readableProjectIds.Contains(posted.Update.ProjectId),
            });
    }

    /// <summary>One piece of finished work and the row that records it.</summary>
    private sealed class FinishedEntry
    {
        public FinishedEntrySource Source { get; init; }

        public long EntryId { get; init; }

        public FinishedWorkKind Kind { get; init; }

        public DateTimeOffset At { get; init; }

        public DateOnly Day { get; init; }

        public bool IsReadable { get; init; }
    }

    /// <summary>Which table records a piece of finished work.</summary>
    private enum FinishedEntrySource
    {
        TaskActivity,

        ProjectActivity,

        StatusUpdate,
    }
}
