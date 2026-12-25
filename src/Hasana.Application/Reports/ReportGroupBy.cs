using System.Text.Json.Serialization;

namespace Hasana.Application.Reports;

/// <summary>How the table of a Report is grouped.</summary>
/// <param name="FieldName">The name of the Custom field, for <see cref="ReportGrouping.Field" />; null for any other.</param>
public readonly record struct ReportGroupBy(ReportGrouping Grouping, string? FieldName = null)
{
    /// <summary>The longest name of a Custom field a Report is grouped by.</summary>
    public const int MAX_FIELD_NAME_LENGTH = 200;

    /// <summary>The same with the field's name in lower case, which it shares with every field of that name.</summary>
    [JsonIgnore]
    public ReportGroupBy Folded => this with { FieldName = FieldName?.ToLowerInvariant() };

    /// <summary>Whether it is a grouping there is, with a field named exactly when it needs one.</summary>
    [JsonIgnore]
    public bool IsValid => Enum.IsDefined(Grouping) && (Grouping == ReportGrouping.Field ? !string.IsNullOrWhiteSpace(FieldName) && FieldName.Length <= MAX_FIELD_NAME_LENGTH : FieldName is null);
}
