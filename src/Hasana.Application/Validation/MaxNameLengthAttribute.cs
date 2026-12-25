using Hasana.Application.Refusals;
using Hasana.Domain;

namespace Hasana.Application.Validation;

/// <summary>The answer is a list of named items whose names are each, trimmed, at most <paramref name="maxLength" /> characters.</summary>
public sealed class MaxNameLengthAttribute(Refusal refusal, int maxLength) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is IEnumerable<INamed> items && items.All(item => item.Name.Trim().Length <= maxLength);
}
