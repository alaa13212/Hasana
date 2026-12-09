namespace Hasana.Application.Refusals;

/// <summary>A plain reason code for a request Hasana refuses, which the interface shows in the member's language.</summary>
public enum Refusal
{
    /// <summary>The install is already set up, so setup never runs again.</summary>
    AlreadySetUp,

    /// <summary>The organisation name is empty or longer than the limit.</summary>
    MissingOrganisationName,

    /// <summary>The time zone is not an IANA time zone, such as Asia/Riyadh.</summary>
    UnknownTimeZone,

    /// <summary>The work week has no days.</summary>
    EmptyWorkWeek,

    /// <summary>The language is not one Hasana lists.</summary>
    UnlistedLanguage,

    /// <summary>The person's name is empty or longer than the limit.</summary>
    MissingName,

    /// <summary>The email is not a single bare address, such as huda@example.com.</summary>
    InvalidEmail,

    /// <summary>The password is shorter than the minimum length.</summary>
    ShortPassword,

    /// <summary>No password account has this email and password; which of the two is wrong is never said.</summary>
    WrongEmailOrPassword,
}
