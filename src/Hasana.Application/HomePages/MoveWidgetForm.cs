using Hasana.Domain.HomePages;

namespace Hasana.Application.HomePages;

/// <summary>What moving a Widget asks besides which: the Widget it goes before; null to go last.</summary>
public sealed class MoveWidgetForm : WidgetForm
{
    public WidgetKind? Before { get; set; }
}
