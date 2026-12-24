using Hasana.Domain.Projects;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Sections;

namespace Hasana.Infrastructure.Tasks;

internal sealed class NewTasks(HasanaDbContext db, IActivityLog activity, TimeProvider clock) : INewTasks
{
    public async Task<TaskItem> AddAsync(NewTask wanted, CancellationToken cancellationToken)
    {
        OrderedSections<Section, TaskHome> sections = db.SectionsOfProject(wanted.ProjectId);
        await sections.RequireAsync(wanted.SectionId, cancellationToken);
        int position = await sections.NextPlaceAsync(wanted.SectionId, cancellationToken);
        TaskItem task = new() { ProjectId = wanted.ProjectId, Name = wanted.Name, CreatedAt = clock.GetUtcNow() };
        task.Homes.Add(new TaskHome { ProjectId = wanted.ProjectId, SectionId = wanted.SectionId, Position = position });
        db.Tasks.Add(task);
        activity.Record(task, wanted.Made);
        return task;
    }
}
