using Hasana.Application.Refusals;
using Hasana.Application.Selections;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Deletion;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Intake;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Projects;
using Hasana.Infrastructure.Reviews;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Selections;

internal sealed class SelectionReader(HasanaDbContext db, IVisibility visibility, ITaskAccess access, ITaskReviews reviews, IDeletionRights deletionRights, ITaskHands hands, ITriageGate triage, IProjectAccess projects, IChangeActor actor) : ISelectionReader
{
    public async Task<SelectedTasks> ReadAsync(IReadOnlyList<long> taskIds, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        IQueryable<TaskItem> readable = db.Tasks.AsNoTracking().Where(scope.Tasks).Where(task => taskIds.Contains(task.Id));
        Dictionary<long, TaskItem> tasks = await readable.Include(task => task.Project).ToDictionaryAsync(task => task.Id, cancellationToken);
        return new SelectedTasks(taskIds, tasks, await access.FindChangeableAsync(readable, cancellationToken));
    }

    public Task<TaskItem> FindReadableAsync(long taskId, CancellationToken cancellationToken) =>
        db.Tasks.Include(task => task.Project).SingleAsync(task => task.Id == taskId, cancellationToken);

    public async Task<IReadOnlyList<TaskItem>> FindAllReadableAsync(IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken) =>
        await db.Tasks.Include(task => task.Project).Where(task => taskIds.Contains(task.Id)).OrderBy(task => task.Id).ToListAsync(cancellationToken);

