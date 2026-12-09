using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Localisation;
using Hasana.Domain.SignIn;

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

    /// <summary>The first workspace admin's password; not asked when they sign in through the sign-in provider.</summary>
    [LongEnoughPassword(Unless = nameof(ShouldAdminUseProvider))]
    public string Password { get; set; } = string.Empty;

    /// <summary>The language the first workspace admin reads Hasana in; null when the code sent names no listed language.</summary>
    [ListedLanguage]
    public Language? AdminLanguage { get; set; } = Language.WORKSPACE_DEFAULT;

    /// <summary>Whether setup also connects the organisation's sign-in provider.</summary>
    public bool ShouldConnectProvider { get; set; }

    /// <summary>The sign-in provider's issuer address, such as https://login.alnoor.example.</summary>
    [IssuerAddress(When = nameof(ShouldConnectProvider))]
    public string ProviderIssuer { get; set; } = string.Empty;

    /// <summary>The client id the sign-in provider gave Hasana.</summary>
    [RequiredText(Refusal.MissingClientId, SignInProvider.MAX_CLIENT_ID_LENGTH, When = nameof(ShouldConnectProvider))]
    public string ProviderClientId { get; set; } = string.Empty;

    /// <summary>The client secret the sign-in provider gave Hasana.</summary>
    [RequiredText(Refusal.MissingClientSecret, SignInProviderForm.MAX_CLIENT_SECRET_LENGTH, When = nameof(ShouldConnectProvider))]
    public string ProviderClientSecret { get; set; } = string.Empty;

    /// <summary>The email domains whose verified emails may sign in through the provider, separated by commas.</summary>
    [AllowedDomains(When = nameof(ShouldConnectProvider))]
    public string ProviderAllowedDomains { get; set; } = string.Empty;

    /// <summary>Whether the first workspace admin signs in through the sign-in provider instead of a password account.</summary>
    public bool ShouldAdminUseProvider { get; set; }

    /// <summary>The sign-in provider answers, or null when setup connects none.</summary>
    public SignInProviderForm? ToProviderForm() =>
        ShouldConnectProvider
            ? new SignInProviderForm
            {
                Issuer = ProviderIssuer,
                ClientId = ProviderClientId,
                ClientSecret = ProviderClientSecret,
                AllowedDomains = ProviderAllowedDomains,
            }
            : null;
}
