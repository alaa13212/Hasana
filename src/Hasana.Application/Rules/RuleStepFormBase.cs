using Hasana.Domain.Rules;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Rules;

/// <summary>What both the trigger and an action of a Rule may name, as it is chosen; null for what is not named.</summary>
public abstract class RuleStepFormBase
{
    public long? SectionId { get; set; }

    public WorkStatus? Status { get; set; }

    public long? PersonId { get; set; }

    public long? TeamId { get; set; }

    /// <summary>The Template role whose filler is meant, in a Rule of a project template.</summary>
    public long? RoleId { get; set; }

    public long? FieldId { get; set; }

    public long? OptionId { get; set; }

    public long? TagId { get; set; }

    /// <summary>The date a trigger waits for or counts from, or that an action sets, moves or clears.</summary>
    public RuleDate? Date { get; set; }

    /// <summary>The day the Rule starts on, or that an action sets the date to.</summary>
    public RuleDay? Day { get; set; }
}
