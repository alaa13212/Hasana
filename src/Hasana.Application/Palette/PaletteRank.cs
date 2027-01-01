using Hasana.Domain.Search;

namespace Hasana.Application.Palette;

/// <summary>Where the Command palette lists an item among others by how well its name matches and whether it was opened lately, the lowest first.</summary>
public static class PaletteRank
{
    /// <summary>The rank of the task whose number was typed.</summary>
    public const int NUMBERED = -STEP * OPENED_LATELY_LIFT;

    /// <summary>How far apart two matches stand of which one is a step better.</summary>
    public const int STEP = 2;

    /// <summary>How far an item opened lately moves up: past a match one step better, and not as far as one two steps better.</summary>
    public const int OPENED_LATELY_LIFT = 3;

    /// <summary>The rank of an item that matches as well as <paramref name="match" /> says.</summary>
    public static int Of(NameMatch match, bool isOpenedLately) =>
        match == NameMatch.Number ? NUMBERED : (int)match * STEP - (isOpenedLately ? OPENED_LATELY_LIFT : 0);
}
