using System.Text.Json.Serialization;
using Hasana.Domain.Rules;

namespace Hasana.Application.Rules;

/// <summary>What a form about one Rule says of what the Rule belongs to: a project or a team's Intake.</summary>
public abstract class RuleHolderFormBase
{
    /// <summary>The project the Rule belongs to; 0 for a Rule of an Intake.</summary>
    public long ProjectId { get; set; }

    /// <summary>The team whose Intake the Rule belongs to; null for a Rule of a project.</summary>
    public long? TeamId { get; set; }

    /// <summary>What the Rule belongs to.</summary>
    [JsonIgnore]
    public RuleHolder Holder => TeamId is { } teamId ? RuleHolder.OfIntake(teamId) : RuleHolder.OfProject(ProjectId);
}
