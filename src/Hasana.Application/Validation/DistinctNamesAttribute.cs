using Hasana.Application.Refusals;
using Hasana.Domain;

namespace Hasana.Application.Validation;

/// <summary>The answer's names, or the names of the items it lists, differ from each other once trimmed, ignoring case.</summary>
public sealed class DistinctNamesAttribute(Refusal refusal) : RefusalAttributeBase(refusal)
{
    public override bool IsValid(object? value) => NamesIn(value) is { } names && names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == names.Count;

    public override string? NameBreaking(object? value) =>
        NamesIn(value)?.GroupBy(name => name, StringComparer.OrdinalIgnoreCase).FirstOrDefault(same => same.Count() > 1)?.Key;

    private static List<string?>? NamesIn(object? value)
    {
        IEnumerable<string?>? names = value is IReadOnlyCollection<INamed> items ? items.Select(item => (string?)item.Name) : value as IReadOnlyCollection<string?>;
        return names?.Select(name => name?.Trim()).ToList();
    }
}
