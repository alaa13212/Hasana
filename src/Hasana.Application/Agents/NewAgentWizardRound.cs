using System.ComponentModel;

namespace Hasana.Application.Agents;

/// <summary>A Wizard round an agent adds to a task, in a file called <paramref name="Name" />, with or without <c>.json</c>.</summary>
/// <param name="Content">The text of the Decision Wizard questions file, kept as it is.</param>
/// <param name="PersonIds">The ids of the people asked to answer it; none waits for nobody.</param>
public sealed record NewAgentWizardRound(
    [property: Description("The task to ask it on.")]
    long TaskId,
    [property: Description("The name of the file.")]
    string Name,
    [property: Description("The JSON text of the questions file.")]
    string Content,
    [property: Description("The people asked to answer, at most 200.")]
    IReadOnlyList<long>? PersonIds = null);
