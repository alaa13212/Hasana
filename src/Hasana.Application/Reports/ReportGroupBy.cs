using System.Text.Json.Serialization;
using Hasana.Domain.Names;

namespace Hasana.Application.Reports;

/// <summary>How the table of a Report is grouped.</summary>
/// <param name="FieldName">The name of the Custom field, for <see cref="ReportGrouping.Field" />; null for any other.</param>
public readonly record struct ReportGroupBy(ReportGrouping Grouping, string? FieldName = null)
{
    /// <summary>The same with the field's name in lower case, which it shares with every field of that name.</summary>
    [JsonIgnore]
    public ReportGroupBy Folded => this with { FieldName = FieldName?.ToLowerInvariant() };

    /// <summary>Whether it is a grouping there is, with a field named exactly when it needs one.</summary>
    [JsonIgnore]
    public bool IsValid => Enum.IsDefined(Grouping) && (Grouping == ReportGrouping.Field ? !string.IsNullOrWhiteSpace(FieldName) && FieldName.Length <= DisplayName.MAX_LENGTH : FieldName is null);
}
