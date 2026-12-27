namespace Hasana.Infrastructure.Deletion;

/// <summary>A task with its Requester, null for none, and the team that assigns it.</summary>
internal readonly record struct RequestedTask(long Id, long? RequesterId, long TeamId);
