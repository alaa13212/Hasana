using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is something picked from a list, not left empty.</summary>
public sealed class ChosenAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is not null;
}
