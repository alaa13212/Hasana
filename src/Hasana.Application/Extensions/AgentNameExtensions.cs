using Hasana.Application.Reviews;
using Hasana.Domain.Reviews;

namespace Hasana.Application.Extensions;

/// <summary>What agents read for things that may have no name of their own.</summary>
public static class AgentNameExtensions
{
    /// <summary>The name of <paramref name="kind" />, or what it carries for a built-in one.</summary>
    public static string NameForAgent(this DeliverableKindSummary kind) => kind.Name.Length > 0 ? kind.Name : kind.Carries.ToString();

    /// <summary>What an Expected deliverable goes by: its name, or what its built-in kind carries.</summary>
    public static string ForAgent(this ExpectedDeliverableName name) => name.Name ?? name.Carries?.ToString() ?? string.Empty;
}
