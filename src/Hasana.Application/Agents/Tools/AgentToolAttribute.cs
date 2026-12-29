namespace Hasana.Application.Agents.Tools;

/// <summary>Marks a method of an interface of <see cref="IAgentToolSets" /> as one tool: a tool of the MCP server and a command of the CLI.</summary>
/// <param name="name">The name agents call the tool by, in snake_case; the CLI writes it with hyphens.</param>
/// <param name="title">What the tool does, in a few words.</param>
[AttributeUsage(AttributeTargets.Method)]
public sealed class AgentToolAttribute(string name, string title) : Attribute
{
    public string Name { get; } = name;

    public string Title { get; } = title;

    /// <summary>Whether a connection that may only read gets the tool.</summary>
    public bool IsReadOnly { get; init; }

    /// <summary>Whether only a connection that may also review gets the tool.</summary>
    public bool IsReview { get; init; }
}
