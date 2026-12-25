using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What a form about one Rule says of what the Rule belongs to: a project or a team's Intake.</summary>
public abstract class RuleHolderFormBase
{
    /// <summary>What the Rule belongs to: a team's Intake whenever one is named, or else a project, the one with the id 0 when none is.</summary>
    public RuleHolder Holder
    {
        get => field.TeamId is { } teamId ? RuleHolder.OfIntake(teamId) : RuleHolder.OfProject(field.ProjectId ?? 0);
        set;
    }
}
