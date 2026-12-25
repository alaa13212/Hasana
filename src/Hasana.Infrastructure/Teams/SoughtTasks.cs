using Hasana.Domain.Tasks;
using Hasana.Domain.Visibility;

namespace Hasana.Infrastructure.Teams;

/// <summary>Tasks that may keep a team from being deleted or retired, and what the caller may read.</summary>
internal readonly record struct SoughtTasks(IQueryable<TaskItem> Items, ReadScope Scope);
