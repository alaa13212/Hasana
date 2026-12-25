using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>What assigning the task named <paramref name="TaskName" /> asks.</summary>
public sealed record TaskAssignment(string TaskName, AssignTaskForm Form);
