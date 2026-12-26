using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What a form about one Rule says of what the Rule belongs to: a project, a team's Intake or a person's My Tasks.</summary>
public abstract class RuleHolderFormBase
{
    /// <summary>What the Rule belongs to: a person's My Tasks or a team's Intake whenever one is named, or else a project, the one with the id 0 when none is.</summary>
    public RuleHolder Holder
    {
        get => field switch
        {
            { PersonId: { } personId } => RuleHolder.OfPerson(personId),
            { TeamId: { } teamId } => RuleHolder.OfIntake(teamId),
            _ => RuleHolder.OfProject(field.ProjectId ?? 0),
        };
        set;
    }
}
