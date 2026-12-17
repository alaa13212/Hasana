using Hasana.Domain.Localisation;
using Hasana.Domain.People;

namespace Hasana.Infrastructure.Email;

/// <summary>An invite email's reader, the branding of the organisation inviting them, the link's secret and the workspace default language.</summary>
internal readonly record struct InviteEmail(Person To, EmailBrand Brand, string Token, Language Language);
