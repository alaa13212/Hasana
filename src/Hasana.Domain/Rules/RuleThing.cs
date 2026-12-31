namespace Hasana.Domain.Rules;

/// <summary>A kind of thing a <see cref="Rule" /> names and that can go.</summary>
public enum RuleThing
{
    Section,
    Person,
    Team,

    /// <summary>A Custom field.</summary>
    Field,

    /// <summary>An option of a Custom field.</summary>
    Option,
    Tag,
    Project,
    Task,

    /// <summary>A Template role: one of a project template, or one a Rule made from it still names.</summary>
    Role,
    Form,

    /// <summary>A section a person made on their own My Tasks.</summary>
    MyTaskSection,

    /// <summary>A team's kind of deliverable.</summary>
    DeliverableKind,
}
