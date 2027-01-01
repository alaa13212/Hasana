namespace Hasana.Domain.HomePages;

/// <summary>The Widgets on a person's Home page in order, one of each kind at most, and whether the person ever changed them since they began or were reset.</summary>
public sealed record WidgetArrangement(IReadOnlyList<WidgetPlace> Places, bool IsChanged)
{
    /// <summary>How every Home page begins, and what Reset returns it to.</summary>
    public static readonly WidgetArrangement START = new(
        [
            new WidgetPlace(WidgetKind.TodayStrip, true), new WidgetPlace(WidgetKind.MyNumbers, true), new WidgetPlace(WidgetKind.UpNext), new WidgetPlace(WidgetKind.WaitingOnOthers),
            new WidgetPlace(WidgetKind.UpcomingDeadlines), new WidgetPlace(WidgetKind.Projects, true), new WidgetPlace(WidgetKind.TeamNumbers, true), new WidgetPlace(WidgetKind.ActivityGrid),
            new WidgetPlace(WidgetKind.PrivateNotes), new WidgetPlace(WidgetKind.Drafts),
        ],
        false);

    /// <summary>The kinds of Widget the Home page is without.</summary>
    public IReadOnlyList<WidgetKind> MissingKinds() => Enum.GetValues<WidgetKind>().Except(Places.Select(place => place.Kind)).ToList();

    public bool Holds(WidgetKind kind) => Places.Any(place => place.Kind == kind);

    /// <summary>With the Widget of <paramref name="kind" /> put before the one of <paramref name="before" />; last for null or one that is not there.</summary>
    public WidgetArrangement Moved(WidgetKind kind, WidgetKind? before) =>
        before == kind ? this : Without(kind).With(Places.Single(place => place.Kind == kind), before);

    /// <summary>With the Widget of <paramref name="kind" /> at full or half width.</summary>
    public WidgetArrangement Sized(WidgetKind kind, bool isFullWidth) =>
        Changed(Places.Select(place => place.Kind == kind ? place with { IsFullWidth = isFullWidth } : place));

    /// <summary>With the teams of <paramref name="teamIds" /> ticked in the Widget of <paramref name="kind" />, beside those ticked already.</summary>
    public WidgetArrangement WithTeamsTicked(WidgetKind kind, IReadOnlyList<long> teamIds) => Changed(Places.Select(place => place.Kind == kind ? place.Ticked(teamIds) : place));

    /// <summary>With the team <paramref name="teamId" /> no longer ticked in the Widget of <paramref name="kind" />, which follows the person's own once none is. Nothing changes when it was not ticked.</summary>
    public WidgetArrangement WithTeamUnticked(WidgetKind kind, long teamId) =>
        Places.Any(place => place.Kind == kind && place.TeamIds?.Contains(teamId) == true)
            ? Changed(Places.Select(place => place.Kind == kind ? place.Unticked(teamId) : place))
            : this;

    /// <summary>With the Widget of <paramref name="kind" /> about the person's own teams.</summary>
    public WidgetArrangement FollowingOwnTeams(WidgetKind kind) => Changed(Places.Select(place => place.Kind == kind ? place.FollowingOwnTeams() : place));

    /// <summary>With the teams of <paramref name="teamIds" /> ticked in every Widget about teams that has none ticked.</summary>
    public WidgetArrangement WithFirstPick(IReadOnlyList<long> teamIds) => Changed(Places.Select(place => place.HasNoneTicked ? place.Ticked(teamIds) : place));

    /// <summary>Whether the Widget of <paramref name="kind" /> is about teams and has none ticked.</summary>
    public bool HasNoneTicked(WidgetKind kind) => Places.Any(place => place.Kind == kind && place.HasNoneTicked);

    /// <summary>With a fresh Widget of <paramref name="kind" /> last, unless there is one.</summary>
    public WidgetArrangement Added(WidgetKind kind) => Holds(kind) ? this : With(new WidgetPlace(kind), null);

    public WidgetArrangement Without(WidgetKind kind) => Changed(Places.Where(place => place.Kind != kind));

    /// <summary>
    ///     With the Widget of <paramref name="kind" /> as <paramref name="earlier" /> had it, before the first of those that followed it there and still stand.
    ///     It counts as never changed when it did so then and is the same again.
    /// </summary>
    public WidgetArrangement PutBack(WidgetKind kind, WidgetArrangement earlier)
    {
        if (Holds(kind))
            return this;

        WidgetPlace place = earlier.Places.First(candidate => candidate.Kind == kind);
        WidgetPlace? next = earlier.Places.SkipWhile(candidate => candidate.Kind != kind).Skip(1).FirstOrDefault(candidate => Holds(candidate.Kind));
        WidgetArrangement whole = With(place, next?.Kind);
        return !earlier.IsChanged && whole.Places.SequenceEqual(START.Places) ? START : whole;
    }

    private WidgetArrangement With(WidgetPlace place, WidgetKind? before)
    {
        List<WidgetPlace> places = Places.ToList();
        int index = places.FindIndex(candidate => candidate.Kind == before);
        places.Insert(index < 0 ? places.Count : index, place);
        return Changed(places);
    }

    private static WidgetArrangement Changed(IEnumerable<WidgetPlace> places) => new(places.ToList(), true);
}
