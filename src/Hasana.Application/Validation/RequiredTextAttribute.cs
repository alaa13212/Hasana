using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is text that is not blank and, trimmed, at most <paramref name="maxLength" /> characters.</summary>
public sealed class RequiredTextAttribute(Refusal refusal, int maxLength) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) =>
        value is string text && !string.IsNullOrWhiteSpace(text) && text.Trim().Length <= maxLength;
}
