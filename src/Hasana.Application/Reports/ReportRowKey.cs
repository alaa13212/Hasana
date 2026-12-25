using System.Text.Json.Serialization;

namespace Hasana.Application.Reports;

/// <summary>What tells a row of a grouped Report from the others: the id of its team, project or Tag, the option of the field, or the Review type and Deliverable kind.</summary>
public sealed record ReportRowKey(ReportRowKind Kind)
{
    /// <summary>The row of what has no team, project, review, Tag or value.</summary>
    public static readonly ReportRowKey NONE = new(ReportRowKind.None);

    /// <summary>The row of what the reader may not read by name.</summary>
    public static readonly ReportRowKey PRIVATE = new(ReportRowKind.Private);

    /// <summary>The id of the team, project or Tag; null for any other row.</summary>
    public long? Id { get; init; }

    /// <summary>The name of the field's option; null for any other row.</summary>
    public string? Option { get; init; }

    /// <summary>The Review type and Deliverable kind; null for any other row.</summary>
    public ReviewTypeAndKind? TypeAndKind { get; init; }

    /// <summary>The key two rows share when their names differ only in case.</summary>
    [JsonIgnore]
    public ReportRowKey Folded => this with { Option = Option?.ToLowerInvariant(), TypeAndKind = TypeAndKind?.Folded };

    /// <summary>The row of the team, project or Tag with <paramref name="id" />.</summary>
    public static ReportRowKey Of(long id) => new(ReportRowKind.Named) { Id = id };

    /// <summary>The row of the option called <paramref name="option" />.</summary>
    public static ReportRowKey Of(string option) => new(ReportRowKind.Named) { Option = option };

    /// <summary>The row of <paramref name="typeAndKind" />.</summary>
    public static ReportRowKey Of(ReviewTypeAndKind typeAndKind) => new(ReportRowKind.Named) { TypeAndKind = typeAndKind };
}
