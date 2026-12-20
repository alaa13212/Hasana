using Hasana.Application.Projects;
using Hasana.Domain.Projects;

// ReSharper disable NotAccessedPositionalProperty.Global -- an agent reads these answer fields, not this code.

namespace Hasana.Application.Agents;

/// <summary>A Status update as an agent reads it, its two parts as Markdown.</summary>
public sealed record AgentStatusUpdate(StatusUpdateSummary Summary, string CurrentProgress, string NextSteps, ProgressSnapshot? Progress);
