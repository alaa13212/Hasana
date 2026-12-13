using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is empty, or a whole http or https address.</summary>
public sealed class WebAddressAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is string text
                                                   && (string.IsNullOrWhiteSpace(text)
                                                       || (Uri.TryCreate(text.Trim(), UriKind.Absolute, out Uri? address)
                                                           && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)));
}
