using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>Every answer passes here, and only a service that knows more than the form refuses one.</summary>
/// <param name="refusal">What the service refuses the answer for.</param>
public sealed class LeftToServiceAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => true;
}
