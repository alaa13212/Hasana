namespace Hasana.Domain.HomePages;

/// <summary>A Widget on a person's Home page, at full or half width.</summary>
public sealed record WidgetPlace(WidgetKind Kind, bool IsFullWidth = false);
