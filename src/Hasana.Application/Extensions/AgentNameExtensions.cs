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

    /// <summary>What heads a Deliverable in its review: its name, or else its kind or the word for one, with its number.</summary>
    public static string ForAgent(this DeliverableHeading heading) => heading.Numbered(heading.GoesBy is { Name: null, Carries: null } ? nameof(Deliverable) : heading.GoesBy.ForAgent());
}
