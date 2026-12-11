using Hasana.Application.Refusals;
using Hasana.Application.Validation;

namespace Hasana.Application.Projects;

/// <summary>What adding a person to a project asks.</summary>
public sealed class ProjectMemberForm
{
    public long ProjectId { get; set; }

    /// <summary>The id of the person; null until one is picked.</summary>
    [Chosen(Refusal.UnknownPerson)]
    public long? PersonId { get; set; }
}
