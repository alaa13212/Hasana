using Hasana.Application.Tasks;
using Hasana.Infrastructure.Tasks;

namespace Hasana.Infrastructure.Projects;

/// <summary>Whose dependencies to read, for whom: the project, the tasks it shows its reader and whether it shows only open ones.</summary>
internal sealed record DependencyLinesRequest(long ProjectId, IReadOnlyList<TaskRow> Shown, bool IsOpenOnly, TaskRowsReader Reader);
