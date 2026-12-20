using Hasana.Application.People;

namespace Hasana.Application.Projects;

/// <summary>What adding a person to a project, or removing them, asks.</summary>
public sealed class ProjectMemberForm : MemberFormBase
{
    public long ProjectId { get; set; }
}
