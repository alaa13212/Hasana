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

    /// <summary>Nobody filled the Template role when the project was made.</summary>
    NotFilled,
}
