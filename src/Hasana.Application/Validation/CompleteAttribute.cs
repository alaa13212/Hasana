using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>A property that tells whether the form's answers are complete tells so.</summary>
public sealed class CompleteAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is true;
}
