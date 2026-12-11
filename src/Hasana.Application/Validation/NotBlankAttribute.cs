using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is text with something in it besides white space.</summary>
public sealed class NotBlankAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is string text && !string.IsNullOrWhiteSpace(text);
}
