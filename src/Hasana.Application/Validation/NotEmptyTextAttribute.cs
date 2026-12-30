using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is text of at least one character, which may be white space.</summary>
public sealed class NotEmptyTextAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is string { Length: > 0 };
}
