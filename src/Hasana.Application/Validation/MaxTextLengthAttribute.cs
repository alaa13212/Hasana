using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is text of at most <paramref name="maxLength" /> characters; empty text is fine.</summary>
public sealed class MaxTextLengthAttribute(Refusal refusal, int maxLength) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is string text && text.Length <= maxLength;
}
