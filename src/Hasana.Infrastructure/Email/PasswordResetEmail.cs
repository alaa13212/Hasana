using Hasana.Domain.People;

namespace Hasana.Infrastructure.Email;

/// <summary>A password reset email's reader, the link's secret and the organisation's branding.</summary>
internal readonly record struct PasswordResetEmail(Person To, string Token, EmailBrand Brand);
