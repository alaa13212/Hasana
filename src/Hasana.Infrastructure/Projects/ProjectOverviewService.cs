using Hasana.Infrastructure.Attachments;
using System.Linq.Expressions;
using Hasana.Application.Activity;
using Hasana.Application.Attachments;
using Hasana.Application.Decisions;
using Hasana.Application.Projects;
using Hasana.Application.Refusals;
using Hasana.Application.RichText;
using Hasana.Application.Validation;
using Hasana.Application.Visibility;
using Hasana.Domain.Comments;
using Hasana.Domain.Goals;
using Hasana.Domain.People;
using Hasana.Domain.Projects;
using Hasana.Domain.Search;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Filtering;
using Hasana.Infrastructure.Goals;
using Hasana.Infrastructure.Mentions;
using Hasana.Infrastructure.Portfolios;
using Hasana.Infrastructure.RichText;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectOverviewService(HasanaDbContext db, IWorkChanges changes, IProjectAccess access, IVisibility visibility, IRichText richText, ISelfSavedTexts texts, ITextPictures pictures, IMarkdownText markdownText, IProjectDescriptionHistory history, IDescriptionMentions mentions, ITaskFiltering filtering, IProjectDecisionsReader decisions, IMilestoneReader milestones, IProjectHeadlines headlines, IPortfolioAccess portfolios, IConnectedGoalReader goals, ISectionProgressReader sectionProgress) : IProjectOverviewService
{
    private const int LATEST_ACTIVITY = 10;
    private const int ACTIVITY_PAGE_SIZE = 20;

    public async Task<ProjectOverview> GetOverviewAsync(long projectId, CancellationToken cancellationToken)
    {
        Project project = await access.RequireReadAsync(projectId, cancellationToken);
        bool canEdit = await access.CanWorkAsync(project.TeamId, cancellationToken);
        IReadOnlyList<ProjectMemberSummary>? members = project.Visibility == ItemVisibility.Private ? await ReadMembersAsync(projectId, cancellationToken) : null;
        ActivityPage<ProjectActivityView> latest = await ReadActivityAsync(new ProjectActivityQuery { ProjectId = projectId }, LATEST_ACTIVITY, cancellationToken);
        Person? owner = await db.People.AsNoTracking().SingleOrDefaultAsync(person => person.Id == project.OwnerId, cancellationToken);
        (string description, string descriptionHtml) = await richText.ShowAsync(project.Description, canEdit, cancellationToken);
        return ProjectOverview.From(project, new ProjectOverviewReadout(canEdit, description, descriptionHtml, members, await CountAsync(projectId, cancellationToken),
            latest.Items, latest.HasMore, owner)
        {
            Decisions = await decisions.ReadAsync(new ProjectDecisionsQuery { ProjectId = projectId }, ProjectOverview.LATEST_DECISIONS, cancellationToken),
            Milestones = project.Kind == ProjectKind.Delivery ? await milestones.ReadAsync(projectId, cancellationToken) : null,
            Roles = await ReadRolesAsync(project, cancellationToken),
            KeyResources = AttachmentView.ListOf(
                await db.Attachments.AsNoTracking().Include(attachment => attachment.AddedBy).Where(attachment => attachment.ProjectId == projectId && attachment.RecordedDecisionId == null && !attachment.IsTextPicture).ToListAsync(cancellationToken),
                _ => canEdit),
            Headline = (await headlines.ReadAsync(db.Projects.Where(item => item.Id == projectId), cancellationToken)).Single().Headline,
            Portfolios = await portfolios.ReadListingAsync(projectId, cancellationToken),
            Goals = await goals.ReadAsync(new GoalItem(GoalItemKind.Project, projectId), cancellationToken),
            Sections = await sectionProgress.ReadAsync(project, cancellationToken),
        });
    }

    public async Task<ActivityPage<ProjectActivityView>> GetActivityAsync(ProjectActivityQuery query, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(query.ProjectId, cancellationToken);
        return await ReadActivityAsync(query, ACTIVITY_PAGE_SIZE, cancellationToken);
    }

    public async Task<SavedDescription> DescribeProjectAsync(ProjectDescriptionForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        await access.RequireWorkOnProjectAsync(form.ProjectId, cancellationToken);
        StoredText description = TextLimit.OF_DESCRIPTION.Store(form.Description, markdownText, cancellationToken);
        StandingText? standing = null;
        await changes.ChangeTogetherAsync(async () =>
        {
            await changes.ChangeProjectAsync(form.ProjectId, async () =>
            {
                Project project = await db.Projects.SingleAsync(item => item.Id == form.ProjectId, cancellationToken);
                string previous = project.Description;
                StoredText owned = TextLimit.OF_DESCRIPTION.RequireFitting(await pictures.OwnAsync(TextOwner.Project(project.Id), description, cancellationToken));
                standing = await texts.DescribeAsync(project, WrittenText.From(form, owned), cancellationToken);
                if (standing.DidChange)
                {
                    await history.RecordAsync(new ProjectDescriptionEdit(project.Id, previous, owned.Value), cancellationToken);
                    await mentions.HoldAsync(new DescriptionWriting(Described(project.Id), previous, owned.Value), cancellationToken);
                    await pictures.FollowAsync(TextOwner.Project(project.Id), cancellationToken);
                }
            }, cancellationToken);
            if (form.IsLeaving)
                await LeaveProjectDescriptionAsync(form.ProjectId, cancellationToken);
        }, cancellationToken);
        return (await richText.ShowAsync(standing!.Text, canEdit: true, cancellationToken)).AsSaved(standing);
    }

    public Task LeaveProjectDescriptionAsync(long projectId, CancellationToken cancellationToken) => mentions.SettleAsync(Described(projectId), cancellationToken);

    public async Task<DescriptionDiff> GetDescriptionChangesAsync(long projectId, long revisionId, CancellationToken cancellationToken)
    {
        await access.RequireReadAsync(projectId, cancellationToken);
        ProjectDescriptionRevision revision = await db.ProjectDescriptionRevisions.AsNoTracking()
                                                  .FirstOrDefaultAsync(item => item.Id == revisionId && item.Activity.ProjectId == projectId, cancellationToken)
                                              ?? throw new RefusedException(Refusal.UnknownDescriptionChange);
        return await DescriptionDiffer.ChangesOfAsync(revision, richText, cancellationToken);
    }

    private static DescribedItem Described(long projectId) => new(DescribedKind.Project, projectId);

    private async Task<IReadOnlyList<ProjectMemberSummary>> ReadMembersAsync(long projectId, CancellationToken cancellationToken) =>
        await db.ProjectMembers.AsNoTracking()
            .Where(member => member.ProjectId == projectId)
            .OrderBy(member => member.Person.Name)
            .ThenBy(member => member.PersonId)
            .Select(ProjectMemberSummary.FROM_MEMBER)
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
        IQueryable<TaskItem> open = db.TasksListedBy(projectId).AsNoTracking().Where(task => task.ClosedAt == null);
        return await OverviewCounts.FromAsync(filter => CountAsync(open, new FilterRequest(filter, scope), cancellationToken));
    }

    private async Task<int> CountAsync(IQueryable<TaskItem> open, FilterRequest request, CancellationToken cancellationToken)
    {
        Expression<Func<TaskItem, bool>> passes = await filtering.CompileAsync(request, cancellationToken) ?? (_ => true);
        return await open.CountAsync(passes, cancellationToken);
    }

    /// <summary>The page of <paramref name="size" /> entries that <paramref name="query" /> asks for.</summary>
    private async Task<ActivityPage<ProjectActivityView>> ReadActivityAsync(ProjectActivityQuery query, int size, CancellationToken cancellationToken)
    {
        IQueryable<ProjectActivity> activity = db.ProjectActivities.AsNoTracking().Include(entry => entry.Actor).Include(entry => entry.FromOwner).Include(entry => entry.ToOwner).Include(entry => entry.RolePerson).Include(entry => entry.Rule)
            .Where(entry => entry.ProjectId == query.ProjectId);
        if (query.Before is { } before)
        {
            DateTimeOffset at = before.At.ToUniversalTime();
            activity = activity.Where(entry => entry.At <= at && (entry.At < at || entry.Id < before.EntryId));
        }

        List<ProjectActivity> read = await activity.OrderByDescending(entry => entry.At).ThenByDescending(entry => entry.Id).Take(size + 1).ToListAsync(cancellationToken);
        List<ProjectActivity> entries = read.Take(size).ToList();
        long[] ids = entries.Where(entry => entry.Kind == ProjectActivityKind.DescriptionChanged).Select(entry => entry.Id).ToArray();
        Dictionary<long, long> revisions = await db.ProjectDescriptionRevisions.AsNoTracking().Where(revision => ids.Contains(revision.ActivityId))
            .ToDictionaryAsync(revision => revision.ActivityId, revision => revision.Id, cancellationToken);
        IReadOnlySet<long> rules = await db.ReadKnownRulesAsync(await visibility.GetScopeAsync(cancellationToken), entries.Select(entry => entry.RuleId), cancellationToken);
        return new ActivityPage<ProjectActivityView>(entries.Select(entry => ProjectActivityView.From(entry,
            new ProjectActivityReadout(revisions.TryGetValue(entry.Id, out long revisionId) ? revisionId : null, entry.RuleId is { } ruleId && rules.Contains(ruleId)))).ToList(), read.Count > size);
    }
}
