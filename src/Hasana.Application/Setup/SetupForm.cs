using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;
using Hasana.Domain.Names;
using Hasana.Domain.People;

namespace Hasana.Application.Setup;

/// <summary>What the Setup page asks: the organisation's first settings and the first workspace admin.</summary>
public sealed class SetupForm
{
    /// <summary>The work week a new organisation starts with: Sunday to Thursday.</summary>
    public static readonly IReadOnlyList<DayOfWeek> DEFAULT_WORK_WEEK =
        [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday];

    public string OrganisationName { get; set; } = string.Empty;

    /// <summary>The organisation's IANA time zone, such as Asia/Riyadh.</summary>
    public string TimeZone { get; set; } = string.Empty;

    /// <summary>The days of the organisation's one work week.</summary>
    public IReadOnlyList<DayOfWeek> WorkWeek { get; set; } = DEFAULT_WORK_WEEK;

    /// <summary>The workspace default language; null when the code sent names no listed language.</summary>
    public Language? DefaultLanguage { get; set; } = Language.WORKSPACE_DEFAULT;

    /// <summary>The first workspace admin's name.</summary>
    public string AdminName { get; set; } = string.Empty;

    /// <summary>The first workspace admin's email, which they sign in with.</summary>
    public string AdminEmail { get; set; } = string.Empty;

    /// <summary>The first workspace admin's password.</summary>
    public string Password { get; set; } = string.Empty;

    /// <summary>Every reason the form would be refused, in the order the Setup page asks; empty when it is complete.</summary>
    public IReadOnlyList<Refusal> FindRefusals()
    {
        List<Refusal> refusals = new();
        if (!DisplayName.IsValid(OrganisationName))
            refusals.Add(Refusal.MissingOrganisationName);
        if (!IsIanaTimeZone(TimeZone))
            refusals.Add(Refusal.UnknownTimeZone);
        if (WorkWeek.Count == 0 || !WorkWeek.All(Enum.IsDefined))
            refusals.Add(Refusal.InvalidWorkWeek);
        if (DefaultLanguage is null)
            refusals.Add(Refusal.UnlistedLanguage);
        if (!DisplayName.IsValid(AdminName))
            refusals.Add(Refusal.MissingName);
        if (!EmailAddress.IsValid(AdminEmail))
            refusals.Add(Refusal.InvalidEmail);
        if (!PasswordRule.IsLongEnough(Password))
            refusals.Add(Refusal.ShortPassword);

        return refusals;
    }

    private static bool IsIanaTimeZone(string id) => TimeZoneInfo.TryFindSystemTimeZoneById(id, out TimeZoneInfo? zone) && zone.HasIanaId;
}
