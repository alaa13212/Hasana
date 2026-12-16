namespace Hasana.Infrastructure.Activity;

/// <summary>The steps that turn one list into another by removing and adding items, found with Myers' difference algorithm.</summary>
internal static class EditScript
{
    /// <summary>
    ///     The steps that turn the first list of <paramref name="comparison" /> into the second, in order. When more than its
    ///     <see cref="Comparison{T}.MaxEdits" /> items differ, the middle of the lists, between what they share at the start and at the
    ///     end, is removed whole and added whole.
    /// </summary>
    public static IReadOnlyList<Edit> Between<T>(Comparison<T> comparison) where T : IEquatable<T>
    {
        int start = 0;
        while (start < comparison.Before.Count && start < comparison.After.Count && comparison.Before[start].Equals(comparison.After[start]))
            start++;

        int end = 0;
        while (end < comparison.Before.Count - start && end < comparison.After.Count - start && comparison.Before[^(end + 1)].Equals(comparison.After[^(end + 1)]))
            end++;

        List<Edit> script = Enumerable.Range(0, start).Select(index => new Edit(EditKind.Keep, index)).ToList();
        script.AddRange(Middle(new Window<T>(comparison, start, end)));
        script.AddRange(Enumerable.Range(comparison.Before.Count - end, end).Select(index => new Edit(EditKind.Keep, index)));
        return script;
    }

    private static IReadOnlyList<Edit> Middle<T>(Window<T> window) where T : IEquatable<T>
    {
        if (window.BeforeLength > 0 && window.AfterLength > 0)
        {
            List<Edit>? found = Search(window);
            if (found is not null)
                return found;
        }

        return Enumerable.Range(window.Start, window.BeforeLength).Select(index => new Edit(EditKind.Remove, index))
            .Concat(Enumerable.Range(window.Start, window.AfterLength).Select(index => new Edit(EditKind.Add, index))).ToList();
    }

    private static List<Edit>? Search<T>(Window<T> window) where T : IEquatable<T>
    {
        int limit = Math.Min(window.BeforeLength + window.AfterLength, window.Lists.MaxEdits);
        int offset = limit + 1;
        int[] furthest = new int[2 * limit + 3];
        List<int[]> rows = new();
        for (int edits = 0; edits <= limit; edits++)
        {
            rows.Add((int[])furthest.Clone());
            for (int diagonal = -edits; diagonal <= edits; diagonal += 2)
            {
                bool isDown = diagonal == -edits || (diagonal != edits && furthest[offset + diagonal - 1] < furthest[offset + diagonal + 1]);
                int x = isDown ? furthest[offset + diagonal + 1] : furthest[offset + diagonal - 1] + 1;
                int y = x - diagonal;
                while (x < window.BeforeLength && y < window.AfterLength && window.BeforeAt(x).Equals(window.AfterAt(y)))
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

    private static List<Edit> Walk<T>(Trace trace, Window<T> window)
    {
        List<Edit> script = new();
        int x = window.BeforeLength;
        int y = window.AfterLength;
        for (int edits = trace.Rows.Count - 1; edits >= 0; edits--)
        {
            int[] furthest = trace.Rows[edits];
            int diagonal = x - y;
            bool isDown = diagonal == -edits || (diagonal != edits && furthest[trace.Offset + diagonal - 1] < furthest[trace.Offset + diagonal + 1]);
            int previousDiagonal = isDown ? diagonal + 1 : diagonal - 1;
            int previousX = furthest[trace.Offset + previousDiagonal];
            int previousY = previousX - previousDiagonal;
            while (x > previousX && y > previousY)
            {
                x--;
                y--;
                script.Add(new Edit(EditKind.Keep, window.Start + x));
            }

            if (edits > 0)
                script.Add(x == previousX ? new Edit(EditKind.Add, window.Start + previousY) : new Edit(EditKind.Remove, window.Start + previousX));

            x = previousX;
            y = previousY;
        }

        script.Reverse();
        return script;
    }

    /// <summary>What the search saw: how far along each diagonal it got after each number of edits.</summary>
    private readonly record struct Trace(List<int[]> Rows, int Offset);

    /// <summary>The lists without their first <see cref="Start" /> items and last <see cref="End" /> items.</summary>
    private readonly record struct Window<T>(Comparison<T> Lists, int Start, int End)
    {
        public int BeforeLength => Lists.Before.Count - Start - End;

        public int AfterLength => Lists.After.Count - Start - End;

        public T BeforeAt(int index) => Lists.Before[Start + index];

        public T AfterAt(int index) => Lists.After[Start + index];
    }
}