    public async Task<SelectedRights> ReadRightsAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long[] ids = tasks.Readable.Keys.ToArray();
        IQueryable<TaskItem> selected = db.Tasks.Where(task => ids.Contains(task.Id));
        IReadOnlyList<TaskDateRights> dates = await access.ReadDateRightsAsync(selected, null, cancellationToken);
        List<long> addable = scope.CanWorkOnProjects ? await selected.Where(scope.TasksThroughProjects).Select(task => task.Id).ToListAsync(cancellationToken) : [];
        return new SelectedRights(tasks, actor.PersonId, await triage.ReadRightsAsync(tasks.Readable.Values.ToList(), cancellationToken))
        {
            AssigningTeamIds = await hands.ListAssigningTeamsAsync(cancellationToken),
            DatedIds = dates.Where(right => right.CanChange).Select(right => right.TaskId).ToHashSet(),
            AddableIds = addable.ToHashSet(),
        };
    }

    public async Task<SelectedProjects> ReadProjectsAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long[] ids = tasks.Readable.Keys.ToArray();
        List<SelectedListing> listings = await (
                from listing in db.TaskListings(db.Tasks.Where(task => ids.Contains(task.Id)))
                join project in db.Projects.Where(scope.Projects) on listing.ProjectId equals project.Id
                select new SelectedListing { TaskId = listing.TaskId, ProjectId = listing.ProjectId, TeamId = project.TeamId })
            .Distinct().ToListAsync(cancellationToken);
        IReadOnlySet<long> workedTeams = await projects.WorkedAmongAsync(listings.Select(listing => listing.TeamId).Distinct(), cancellationToken);
        return new SelectedProjects(tasks, await db.TaskHomes.AsNoTracking().Where(home => ids.Contains(home.TaskId)).ToListAsync(cancellationToken))
        {
            Listed = listings.GroupBy(listing => listing.ProjectId, listing => listing.TaskId).ToDictionary(project => project.Key, IReadOnlySet<long> (project) => project.ToHashSet()),
            WorkedIds = listings.Where(listing => workedTeams.Contains(listing.TeamId)).Select(listing => listing.ProjectId).ToHashSet(),
        };
    }

    public async Task<IReadOnlyList<SelectionField>> ReadFieldsAsync(IReadOnlyList<long> projectIds, CancellationToken cancellationToken)
    {
        List<CustomField> fields = await db.CustomFields.AsNoTracking().WithOptions<CustomField, CustomFieldOption>().Include(field => field.Project)
            .Where(field => !field.IsOffList && projectIds.Contains(field.ProjectId))
            .OrderBy(field => field.Project.Name).ThenBy(field => field.ProjectId).ThenBy(field => field.Position).ThenBy(field => field.Id)
            .ToListAsync(cancellationToken);
        return fields.Select(field => new SelectionField(field.Project.Name, CustomFieldSummary.From(field))).ToList();
    }

    public async Task<IReadOnlySet<long>> FindAtValueAsync(SelectedTasks tasks, FieldAnswerFormBase answer, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        CustomField field = await db.CustomFields.AsNoTracking().WithOptions<CustomField, CustomFieldOption>()
                                .Where(field => db.Projects.Where(scope.Projects).Any(project => project.Id == field.ProjectId))
                                .SingleOrDefaultAsync(field => field.Id == answer.FieldId, cancellationToken)
                            ?? throw new RefusedException(Refusal.UnknownField);
        if (field.IsOffList)
            return new HashSet<long>();

        FieldAnswer wanted = field.Accept(answer);
        long[] ids = tasks.Readable.Keys.ToArray();
        List<long> listed = await db.TaskListings(db.Tasks.Where(task => ids.Contains(task.Id))).Where(listing => listing.ProjectId == field.ProjectId).Select(listing => listing.TaskId).ToListAsync(cancellationToken);
        Dictionary<long, FieldAnswer> given = await db.TaskFieldValues.Where(value => value.CustomFieldId == field.Id && ids.Contains(value.TaskId))
            .ToDictionaryAsync(value => value.TaskId, value => new FieldAnswer(value.Text, value.Number, value.OptionId), cancellationToken);
        return listed.Where(id => given.GetValueOrDefault(id) == wanted).ToHashSet();
    }

    public async Task<SelectedReviews> ReadReviewsAsync(SelectedTasks tasks, CancellationToken cancellationToken) =>
        new(tasks, await reviews.ReadStatesAsync(tasks.Readable.Values.ToList(), cancellationToken));

    public async Task<SelectedTags> ReadTagsAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        long[] ids = tasks.Readable.Keys.ToArray();
        IQueryable<TaggedTask> offerings = db.OfferedTags(scope, db.Tasks.Where(task => ids.Contains(task.Id)));
        HashSet<TaggedTask> offered = (await offerings.ToListAsync(cancellationToken)).ToHashSet();
        List<TaggedTask> worn = await db.TaskTags.Where(tag => ids.Contains(tag.TaskId)).Select(tag => new TaggedTask { TaskId = tag.TaskId, TagId = tag.TagId }).ToListAsync(cancellationToken);
        long[] tagIds = offered.Select(tag => tag.TagId).Distinct().ToArray();
        List<TagSummary> listedTags = await db.Tags.Where(tag => tagIds.Contains(tag.Id)).OrderBy(tag => tag.Name.ToLower()).ThenBy(tag => tag.Id).Select(TagSummary.FROM_TAG).ToListAsync(cancellationToken);
        return new SelectedTags(listedTags, offered, worn.Where(offered.Contains).ToHashSet());
    }

    public async Task<IReadOnlyList<SelectedTaskLink>> ReadLinksAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Dictionary<long, TaskPage> pages = (await db.ReadTaskPagesAsync(scope, tasks.Readable.Keys.ToArray(), cancellationToken)).ToDictionary(page => page.Id);
        return tasks.Ids.Where(pages.ContainsKey).Select(id => SelectedTaskLink.From(tasks.Readable[id], pages[id].PageProjectId)).ToList();
    }

    public async Task<IReadOnlySet<long>> ReadWaitingIdsAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        long[] ids = tasks.Readable.Keys.ToArray();
        return (await db.Dependencies.Where(Dependency.IS_HOLDING).Where(link => ids.Contains(link.BlockedTaskId)).Select(link => link.BlockedTaskId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
    }

    public Task<int> CountFollowedAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        long[] ids = tasks.Readable.Keys.ToArray();
        return db.TaskFollowers.CountAsync(follower => follower.PersonId == actor.PersonId && ids.Contains(follower.TaskId), cancellationToken);
    }

    public async Task<IReadOnlySet<long>> FindCoveredIdsAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        long[] ids = tasks.Readable.Keys.ToArray();
        return (await db.TaskAncestors.Where(above => ids.Contains(above.TaskId) && ids.Contains(above.AncestorId)).Select(above => above.TaskId).Distinct().ToListAsync(cancellationToken)).ToHashSet();
    }

    public async Task<SelectedRemoval> ReadRemovalAsync(SelectedTasks tasks, CancellationToken cancellationToken)
    {
        long[] ids = tasks.Readable.Keys.ToArray();
        IQueryable<TaskItem> below = db.Tasks.Where(task => task.Ancestors.Any(above => ids.Contains(above.AncestorId)));
        int subtaskCount = await below.CountAsync(task => !ids.Contains(task.Id), cancellationToken);
        return new SelectedRemoval(await FindCoveredIdsAsync(tasks, cancellationToken), await deletionRights.FindDeletableAsync(tasks.Readable.Values.ToList(), cancellationToken), subtaskCount);
    }

    /// <summary>A selected task as a project of a team lists it.</summary>
    private readonly record struct SelectedListing
    {
        public required long TaskId { get; init; }

        public required long ProjectId { get; init; }

        public required long TeamId { get; init; }
    }
}
