namespace Hasana.Domain.Projects;

/// <summary>What a project is for, which decides the tasks its List view shows by default.</summary>
public enum ProjectKind
{
    /// <summary>Work that ships together; shows every task by default.</summary>
    Delivery,

    /// <summary>Work waiting to be picked up; shows open tasks and the recently closed ones by default.</summary>
    Backlog,
}
