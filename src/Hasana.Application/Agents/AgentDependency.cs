// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.Tasks;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Agents;

/// <summary>A dependency of a task as an agent reads it; <c>TaskId</c> is null and <c>Name</c> "Private task" for a task the person may not read, which shows only whether it is still open.</summary>
public sealed record AgentDependency(long? TaskId, string Name, DependencyType Type, bool IsOpen)
{
    /// <summary>What an agent reads in place of the name of a task its person may not read.</summary>
    public const string PRIVATE_NAME = "Private task";

    /// <summary>The dependency <paramref name="view" /> as an agent reads it.</summary>
    public static AgentDependency From(DependencyView view) => new(view.TaskId, view.Name ?? PRIVATE_NAME, view.Type, view.IsOpen);
}
