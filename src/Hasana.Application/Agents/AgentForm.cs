// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

using Hasana.Application.Forms;
using Hasana.Application.Search;

namespace Hasana.Application.Agents;

/// <summary>An open Form as an agent finds it, with the team that owns its project and nothing of the project itself.</summary>
public sealed record AgentForm(long Id, string Name, string TeamName)
{
    /// <summary>The row for <paramref name="result" />.</summary>
    public static AgentForm From(FormResult result) => new(result.Id, result.Name, result.TeamName);

    /// <summary>The row for <paramref name="form" />.</summary>
    public static AgentForm From(OfferedForm form) => new(form.Id, form.Name, form.TeamName);

    /// <summary>The row for <paramref name="form" /> of <paramref name="project" />.</summary>
    public static AgentForm From(FormSummary form, FormProject project) => new(form.Id, form.Name, project.TeamName);
}
