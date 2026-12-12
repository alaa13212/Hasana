using Hasana.Application.Refusals;
using Hasana.Domain;

namespace Hasana.Application.Validation;

/// <summary>The answer's names, or the names of the items it lists, differ from each other once trimmed, ignoring case.</summary>
public sealed class DistinctNamesAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value)
    {
        IReadOnlyCollection<string?>? names = value is IReadOnlyCollection<INamed> items ? items.Select(item => item.Name).ToList() : value as IReadOnlyCollection<string?>;
        return names is not null && names.Select(name => name?.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Count() == names.Count;
    }
}
