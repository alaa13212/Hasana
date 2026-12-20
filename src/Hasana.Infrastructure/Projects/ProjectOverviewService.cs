using System.Linq.Expressions;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.People;
using Hasana.Application.Portfolios;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.People;
using Hasana.Domain.Portfolios;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Inbox;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectOverviewService(HasanaDbContext db, IWorkChanges changes, IProjectAccess access, IVisibility visibility, IRichText richText, IMarkdownText markdownText, IProjectDescriptionHistory history, INoticeProducer notices, ITaskFiltering filtering, IBacklogHealthReader health, IProjectDecisionsReader decisions, IProjectHeadlines headlines) : IProjectOverviewService
{
    private const int LATEST_ACTIVITY = 10;

    public async Task<ProjectOverview> GetOverviewAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await access.RequireReadAsync(projectId, cancellationToken);
        bool canEdit = await access.CanWorkAsync(project.TeamId, cancellationToken);
        IReadOnlyList<ProjectMemberSummary>? members = project.Visibility == ProjectVisibility.Private ? await ReadMembersAsync(projectId, cancellationToken) : null;
        IReadOnlyList<ProjectActivityView> latest = await ReadActivityAsync(projectId, LATEST_ACTIVITY + 1, cancellationToken);
        Person? owner = await db.People.AsNoTracking().SingleOrDefaultAsync(person => person.Id == project.OwnerId, cancellationToken);
        (string description, string descriptionHtml) = await richText.ShowAsync(project.Description, canEdit, cancellationToken);
        return new ProjectOverview(canEdit, description, descriptionHtml, members, await CountAsync(projectId, cancellationToken),
            latest.Take(LATEST_ACTIVITY).ToList(), latest.Count > LATEST_ACTIVITY, owner is null ? null : PersonSummary.From(owner))
        {
            Decisions = await decisions.ReadAsync(new ProjectDecisionsQuery { ProjectId = projectId }, ProjectOverview.LATEST_DECISIONS, cancellationToken),
            BacklogHealth = project.Kind == ProjectKind.Backlog ? await health.ReadAsync(projectId, cancellationToken) : null,
            Roles = await ReadRolesAsync(project, cancellationToken),
            KeyResources = AttachmentView.ListOf(
                await db.Attachments.AsNoTracking().Include(attachment => attachment.AddedBy).Where(attachment => attachment.ProjectId == projectId && attachment.RecordedDecisionId == null).ToListAsync(cancellationToken),
                _ => canEdit),
            Headline = (await headlines.ReadAsync(db.Projects.Where(item => item.Id == projectId), cancellationToken)).Single().Headline,
            Portfolios = await ReadPortfoliosAsync(projectId, cancellationToken),
        };
    }

    public async Task<IReadOnlyList<ProjectActivityView>> GetActivityAsync(long projectId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(projectId, cancellationToken);
        return await ReadActivityAsync(projectId, null, cancellationToken);
    }

    public async Task DescribeProjectAsync(ProjectDescriptionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        StoredText description = TextLimit.OF_DESCRIPTION.Store(form.Description, markdownText);
        string seen = StoredText.Of(form.PreviousDescription, markdownText).Value;
        await changes.ChangeProjectAsync(form.ProjectId, async () =>
        {
            Project project = await db.Projects.SingleAsync(item => item.Id == form.ProjectId, cancellationToken);
            string previous = project.Description;
            if (description.Value == previous)
                return;

            if (seen != previous)
                throw new RefusedException(Refusal.DescriptionChanged);

            project.Describe(description);
            await history.RecordAsync(new ProjectDescriptionEdit(project.Id, previous, description.Value), cancellationToken);
            await notices.ProduceProjectDescriptionMentionsAsync(project, previous, cancellationToken);
        }, cancellationToken);
    }

    public async Task<string> PreviewDescriptionAsync(string markdown, CancellationToken cancellationToken) =>
        await richText.RenderAsync(TextLimit.OF_DESCRIPTION.Store(markdown, markdownText).Value, cancellationToken);

    public async Task<DescriptionDiff> GetDescriptionChangesAsync(long projectId, long revisionId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(projectId, cancellationToken);
        ProjectDescriptionRevision revision = await db.ProjectDescriptionRevisions.AsNoTracking()
                                                  .FirstOrDefaultAsync(item => item.Id == revisionId && item.Activity.ProjectId == projectId, cancellationToken)
                                              ?? throw new RefusedException(Refusal.UnknownDescriptionChange);
        return await DescriptionDiffer.ChangesOfAsync(revision, richText, cancellationToken);
    }

    private async Task<IReadOnlyList<ProjectMemberSummary>> ReadMembersAsync(long projectId, CancellationToken cancellationToken) =>
        await db.ProjectMembers.AsNoTracking()
            .Where(member => member.ProjectId == projectId)
            .OrderBy(member => member.Person.Name)
            .ThenBy(member => member.PersonId)
            .Select(member => new ProjectMemberSummary(member.PersonId, member.Person.Name))
            .ToListAsync(cancellationToken);

    private async Task<IReadOnlyList<ProjectRoleView>> ReadRolesAsync(Project project, CancellationToken cancellationToken)
    {
        List<ProjectRole> roles = await db.ProjectRoles.AsNoTracking().Include(role => role.Person)
            .Where(role => role.ProjectId == project.Id)
            .OrderByDescending(role => role.PersonId == project.OwnerId).ThenBy(role => role.Person.Name).ThenBy(role => role.PersonId)
            .ToListAsync(cancellationToken);
        return roles.Select(ProjectRoleView.From).ToList();
    }

    private async Task<OverviewCounts> CountAsync(long projectId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> open = db.TasksListedBy(projectId).AsNoTracking().Where(scope.Tasks)
            .Where(task => task.ClosedAt == null);
        return new OverviewCounts(await CountAsync(open, new FilterRequest(OverviewCounts.IntakeFilter(), scope), cancellationToken),
            await CountAsync(open, new FilterRequest(OverviewCounts.ReviewFilter(), scope), cancellationToken), await CountAsync(open, new FilterRequest(OverviewCounts.DecisionFilter(), scope), cancellationToken));
    }

    private async Task<int> CountAsync(IQueryable<TaskItem> open, FilterRequest request, CancellationToken cancellationToken)
    {
        Expression<Func<TaskItem, bool>> passes = await filtering.CompileAsync(request, cancellationToken) ?? (_ => true);
        return await open.CountAsync(passes, cancellationToken);
    }

    private async Task<IReadOnlyList<ProjectActivityView>> ReadActivityAsync(long projectId, int? count, CancellationToken cancellationToken)
    {
        IQueryable<ProjectActivity> newestFirst = db.ProjectActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.FromOwner).Include(entry => entry.ToOwner).Include(entry => entry.RolePerson)
            .Where(entry => entry.ProjectId == projectId)
            .OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id);
        List<ProjectActivity> entries = await (count is { } take ? newestFirst.Take(take) : newestFirst).ToListAsync(cancellationToken);
        long[] ids = entries.Where(entry => entry.Kind == ProjectActivityKind.DescriptionChanged).Select(entry => entry.Id).ToArray();
        Dictionary<long, long> revisions = await db.ProjectDescriptionRevisions.AsNoTracking().Where(revision => ids.Contains(revision.ActivityId))
            .ToDictionaryAsync(revision => revision.ActivityId, revision => revision.Id, cancellationToken);
        return entries.Select(entry => ProjectActivityView.From(entry, revisions.TryGetValue(entry.Id, out long revisionId) ? revisionId : null)).ToList();
    }

    /// <summary>The portfolios listing the project that the caller may read, by name.</summary>
    private async Task<IReadOnlyList<PortfolioSummary>> ReadPortfoliosAsync(long projectId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        List<Portfolio> listing = await db.Portfolios.AsNoTracking().Include(portfolio => portfolio.Team).Where(scope.Portfolios)
            .Where(portfolio => portfolio.Items.Any(item => item.ProjectId == projectId))
            .OrderBy(portfolio => portfolio.Name).ThenBy(portfolio => portfolio.Id).ToListAsync(cancellationToken);
        return listing.Select(PortfolioSummary.From).ToList();
    }
}
