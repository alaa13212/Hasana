using System.Text.Json.Serialization;
using Hasana.Domain.Rules;

namespace Hasana.Application.ProjectTemplates;

/// <summary>Who fills the Template role with <paramref name="RoleId" /> in a new project: a person or a team, or nobody when neither is named.</summary>
public readonly record struct TemplateRoleFill(long RoleId, long? PersonId = null, long? TeamId = null)
{
    /// <summary>Whether a person or a team is named.</summary>
    [JsonIgnore]
    public bool IsFilled => PersonId is not null || TeamId is not null;

    /// <summary>Whether a person or a team fills the role, or nobody does.</summary>
    [JsonIgnore]
    public RoleFilling Filling => this switch
    {
        { PersonId: not null } => RoleFilling.Person,
        { TeamId: not null } => RoleFilling.Team,
        _ => RoleFilling.Nobody,
    };
}
