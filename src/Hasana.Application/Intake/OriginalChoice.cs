using System.Linq.Expressions;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Intake;

/// <summary>A task an Intake item can be merged into as its duplicate.</summary>
public sealed record OriginalChoice(long Id, string Name)
{
    /// <summary>The choice of a task, as the database reads it.</summary>
    public static readonly Expression<Func<TaskItem, OriginalChoice>> FROM_TASK = task => new OriginalChoice(task.Id, task.Name);
}
