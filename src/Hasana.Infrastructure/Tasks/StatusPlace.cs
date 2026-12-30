using System.Linq.Expressions;
using Hasana.Domain.Tasks;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Where statuses stand in the order of <see cref="WorkStatus" />, as the database reads it.</summary>
internal static class StatusPlace
{
    /// <summary>The place of a task's status.</summary>
    public static readonly Expression<Func<TaskItem, int>> OF_TASK = Build();

    private static Expression<Func<TaskItem, int>> Build()
    {
        ParameterExpression task = Expression.Parameter(typeof(TaskItem), "task");
        MemberExpression status = Expression.Property(task, nameof(TaskItem.Status));
        Expression place = Enum.GetValues<WorkStatus>().Reverse()
            .Aggregate((Expression)Expression.Constant(int.MaxValue), (others, value) => Expression.Condition(Expression.Equal(status, Expression.Constant(value)), Expression.Constant((int)value), others));
        return Expression.Lambda<Func<TaskItem, int>>(place, task);
    }
}
