namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for the differences between two lists of numbers.</summary>
internal static class DifferenceExtensions
{
    private const int MAX_EDITS = 1_000;

    /// <summary>
    ///     The steps that turn <paramref name="before" /> into <paramref name="after" />, in order. When the lists differ too much to compare, the
    ///     middle of the lists, between what they share at the start and at the end, is removed whole and added whole.
    /// </summary>
    public static IReadOnlyList<ListEdit> EditsTo(this int[] before, int[] after, CancellationToken cancellationToken)
    {
        int start = 0;
        while (start < before.Length && start < after.Length && before[start] == after[start])
            start++;

        int end = 0;
        while (end < before.Length - start && end < after.Length - start && before[^(end + 1)] == after[^(end + 1)])
            end++;

        List<ListEdit> script = Enumerable.Range(0, start).Select(index => new ListEdit(ListEditKind.Keep, index)).ToList();
        script.AddRange(Middle(new Window(before, after, start, end), cancellationToken));
        script.AddRange(Enumerable.Range(before.Length - end, end).Select(index => new ListEdit(ListEditKind.Keep, index)));
        return script;
    }

    private static IReadOnlyList<ListEdit> Middle(Window window, CancellationToken cancellationToken)
    {
        if (window.BeforeLength > 0 && window.AfterLength > 0)
        {
            List<ListEdit>? found = Search(window, cancellationToken);
            if (found is not null)
                return found;
        }

        return Enumerable.Range(window.Start, window.BeforeLength).Select(index => new ListEdit(ListEditKind.Remove, index))
            .Concat(Enumerable.Range(window.Start, window.AfterLength).Select(index => new ListEdit(ListEditKind.Add, index))).ToList();
    }

    private static List<ListEdit>? Search(Window window, CancellationToken cancellationToken)
    {
        int limit = Math.Min(window.BeforeLength + window.AfterLength, MAX_EDITS);
        int offset = limit + 1;
        int[] furthest = new int[2 * limit + 3];
        List<int[]> rows = new();
        for (int edits = 0; edits <= limit; edits++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            rows.Add((int[])furthest.Clone());
            for (int diagonal = -edits; diagonal <= edits; diagonal += 2)
            {
                int x = IsDown(furthest, new Diagonal(offset, diagonal, edits)) ? furthest[offset + diagonal + 1] : furthest[offset + diagonal - 1] + 1;
                int y = x - diagonal;
                while (x < window.BeforeLength && y < window.AfterLength && window.BeforeAt(x) == window.AfterAt(y))
                {
                    x++;
                    y++;
                }

                furthest[offset + diagonal] = x;
                if (x >= window.BeforeLength && y >= window.AfterLength)
                    return Walk(new Trace(rows, offset), window);
            }
        }

        return null;
    }

    private static List<ListEdit> Walk(Trace trace, Window window)
    {
        List<ListEdit> script = new();
        int x = window.BeforeLength;
        int y = window.AfterLength;
        for (int edits = trace.Rows.Count - 1; edits >= 0; edits--)
        {
            int diagonal = x - y;
            int previousDiagonal = IsDown(trace.Rows[edits], new Diagonal(trace.Offset, diagonal, edits)) ? diagonal + 1 : diagonal - 1;
            int previousX = trace.Rows[edits][trace.Offset + previousDiagonal];
            int previousY = previousX - previousDiagonal;
            while (x > previousX && y > previousY)
            {
                x--;
                y--;
                script.Add(new ListEdit(ListEditKind.Keep, window.Start + x));
            }

            if (edits > 0)
                script.Add(x == previousX ? new ListEdit(ListEditKind.Add, window.Start + previousY) : new ListEdit(ListEditKind.Remove, window.Start + previousX));

            x = previousX;
            y = previousY;
        }

        script.Reverse();
        return script;
    }

    private static bool IsDown(int[] furthest, Diagonal at) =>
        at.Number == -at.Edits || (at.Number != at.Edits && furthest[at.Offset + at.Number - 1] < furthest[at.Offset + at.Number + 1]);

    /// <summary>A diagonal of the search, <paramref name="Number" /> of them from the middle one, after <paramref name="Edits" /> edits.</summary>
    private readonly record struct Diagonal(int Offset, int Number, int Edits);

    /// <summary>What the search saw: how far along each diagonal it got after each number of edits.</summary>
    private readonly record struct Trace(List<int[]> Rows, int Offset);

    /// <summary>The lists without their first <see cref="Start" /> items and last <see cref="End" /> items.</summary>
    private readonly record struct Window(int[] Before, int[] After, int Start, int End)
    {
        public int BeforeLength => Before.Length - Start - End;

        public int AfterLength => After.Length - Start - End;

        public int BeforeAt(int index) => Before[Start + index];

        public int AfterAt(int index) => After[Start + index];
    }
}
