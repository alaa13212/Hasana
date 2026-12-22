namespace Hasana.Infrastructure.Inbox;

/// <summary>What an Inbox item is about, as far as its standing goes.</summary>
internal enum InboxSubject
{
    /// <summary>Nothing that waits for an answer.</summary>
    None,

    /// <summary>Review rounds.</summary>
    Review,

    /// <summary>Decision rounds.</summary>
    Decision,

    /// <summary>The assignment of the task.</summary>
    Assignment,

    /// <summary>The task's place in an Intake.</summary>
    Intake,
}
