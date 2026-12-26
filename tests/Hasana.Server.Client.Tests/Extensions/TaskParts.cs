using Bunit;
using Hasana.Application.Tasks;
using Hasana.Server.Client.Components;

namespace Hasana.Server.Client.Tests.Extensions;

/// <summary>Gives a part of the Task pane what the pane gives it.</summary>
internal static class TaskParts
{
    /// <summary>Gives the part <paramref name="task" />, whose changes are sent and not shown.</summary>
    public static ComponentParameterCollectionBuilder<TPart> AddTask<TPart>(this ComponentParameterCollectionBuilder<TPart> parameters, TaskDetail task) where TPart : TaskPartBase =>
        parameters.Add(part => part.Detail, task).Add(part => part.Changes, new ShownWithChanges<TaskDetail>(() => { }));
}
