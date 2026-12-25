using Hasana.Application.Reports;

namespace Hasana.Server.Client.Reports;

/// <summary>The order of a reviewer table's rows, those that are no person always last.</summary>
public readonly record struct ReviewerOrder(ReviewerSort Sort, bool IsDescending)
{
    /// <summary>Late reviews waiting now, most first.</summary>
    public static readonly ReviewerOrder START = new(ReviewerSort.Waiting, IsDescending: true);

    /// <summary>The order after <paramref name="sort" /> is picked: names from the first and figures from the highest, the other way round when it is picked again.</summary>
    public ReviewerOrder Pick(ReviewerSort sort) => new(sort, sort == Sort ? !IsDescending : sort != ReviewerSort.Name);

    /// <summary><paramref name="rows" /> in this order, where a row without the figure follows those with it.</summary>
    public IReadOnlyList<ReviewerRow> Arrange(IEnumerable<ReviewerRow> rows)
    {
        ReviewerSort sort = Sort;
        int direction = IsDescending ? -1 : 1;
        ILookup<bool, ReviewerRow> arePeople = rows.ToLookup(row => row.Reviewer.Kind == ReviewerKind.Person);
        IOrderedEnumerable<ReviewerRow> people = arePeople[true].OrderBy(row => FigureOf(row.Figures, sort) is null);
        people = sort == ReviewerSort.Name && IsDescending
            ? people.ThenByDescending(row => row.Reviewer.Name, StringComparer.CurrentCultureIgnoreCase)
            : people.ThenBy(row => direction * FigureOf(row.Figures, sort));
        if (sort == ReviewerSort.Waiting)
            people = people.ThenBy(row => direction * row.Figures.Waiting);

        return ByName(people).Concat(ByName(arePeople[false].OrderBy(row => row.Reviewer.Kind))).ToList();
    }

    /// <summary><paramref name="rows" /> with those that stand alike by name.</summary>
    private static IOrderedEnumerable<ReviewerRow> ByName(IOrderedEnumerable<ReviewerRow> rows) =>
        rows.ThenBy(row => row.Reviewer.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(row => row.Reviewer.Id);

    /// <summary>The figure of <paramref name="figures" /> under <paramref name="sort" />; null when there is none, and the same for everyone by name.</summary>
    private static double? FigureOf(ReviewFigures figures, ReviewerSort sort) => sort switch
    {
        ReviewerSort.Name => 0,
        ReviewerSort.Asked => figures.Asked,
        ReviewerSort.Late => figures.LateShare,
        ReviewerSort.Answer => figures.TypicalAnswer?.TotalHours,
        ReviewerSort.LateBy => figures.TypicalDaysLate,
        ReviewerSort.Waiting => figures.WaitingLate,
        _ => throw new ArgumentOutOfRangeException(nameof(sort), sort, "No figure stands under this heading."),
    };
}
