using System.Collections;
using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is a list of at most <paramref name="maxCount" /> items; an empty one is fine.</summary>
public sealed class MaxCountAttribute(Refusal refusal, int maxCount) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is ICollection items && items.Count <= maxCount;
}
