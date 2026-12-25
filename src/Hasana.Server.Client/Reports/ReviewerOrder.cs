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
        IOrderedEnumerable<ReviewerRow> ordered = rows
            .OrderBy(row => row.Reviewer.Kind)
            .ThenBy(row => row.Reviewer.Kind == ReviewerKind.Person && FigureOf(row.Figures, sort) is null);
        ordered = sort == ReviewerSort.Name && IsDescending
            ? ordered.ThenByDescending(PersonName, StringComparer.CurrentCultureIgnoreCase)
            : ordered.ThenBy(row => row.Reviewer.Kind == ReviewerKind.Person ? direction * FigureOf(row.Figures, sort) : null);
        if (sort == ReviewerSort.Waiting)
            ordered = ordered.ThenBy(row => row.Reviewer.Kind == ReviewerKind.Person ? direction * row.Figures.Waiting : 0);

        return ordered.ThenBy(row => row.Reviewer.Name, StringComparer.CurrentCultureIgnoreCase).ThenBy(row => row.Reviewer.Id).ToList();
    }

    private static string? PersonName(ReviewerRow row) => row.Reviewer.Kind == ReviewerKind.Person ? row.Reviewer.Name : null;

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
