using Hasana.Application.Sections;
using Hasana.Application.Tasks;
using Hasana.Application.Visibility;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Tasks;

internal sealed class TaskRowFacetReader(HasanaDbContext db, IVisibility visibility) : ITaskRowFacetReader
{
    public async Task<IReadOnlyDictionary<long, IReadOnlyList<TagSummary>>> ReadTagsAsync(ReadScope scope, IReadOnlyCollection<long> taskIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return new Dictionary<long, IReadOnlyList<TagSummary>>();

        IQueryable<long> readable = db.Projects.Where(scope.Projects).Select(project => project.Id);
        IQueryable<TaskTag> tags = db.TagsShownThrough(db.TaskHomes.Where(home => readable.Contains(home.ProjectId)));
        var read = await tags.AsNoTracking()
            .Where(tagged => taskIds.Contains(tagged.TaskId))
            .OrderBy(tagged => tagged.Tag.Name.ToLower()).ThenBy(tagged => tagged.TagId)
            .Select(tagged => new { tagged.TaskId, tagged.Tag })
            .ToListAsync(cancellationToken);
        return read.GroupBy(tagged => tagged.TaskId).ToDictionary(task => task.Key, IReadOnlyList<TagSummary> (task) => task.Select(tagged => TagSummary.From(tagged.Tag)).ToList());
    }

    public async Task<List<SectionView>> AddToAsync(IReadOnlyList<SectionView> sections, IReadOnlyCollection<long> fieldIds, CancellationToken cancellationToken)
    {
        long[] taskIds = sections.SelectMany(section => section.Tasks).Select(task => task.Id).Distinct().ToArray();
        IReadOnlyDictionary<long, IReadOnlyList<TagSummary>> tags = await ReadTagsAsync(await visibility.GetScopeAsync(cancellationToken), taskIds, cancellationToken);
        ILookup<long, TaskRowValue> values = await ReadValuesAsync(taskIds, fieldIds, cancellationToken);
        return sections.Select(section => section.Holding(section.Tasks.Select(task => task.Showing(new TaskRowFacets(tags.GetValueOrDefault(task.Id, []), values[task.Id].ToList()))).ToList())).ToList();
    }

    /// <summary>The values of each of the tasks with <paramref name="taskIds" /> for the fields with <paramref name="fieldIds" />.</summary>
    private async Task<ILookup<long, TaskRowValue>> ReadValuesAsync(IReadOnlyCollection<long> taskIds, IReadOnlyCollection<long> fieldIds, CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0 || fieldIds.Count == 0)
            return Enumerable.Empty<long>().ToLookup(id => id, _ => new TaskRowValue(0, null, null));

        List<TaskFieldValue> values = await db.TaskFieldValues.AsNoTracking().Include(value => value.Option)
            .Where(value => taskIds.Contains(value.TaskId) && fieldIds.Contains(value.CustomFieldId))
            .OrderBy(value => value.TaskId).ThenBy(value => value.CustomFieldId)
            .ToListAsync(cancellationToken);
        return values.ToLookup(value => value.TaskId, TaskRowValue.From);
    }
}
