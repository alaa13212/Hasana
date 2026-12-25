using Hasana.Application.Goals;

namespace Hasana.Server.Client.Components;

/// <summary>A row of the table of goals: a goal where it stands under the goals folded open.</summary>
/// <param name="Path">The ids of the goals folded open above it and its own, joined by dashes; it tells apart the places of a goal under several parents.</param>
/// <param name="Depth">How many goals are folded open above it.</param>
public sealed record GoalLine(GoalListRow Row, string Path, int Depth, bool IsOpen)
{
    private const char SEPARATOR = '-';

    /// <summary>The lines of <paramref name="list" />: its top goals, each followed by its sub-goals where <paramref name="isOpen" /> says its path is folded open.</summary>
    public static IReadOnlyList<GoalLine> LinesOf(GoalList list, Func<string, bool> isOpen)
    {
        return Under(list.Goals, null).ToList();

        IEnumerable<GoalLine> Under(IReadOnlyList<GoalListRow> rows, GoalLine? above) => rows.SelectMany(row =>
        {
            string path = above is null ? $"{row.Goal.Id}" : $"{above.Path}{SEPARATOR}{row.Goal.Id}";
            GoalLine line = new(row, path, above is null ? 0 : above.Depth + 1, row.ListedSubgoalCount > 0 && isOpen(path));
            return line.IsOpen ? Under(list.SubgoalsOf(row.Goal.Id), line).Prepend(line) : [line];
        });
    }

    /// <summary>The id of the goal that <paramref name="path" /> leads to.</summary>
    public static long GoalIdOf(string path) => long.TryParse(path[(path.LastIndexOf(SEPARATOR) + 1)..], out long id) ? id : 0;
}
