using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Projects;

namespace Hasana.Application.Projects;

/// <summary>What giving a person a Project role asks.</summary>
public sealed class ProjectRoleForm
{
    public long ProjectId { get; set; }

    /// <summary>The id of the person; null until one is picked.</summary>
    [Chosen(Refusal.MissingPerson, Refusal.UnknownPerson)]
    public long? PersonId { get; set; }

    [NotBlank(Refusal.MissingProjectRole)]
    [MaxTextLength(Refusal.ProjectRoleTooLong, ProjectRole.MAX_LABEL_LENGTH)]
    public string Label { get; set; } = string.Empty;
}
