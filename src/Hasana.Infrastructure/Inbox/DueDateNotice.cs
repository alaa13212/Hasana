namespace Hasana.Infrastructure.Inbox;

/// <summary>Who moved a Due date and who the move concerns.</summary>
internal readonly record struct DueDateNotice(long ActorId, bool ShouldTellRequester, bool DidPassRequested);
