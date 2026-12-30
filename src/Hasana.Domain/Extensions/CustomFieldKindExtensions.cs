using Hasana.Domain.Tasks;

namespace Hasana.Domain.Extensions;

/// <summary>What the kinds of field have in common.</summary>
public static class CustomFieldKindExtensions
{
    /// <summary>The kinds a project's tasks can be grouped by.</summary>
    public static readonly IReadOnlyList<CustomFieldKind> GROUPED_KINDS = [CustomFieldKind.Dropdown, CustomFieldKind.Date, CustomFieldKind.Duration];

    /// <summary>The kinds a Workload can sum.</summary>
    public static readonly IReadOnlyList<CustomFieldKind> SUMMED_KINDS = [CustomFieldKind.Number, CustomFieldKind.Duration];

    /// <summary>The kinds a Portfolio field may have.</summary>
    public static readonly IReadOnlyList<CustomFieldKind> PORTFOLIO_KINDS = [CustomFieldKind.Text, CustomFieldKind.Number, CustomFieldKind.Dropdown];

    /// <summary>Whether a value of <paramref name="kind" /> lines up at the end of its column.</summary>
    public static bool IsAmount(this CustomFieldKind kind) => SUMMED_KINDS.Contains(kind);
}
