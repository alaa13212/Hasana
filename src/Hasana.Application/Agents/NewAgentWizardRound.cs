namespace Hasana.Application.Agents;

/// <summary>A Wizard round an agent adds to a task, in a file called <paramref name="Name" />, with or without <c>.json</c>.</summary>
/// <param name="Content">The text of the Decision Wizard questions file, kept as it is.</param>
/// <param name="PersonIds">The ids of the people asked to answer it; none waits for nobody.</param>
public sealed record NewAgentWizardRound(long TaskId, string Name, string Content, IReadOnlyList<long>? PersonIds = null);
