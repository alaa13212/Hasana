using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;

namespace Hasana.Application.Validation;

/// <summary>The answer is empty, or a whole http or https address.</summary>
public sealed class WebAddressAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is string text && (string.IsNullOrWhiteSpace(text) || text.IsWebAddress());
}
