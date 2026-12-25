using Hasana.Domain.Tasks;

namespace Hasana.Application.Rules;

/// <summary>What both the trigger and an action of a Rule may name, as it is chosen; null for what is not named.</summary>
public abstract class RuleStepFormBase
{
    public long? SectionId { get; set; }

    public WorkStatus? Status { get; set; }

    public long? PersonId { get; set; }

    public long? TeamId { get; set; }
}
