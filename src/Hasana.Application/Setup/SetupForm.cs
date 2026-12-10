using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Localisation;

namespace Hasana.Application.Setup;

/// <summary>What the Setup page asks: the organisation's first settings and the first workspace admin.</summary>
public sealed class SetupForm
{
    /// <summary>The work week a new organisation starts with: Sunday to Thursday.</summary>
    public static readonly IReadOnlyList<DayOfWeek> DEFAULT_WORK_WEEK =
        [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday];

    [ValidDisplayName(Refusal.MissingOrganisationName)]
    public string OrganisationName { get; set; } = string.Empty;

    /// <summary>The organisation's IANA time zone, such as Asia/Riyadh.</summary>
    [IanaTimeZone]
    public string TimeZone { get; set; } = string.Empty;

    /// <summary>The days of the organisation's one work week.</summary>
    [WorkWeek]
    public IReadOnlyList<DayOfWeek> WorkWeek { get; set; } = DEFAULT_WORK_WEEK;

    /// <summary>The workspace default language; null when the code sent names no listed language.</summary>
    [ListedLanguage]
    public Language? DefaultLanguage { get; set; } = Language.WORKSPACE_DEFAULT;

    /// <summary>The first workspace admin's name.</summary>
    [ValidDisplayName(Refusal.MissingName)]
    public string AdminName { get; set; } = string.Empty;

    /// <summary>The first workspace admin's email, which they sign in with.</summary>
    [ValidEmailAddress]
    public string AdminEmail { get; set; } = string.Empty;

    /// <summary>The first workspace admin's password.</summary>
    [LongEnoughPassword]
    public string Password { get; set; } = string.Empty;

    /// <summary>The language the first workspace admin reads Hasana in; null when the code sent names no listed language.</summary>
    [ListedLanguage]
    public Language? AdminLanguage { get; set; } = Language.WORKSPACE_DEFAULT;
}
