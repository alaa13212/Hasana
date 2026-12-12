using System.Collections;
using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer is a list with at least one entry.</summary>
public sealed class NotEmptyAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => value is ICollection { Count: > 0 };
}
