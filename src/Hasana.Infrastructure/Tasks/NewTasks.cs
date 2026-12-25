using Hasana.Domain.Activity;
using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Sections;

namespace Hasana.Infrastructure.Tasks;

internal sealed class NewTasks(HasanaDbContext db, IActivityLog activity, TimeProvider clock) : INewTasks
{
    public async Task<TaskItem> AddAsync(NewTask wanted, CancellationToken cancellationToken) => (await AddAllAsync([wanted], cancellationToken))[0];

    public async Task<IReadOnlyList<TaskItem>> AddAllAsync(IReadOnlyList<NewTask> wanted, CancellationToken cancellationToken)
    {
        (long projectId, long? sectionId) = (wanted[0].ProjectId, wanted[0].SectionId);
        OrderedSections<Section, TaskHome> sections = db.SectionsOfProject(projectId);
        await sections.RequireAsync(sectionId, cancellationToken);
        int position = await sections.NextPlaceAsync(sectionId, cancellationToken);
        return wanted.Select((task, index) => Add(task, position + index)).ToList();
    }

    public TaskItem AddSubtask(NewSubtask wanted)
    {
        TaskItem parent = wanted.Parent;
        TaskItem subtask = new()
        {
            ProjectId = parent.ProjectId,
            Parent = parent,
            SectionId = wanted.SectionId,
            Name = wanted.Name,
            Position = wanted.Position,
            CreatedAt = clock.GetUtcNow(),
            Ancestors = parent.Ancestors.Select(above => new TaskAncestor { AncestorId = above.AncestorId, Ancestor = above.Ancestor }).Append(new TaskAncestor { Ancestor = parent }).ToList(),
        };
        db.Tasks.Add(subtask);
        activity.Record(subtask, new ActivityChange(ActivityKind.Created));
        return subtask;
    }

    private TaskItem Add(NewTask wanted, int position)
    {
        TaskItem task = new() { ProjectId = wanted.ProjectId, Name = wanted.Name, CreatedAt = clock.GetUtcNow(), IsOutside = wanted.IsOutside };
        task.Homes.Add(new TaskHome { ProjectId = wanted.ProjectId, SectionId = wanted.SectionId, Position = position });
        db.Tasks.Add(task);
        activity.Record(task, wanted.Made);
        return task;
    }
}
