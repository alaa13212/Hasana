namespace Hasana.Application.Agents;

/// <summary>How far a person is with a Wizard round.</summary>
public enum AgentWizardPersonState
{
    NotStarted,

    /// <summary>They answered or noted something and have not finished.</summary>
    Answering,

    Finished,
}
