namespace Hasana.Server.Client.Components;

/// <summary>The rows a page draws before any come near the window: <paramref name="total" /> at most, dealt out to its lists in order.</summary>
public sealed class FirstRows(int total)
{
    private int _left = total;

    /// <summary>How many of its <paramref name="count" /> rows the next list draws, <paramref name="most" /> at most.</summary>
    public int Take(int count, int most = RowsInView<object>.STEP)
    {
        int taken = Math.Min(Math.Min(count, most), _left);
        _left -= taken;
        return taken;
    }
}
