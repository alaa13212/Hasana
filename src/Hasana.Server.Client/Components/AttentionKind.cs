namespace Hasana.Server.Client.Components;

/// <summary>What kind of action a Home attention line asks of the person.</summary>
public enum AttentionKind
{
    Task,

    Review,

    Decision,

    WizardRound,

    StalledAsk,

    Intake,

    StatusUpdate,

    Waiting,
}
