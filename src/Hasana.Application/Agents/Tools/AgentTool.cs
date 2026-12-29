using System.ComponentModel;
using System.Reflection;
using Hasana.Domain.Agents;

namespace Hasana.Application.Agents.Tools;

/// <summary>One tool of <see cref="IAgentToolSets" />; no other can be made.</summary>
public sealed class AgentTool
{
    /// <summary>Every tool, by set.</summary>
    public static IReadOnlyList<AgentTool> All { get; } =
        [.. typeof(IAgentToolSets).GetProperties().SelectMany(set => set.PropertyType.GetMethods().Select(method => new AgentTool(set, method)))];

    private readonly PropertyInfo _set;

    /// <summary>The method of the set's interface that is the tool.</summary>
    public MethodInfo Method { get; }

    /// <summary>The name agents call the tool by, such as <c>get_task</c>.</summary>
    public string Name { get; }

    public string Title { get; }

    public string Description { get; }

    /// <summary>Whether a connection that may only read gets the tool.</summary>
    public bool IsReadOnly { get; }

    /// <summary>The least access a connection needs to get the tool.</summary>
    public AgentAccess Access { get; }

    /// <summary>The name of the set that holds the tool.</summary>
    public string SetName => _set.Name;

    /// <summary>Whether the tool answers with something, not only that it is done.</summary>
    public bool HasAnswer => Method.ReturnType.IsGenericType;

    /// <summary>What the caller sends the tool.</summary>
    public IEnumerable<ParameterInfo> Arguments => Method.GetParameters().Where(parameter => parameter.ParameterType != typeof(CancellationToken));

    private AgentTool(PropertyInfo set, MethodInfo method)
    {
        AgentToolAttribute tool = method.GetCustomAttribute<AgentToolAttribute>()!;
        _set = set;
        Method = method;
        Name = tool.Name;
        Title = tool.Title;
        Description = method.GetCustomAttribute<DescriptionAttribute>()!.Description;
        IsReadOnly = tool.IsReadOnly;
        Access = tool.IsReadOnly ? AgentAccess.ReadOnly : tool.IsReview ? AgentAccess.ReadChangeAndReview : AgentAccess.ReadAndChange;
    }

    /// <summary>The object of <paramref name="sets" /> that runs the tool.</summary>
    public object RunnerIn(IAgentToolSets sets) => _set.GetValue(sets)!;
}
