using Hasana.Application.Sections;
using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Tasks;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Projects;

internal sealed class ProjectListReader(HasanaDbContext db, ITaskRows taskRows, ISectionProgressReader sectionProgress) : IProjectListReader
{
    private static readonly TaskSortKeys<TaskHome, int> ORDER = new(home => home.Task, home => home.Position, home => home.TaskId);

    public async Task<ProjectListRows> ReadAsync(ProjectListSource source, CancellationToken cancellationToken)
    {
        long projectId = source.Project.Id;
        List<SectionHeading> sections = await db.Sections.AsNoTracking()
            .Where(section => section.ProjectId == projectId)
            .OrderBy(section => section.Position)
            .ThenBy(section => section.Id)
            .Select(section => new SectionHeading(section.Id, section.Name))
            .ToListAsync(cancellationToken);
        TaskRowsReader anyReader = new(ReadScope.ANYBODY, source.Today);
        TaskRowsSource<TaskHome> rows = new(anyReader, ORDER.Order(source.Homes, source.Order), home => home.Task, home => home.SectionId) { IsAllReadable = true };
        return new ProjectListRows(
            sections,
            await taskRows.ReadUnlikedAsync(rows, cancellationToken),
            source.ShouldReadProgress ? await sectionProgress.ReadOnAsync(new SectionProgressRequest(source.Project, sections, source.Today), cancellationToken) : ProjectProgress.NONE);
    }
}
