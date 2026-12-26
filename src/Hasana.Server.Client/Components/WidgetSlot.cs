using Hasana.Domain.HomePages;

namespace Hasana.Server.Client.Components;

/// <summary>Where a Widget stands on the Home page: the Widgets just before and after it, null at an end, and whether it has a whole row.</summary>
public sealed record WidgetSlot(WidgetPlace Place, WidgetKind? Previous, WidgetKind? Next, bool IsWide)
{
    private const int ROWS_WIDE = 10;
    private const int ROWS_NARROW = 5;

    public WidgetKind Kind => Place.Kind;

    /// <summary>How many rows a list in the Widget shows at first.</summary>
    public int RowCount => IsWide ? ROWS_WIDE : ROWS_NARROW;

    /// <summary>The ids of the teams the Widget is told to be about, as one text; null when it follows the person's own.</summary>
    public string? TeamsKey => Place.TeamIds is { } teamIds ? string.Join(',', teamIds) : null;

    /// <summary>The slots of <paramref name="arrangement" /> in order, a half with none beside it filling its row.</summary>
    public static IReadOnlyList<WidgetSlot> ListOf(WidgetArrangement arrangement)
    {
        List<WidgetSlot> slots = [];
        IReadOnlyList<WidgetPlace> places = arrangement.Places;
        bool isSecondHalf = false;
        for (int index = 0; index < places.Count; index++)
        {
            WidgetPlace? next = places.ElementAtOrDefault(index + 1);
            bool isWide = places[index].IsFullWidth || (!isSecondHalf && next is null or { IsFullWidth: true });
            slots.Add(new WidgetSlot(places[index], index > 0 ? places[index - 1].Kind : null, next?.Kind, isWide));
            isSecondHalf = !isWide && !isSecondHalf;
        }

        return slots;
    }
}
