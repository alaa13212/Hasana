using Hasana.Application.Refusals;
using Hasana.Domain.SignIn;

namespace Hasana.Application.Validation;

/// <summary>The answer is an OpenID Connect issuer: an absolute https address with no query or fragment.</summary>
public sealed class IssuerAddressAttribute() : RefusalAttributeBase(Refusal.InvalidIssuer)
{
    public override bool IsValid(object? value) =>
        value is string text &&
        text.Trim().Length <= SignInProvider.MAX_ISSUER_LENGTH &&
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out Uri? issuer) &&
        issuer.Scheme == Uri.UriSchemeHttps &&
        issuer.Query.Length == 0 &&
        issuer.Fragment.Length == 0;
}
