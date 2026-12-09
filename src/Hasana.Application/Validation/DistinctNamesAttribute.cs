using Hasana.Application.Refusals;

namespace Hasana.Application.Validation;

/// <summary>The answer's names differ from each other once trimmed, ignoring case.</summary>
public sealed class DistinctNamesAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) =>
        value is IReadOnlyCollection<string?> names &&
        names.Select(name => name?.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == names.Count;
}
