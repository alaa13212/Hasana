using Hasana.Application.Tasks;

namespace Hasana.Server.Client.Components;

/// <summary>What the pane of a task shows of others: the task above it, null for none or one the person may not read, and whom it can go to.</summary>
public sealed record TaskSurroundings(TaskDetail? Parent, AssigneeCandidates Candidates);
