namespace Hasana.Domain.Rules;

/// <summary>How far a job that runs Rules has come: the last action it finished.</summary>
public sealed class RuleProgress
{
    public Guid Id { get; set; }

    /// <summary>Where the Rule of the last finished action stands among those the job runs, counting from 1; 0 before the first.</summary>
    public int RulePlace { get; set; }

    /// <summary>The <see cref="RuleAction.Position" /> of the last finished action; 0 before the first.</summary>
    public int ActionPosition { get; set; }
}
