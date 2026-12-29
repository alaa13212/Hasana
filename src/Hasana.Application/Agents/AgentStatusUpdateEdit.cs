using System.ComponentModel;
using Hasana.Domain.Projects;

namespace Hasana.Application.Agents;

/// <summary>What an agent editing a Status update asks, each part left out to keep it.</summary>
public sealed record AgentStatusUpdateEdit(
    [property: Description("The Status update to change.")]
    long StatusUpdateId,
    [property: Description("How the project is going.")]
    StatusUpdateValue? Value = null,
    [property: Description("A new title.")]
    string? Title = null,
    [property: Description("The current progress as Markdown.")]
    string? CurrentProgress = null,
    [property: Description("What is next as Markdown.")]
    string? NextSteps = null);
