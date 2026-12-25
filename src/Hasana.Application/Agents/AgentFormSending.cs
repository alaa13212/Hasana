namespace Hasana.Application.Agents;

/// <summary>
///     What an agent sending a Form asks: the key of its link, the version the answers are given to, an answer for each question answered, the task to fill it in on, none to make one, and whether the
///     person agreed that more people can read that task afterwards.
/// </summary>
public sealed record AgentFormSending(Guid Key, int Version, IReadOnlyList<AgentFormAnswer>? Answers = null, long? TaskId = null, bool HasConfirmedReaders = false);
