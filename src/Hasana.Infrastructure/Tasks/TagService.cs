using Hasana.Application.Refusals;
using Hasana.Application.Tasks;
using Hasana.Application.Validation;
using Hasana.Domain.Activity;
using Hasana.Domain.Tasks;
using Hasana.Infrastructure.Activity;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TagService(HasanaDbContext db, ITaskAccess tasks, IActivityLog activity) : ITagService
{
    public async Task<IReadOnlyList<TagSummary>> GetTagsAsync(CancellationToken cancellationToken) =>
        await db.Tags.AsNoTracking()
            .OrderBy(tag => tag.Name.ToLower()).ThenBy(tag => tag.Id)
            .Select(tag => new TagSummary(tag.Id, tag.Name))
            .ToListAsync(cancellationToken);

    public async Task AddTagAsync(AddTagForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        string name = form.Name.Trim();
        Tag tag = await db.Tags.WhereNameIs(item => item.Name, name).FirstOrDefaultAsync(cancellationToken) ?? new Tag { Name = name };
        if (tag.Id != 0 && await db.TaskTags.AnyAsync(taskTag => taskTag.TaskId == task.Id && taskTag.TagId == tag.Id, cancellationToken))
            return;

        db.TaskTags.Add(new TaskTag { TaskId = task.Id, Tag = tag });
        activity.Record(task, new ActivityChange(ActivityKind.TagAdded, To: tag.Name));
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveTagAsync(RemoveTagForm form, CancellationToken cancellationToken)
    {
        TaskItem task = await tasks.FindForChangeAsync(form.TaskId, cancellationToken);
        if (!await db.Tags.AnyAsync(tag => tag.Id == form.TagId, cancellationToken))
            throw new RefusedException(Refusal.UnknownTag);

        TaskTag? taskTag = await db.TaskTags.Include(item => item.Tag).SingleOrDefaultAsync(item => item.TaskId == task.Id && item.TagId == form.TagId, cancellationToken);
        if (taskTag is null)
            return;

        db.TaskTags.Remove(taskTag);
        activity.Record(task, new ActivityChange(ActivityKind.TagRemoved, From: taskTag.Tag.Name));
        await db.SaveChangesAsync(cancellationToken);
    }
}
