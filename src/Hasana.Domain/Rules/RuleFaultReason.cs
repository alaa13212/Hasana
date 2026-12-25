namespace Hasana.Domain.Rules;

/// <summary>Why a <see cref="Rule" /> cannot use something it names.</summary>
public enum RuleFaultReason
{
    /// <summary>It was removed or deleted.</summary>
    Removed,

    /// <summary>The person was deactivated.</summary>
    Deactivated,

    /// <summary>The person left the team they are assigned in.</summary>
    LeftTeam,

    /// <summary>The team was retired, or that in which the person is assigned.</summary>
    Retired,

    /// <summary>Neither a person nor a team filled the Template role when the project was made.</summary>
    NotFilled,

    /// <summary>A team filled the Template role, and only a person can follow a task.</summary>
    TeamCannotFollow,

    /// <summary>A team filled the Template role, and the condition that names it takes only people.</summary>
    FilledByTeam,

    /// <summary>A person filled the Template role, and the condition that names it takes only teams.</summary>
    FilledByPerson,
}
