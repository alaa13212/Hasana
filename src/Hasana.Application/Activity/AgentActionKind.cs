namespace Hasana.Application.Activity;

/// <summary>What an entry of the list of an agent's actions records.</summary>
public enum AgentActionKind
{
    /// <summary>A change of a task, kept in its Activity history.</summary>
    TaskChange,

    /// <summary>A comment on a task.</summary>
    Comment,

    /// <summary>A request for the review of a deliverable.</summary>
    ReviewRequest,

    /// <summary>A verdict on a review.</summary>
    Verdict,

    /// <summary>An answer to a Decision request.</summary>
    DecisionAnswer,

    /// <summary>A change of a project, kept in its Project activity.</summary>
    ProjectChange,
}
