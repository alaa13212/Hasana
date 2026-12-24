using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The form's answers are complete, as the marked property says.</summary>
public sealed class CompleteAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is true;
}
