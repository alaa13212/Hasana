using System.Net.Mail;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Localisation;

namespace Hasana.Application.Setup;

/// <summary>What the Setup page asks: the organisation's first settings and the first workspace admin.</summary>
public sealed class SetupForm
{
    public const int MAX_NAME_LENGTH = 200;
    public const int MAX_EMAIL_LENGTH = 320;

    /// <summary>The work week a new organisation starts with: Sunday to Thursday.</summary>
    public static readonly IReadOnlyList<DayOfWeek> DEFAULT_WORK_WEEK =
        [DayOfWeek.Sunday, DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday];

    public string OrganisationName { get; set; } = string.Empty;

    /// <summary>The organisation's IANA time zone, such as Asia/Riyadh.</summary>
    public string TimeZone { get; set; } = string.Empty;

    /// <summary>The days of the organisation's one work week.</summary>
    public IReadOnlyList<DayOfWeek> WorkWeek { get; set; } = DEFAULT_WORK_WEEK;

    /// <summary>The code of the workspace default language, such as ar.</summary>
    public string DefaultLanguage { get; set; } = Language.WORKSPACE_DEFAULT.Code;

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
        if (!IsFilledIn(OrganisationName))
            refusals.Add(Refusal.MissingOrganisationName);
        if (!IsIanaTimeZone(TimeZone))
            refusals.Add(Refusal.UnknownTimeZone);
        if (!WorkWeek.Any(Enum.IsDefined))
            refusals.Add(Refusal.EmptyWorkWeek);
        if (Language.Find(DefaultLanguage) is null)
            refusals.Add(Refusal.UnlistedLanguage);
        if (!IsFilledIn(AdminName))
            refusals.Add(Refusal.MissingName);
        if (!IsEmail(AdminEmail))
            refusals.Add(Refusal.InvalidEmail);
        if (!PasswordRule.IsLongEnough(Password))
            refusals.Add(Refusal.ShortPassword);

        return refusals;
    }

    private static bool IsFilledIn(string name) => !string.IsNullOrWhiteSpace(name) && name.Trim().Length <= MAX_NAME_LENGTH;

    private static bool IsIanaTimeZone(string id) => TimeZoneInfo.TryFindSystemTimeZoneById(id, out TimeZoneInfo? zone) && zone.HasIanaId;

    private static bool IsEmail(string email) =>
        email.Trim().Length <= MAX_EMAIL_LENGTH &&
        MailAddress.TryCreate(email.Trim(), out MailAddress? address) &&
        address.Address == email.Trim();
}
