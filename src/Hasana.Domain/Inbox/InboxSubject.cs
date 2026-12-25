namespace Hasana.Domain.Inbox;

/// <summary>What an Inbox item is about, as far as its standing goes.</summary>
public enum InboxSubject
{
    /// <summary>Nothing its standing follows.</summary>
    None,

    /// <summary>Review rounds.</summary>
    Review,

    /// <summary>Decision rounds.</summary>
    Decision,

    /// <summary>The assignment of the task.</summary>
    Assignment,

    /// <summary>The task's place in an Intake.</summary>
    Intake,

    /// <summary>The Status update the project owes.</summary>
    StatusUpdate,

    /// <summary>A Wizard round.</summary>
    WizardRound,
}
