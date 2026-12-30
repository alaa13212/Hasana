namespace Hasana.Application.MyWork;

/// <summary>What a person owes on a task.</summary>
public enum OwedKind
{
    /// <summary>A verdict on a Work review.</summary>
    Review,

    /// <summary>A decision on a Decision request.</summary>
    Decision,

    /// <summary>The answers to a Wizard round, which have no date.</summary>
    WizardRound,

    /// <summary>Asking somebody else for a stalled review or decision in place of its deactivated Author, which has no date.</summary>
    StalledAsk,
}
