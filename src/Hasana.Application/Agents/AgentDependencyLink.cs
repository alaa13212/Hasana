using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Agents;

/// <summary>A dependency of the task being changed on another task, which blocks it unless <c>Direction</c> says it is blocked by the task; finish to start by default.</summary>
public sealed record AgentDependencyLink(long OtherTaskId, DependencyDirection Direction = DependencyDirection.BlockedBy, DependencyType Type = DependencyType.FinishToStart)
{
    /// <summary>The form that adds, retypes or removes this link on the task <paramref name="taskId" />.</summary>
    public DependencyForm FormFor(long taskId) => new() { TaskId = taskId, OtherTaskId = OtherTaskId, Direction = Direction, Type = Type };
}
