using Hasana.Domain.HomePages;

namespace Hasana.Server.Client.Browser;

/// <summary>A Widget moved on the Home page to stand before the Widget <c>Before</c>, or last for null.</summary>
public readonly record struct WidgetDrop(WidgetKind Kind, WidgetKind? Before);
