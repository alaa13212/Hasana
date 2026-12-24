namespace Hasana.Domain.Rules;

/// <summary>How far a job that runs Rules has come: the Rule it began last and that Rule's last finished action.</summary>
public sealed class RuleProgress
{
    public Guid Id { get; set; }

    /// <summary>Where the Rule begun last stands among those the job runs, counting from 1; 0 before the first.</summary>
    public int RulePlace { get; set; }

    /// <summary>The <see cref="RuleEffectBase.Position" /> of the last finished action of that Rule; 0 before the first.</summary>
    public int ActionPosition { get; set; }

    /// <summary>The id of the run of that Rule; null when it did not run.</summary>
    public long? RunId { get; set; }

    /// <summary>The <see cref="Rule.Version" /> that run is of; 0 when the Rule did not run.</summary>
    public int RuleVersion { get; set; }
}
