using Hasana.Domain.Projects;

namespace Hasana.Application.Agents;

/// <summary>What an agent editing a Status update asks, each part left out to keep it.</summary>
public sealed record AgentStatusUpdateEdit(long StatusUpdateId, StatusUpdateValue? Value = null, string? Title = null, string? CurrentProgress = null, string? NextSteps = null);
