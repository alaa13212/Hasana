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

    /// <summary>A Template role that nobody filled.</summary>
    Role,
}
