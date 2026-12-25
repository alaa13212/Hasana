namespace Hasana.Application.Agents;

/// <summary>Which Form an agent reads, by its id or the key of its link, and the task it is to be filled in on, none for one that makes a task.</summary>
public sealed record AgentFormQuery(long? FormId = null, Guid? Key = null, long? TaskId = null);
