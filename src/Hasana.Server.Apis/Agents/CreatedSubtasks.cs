namespace Hasana.Server.Apis.Agents;

/// <summary>What <c>create_subtasks</c> answers: the ids of the subtasks it made, in the order sent.</summary>
internal sealed record CreatedSubtasks(IReadOnlyList<long> Ids);
