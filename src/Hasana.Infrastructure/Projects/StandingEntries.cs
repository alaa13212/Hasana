using System.Linq.Expressions;
using Hasana.Domain.Projects;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class StandingEntries(HasanaDbContext db, IProjectReaders readers, IProjectActivityLog activity) : IStandingEntries
{
    public async Task DropUnreadableAsync(Expression<Func<StandingEntry, bool>> among, CancellationToken cancellationToken)
    {
        ReadingRequest named = await ReadNamedAsync(among, cancellationToken);
        if (named.ProjectIds.Count == 0)
            return;

        await db.HoldPeopleAsync(named.PersonIds.ToArray(), cancellationToken);
        await db.HoldTeamTreeAsync(cancellationToken);
        await DropAsync(named, new Reading(await readers.ReadChangedAsync(named, cancellationToken)), cancellationToken);
    }

    public async Task DropLostAsync(Expression<Func<StandingEntry, bool>> among, CancellationToken cancellationToken)
    {
        ReadingRequest named = await ReadNamedAsync(among, cancellationToken);
        if (named.ProjectIds.Count > 0)
            await DropAsync(named, new Reading(await readers.ReadChangedAsync(named, cancellationToken), await readers.ReadSavedAsync(named, cancellationToken)), cancellationToken);
    }

    private async Task DropAsync(ReadingRequest named, Reading reading, CancellationToken cancellationToken)
    {
        (IReadOnlyCollection<long> projectIds, IReadOnlyCollection<long> personIds) = named;
        List<ProjectRole> roles = await db.ProjectRoles.IgnoreQueryFilters()
            .Where(role => projectIds.Contains(role.ProjectId) && personIds.Contains(role.PersonId)).ToListAsync(cancellationToken);
        foreach (ProjectRole role in roles.Where(role => !reading.Now.IsReader(role.ProjectId, role.PersonId)))
        {
            db.ProjectRoles.Remove(role);
            activity.Record(role.ProjectId, new ProjectActivityChange(ProjectActivityKind.RoleChanged) { RolePersonId = role.PersonId, FromLabelOrName = role.Label });
        }

        List<ProjectRequiredReviewer> reviewers = await db.ProjectRequiredReviewers.IgnoreQueryFilters()
            .Where(rule => projectIds.Contains(rule.ProjectId) && personIds.Contains(rule.PersonId)).ToListAsync(cancellationToken);
        foreach (IGrouping<long, ProjectRequiredReviewer> ofProject in reviewers.Where(rule => reading.IsLost(rule.ProjectId, rule.PersonId)).GroupBy(rule => rule.ProjectId))
        {
            db.ProjectRequiredReviewers.RemoveRange(ofProject);
            activity.Record(ofProject.Key, new ProjectActivityChange(ProjectActivityKind.ReviewRulesChanged));
        }

        var followers = await db.TemplateTaskFollowers.IgnoreQueryFilters()
            .Where(follower => follower.TaskTemplateTask.TaskTemplate.ProjectId != null && projectIds.Contains(follower.TaskTemplateTask.TaskTemplate.ProjectId.Value) && personIds.Contains(follower.PersonId))
            .Select(follower => new { Follower = follower, ProjectId = follower.TaskTemplateTask.TaskTemplate.ProjectId!.Value }).ToListAsync(cancellationToken);
        db.TemplateTaskFollowers.RemoveRange(followers.Where(held => reading.IsLost(held.ProjectId, held.Follower.PersonId)).Select(held => held.Follower));
    }

    private async Task<ReadingRequest> ReadNamedAsync(Expression<Func<StandingEntry, bool>> among, CancellationToken cancellationToken)
    {
        IQueryable<StandingEntry> roles = db.ProjectRoles
            .Select(role => new StandingEntry { ProjectId = role.ProjectId, TeamId = role.Project.TeamId, Visibility = role.Project.Visibility, PersonId = role.PersonId });
        IQueryable<StandingEntry> reviewers = db.ProjectRequiredReviewers
            .Select(rule => new StandingEntry { ProjectId = rule.ProjectId, TeamId = rule.Project.TeamId, Visibility = rule.Project.Visibility, PersonId = rule.PersonId });
        IQueryable<StandingEntry> followers = db.TemplateTaskFollowers.Where(follower => follower.TaskTemplateTask.TaskTemplate.ProjectId != null)
            .Select(follower => new { Project = follower.TaskTemplateTask.TaskTemplate.Project!, follower.PersonId })
            .Select(named => new StandingEntry { ProjectId = named.Project.Id, TeamId = named.Project.TeamId, Visibility = named.Project.Visibility, PersonId = named.PersonId });
        var entries = await roles.Union(reviewers).Union(followers).IgnoreQueryFilters().Where(among)
            .Select(entry => new { entry.ProjectId, entry.PersonId }).ToListAsync(cancellationToken);
        return new ReadingRequest(entries.Select(entry => entry.ProjectId).Distinct().ToArray(), entries.Select(entry => entry.PersonId).Distinct().ToArray());
    }

    /// <summary>Who may read as the change leaves it, and who might before it; everyone when <paramref name="Before" /> is null.</summary>
    private readonly record struct Reading(ProjectReadings Now, ProjectReadings? Before = null)
    {
        public bool IsLost(long projectId, long personId) => !Now.MayRead(projectId, personId) && (Before is null || Before.MayRead(projectId, personId));
    }
}
