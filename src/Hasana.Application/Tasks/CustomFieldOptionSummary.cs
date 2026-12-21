using Hasana.Domain.Tasks;

namespace Hasana.Application.Tasks;

/// <summary>One choice of a Dropdown custom field.</summary>
public sealed record CustomFieldOptionSummary(long Id, string Name)
{
    /// <summary>The summary of <paramref name="option" />.</summary>
    public static CustomFieldOptionSummary From(CustomFieldOption option) => new(option.Id, option.Name);
}
