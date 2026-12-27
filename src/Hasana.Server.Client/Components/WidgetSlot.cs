using Hasana.Domain.HomePages;

namespace Hasana.Server.Client.Components;

/// <summary>Where a Widget stands on the Home page: the Widgets just before and after it, null at an end, and whether it has a whole row.</summary>
public sealed record WidgetSlot(WidgetPlace Place, WidgetKind? Previous, WidgetKind? Next, bool IsWide)
{
    private const int ROWS_NARROW = 5;

    public WidgetKind Kind => Place.Kind;

    /// <summary>How many rows a list in the Widget shows at first.</summary>
    public int RowCount => IsWide ? WidgetPlace.ROWS_WIDE : ROWS_NARROW;

    /// <summary>The ids of the teams the Widget is told to be about, as one text; null when it follows the person's own.</summary>
    public string? TeamsKey => Place.TeamIds is { } teamIds ? string.Join(',', teamIds) : null;

    /// <summary>The slots of <paramref name="arrangement" /> in order. A half fills its row when none stands beside it, and so do both halves of a row when only one of them is of <paramref name="quiet" />.</summary>
    public static IReadOnlyList<WidgetSlot> ListOf(WidgetArrangement arrangement, IReadOnlySet<WidgetKind> quiet)
    {
        List<WidgetSlot> slots = [];
        IReadOnlyList<WidgetPlace> places = arrangement.Places;
        WidgetPlace? firstHalf = null;
        for (int index = 0; index < places.Count; index++)
        {
            WidgetPlace place = places[index];
            WidgetPlace? next = places.ElementAtOrDefault(index + 1);
            WidgetPlace? beside = place.IsFullWidth ? null : firstHalf ?? (next is { IsFullWidth: false } ? next : null);
            bool isWide = beside is null || quiet.Contains(place.Kind) != quiet.Contains(beside.Kind);
            slots.Add(new WidgetSlot(place, index > 0 ? places[index - 1].Kind : null, next?.Kind, isWide));
            firstHalf = beside is not null && firstHalf is null ? place : null;
        }

        return slots;
    }
}
