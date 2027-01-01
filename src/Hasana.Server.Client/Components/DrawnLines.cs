namespace Hasana.Server.Client.Components;

/// <summary>How many lines of a long list are drawn: the first ones, and more in steps.</summary>
internal sealed class DrawnLines
{
    /// <summary>How many lines are drawn at first, and how many each step adds.</summary>
    private const int STEP = 60;

    public int Count { get; private set; } = STEP;

    /// <summary>Draws one step more.</summary>
    public void More() => Count += STEP;

    /// <summary>Draws the lines through the one at <paramref name="place" />.</summary>
    public void Reach(int place)
    {
        while (place >= Count)
            More();
    }

    /// <summary>Goes back to the first lines.</summary>
    public void Restart() => Count = STEP;
}
