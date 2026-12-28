namespace Hasana.Application.Agents;

/// <summary>What <c>create_subtasks</c> answers: the ids of the subtasks it made, in the order sent.</summary>
public sealed record CreatedSubtasks(IReadOnlyList<long> Ids);
