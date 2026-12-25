namespace Hasana.Domain.People;

/// <summary>What sort of Actor made a change, task, comment or notice; stored as its number.</summary>
public enum ActorKind
{
    /// <summary>A person, by themselves.</summary>
    Person,

    /// <summary>A person's agent, acting for them.</summary>
    Agent,

    /// <summary>GitHub, no person.</summary>
    GitHub,

    /// <summary>Hasana itself, with nobody behind the change, such as a date that passed.</summary>
    Hasana,

    /// <summary>A Rule of a project or an Intake, no person.</summary>
    Rule,

    /// <summary>Someone without an account, through a Public form.</summary>
    Outside,
}
