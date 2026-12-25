namespace Hasana.Domain.Attachments;

/// <summary>How many rows a table may have, its header included, and how many cells when every row is as wide as its widest.</summary>
public readonly record struct TableLimits(int Rows, int Cells)
{
    /// <summary>A header with 1,000 rows below it, and 200,000 cells: the limits of a table that shows on a screen.</summary>
    public static readonly TableLimits VIEWER = new(1_001, 200_000);

    /// <summary>Whether a table of <paramref name="rows" /> rows, its header included, and <paramref name="columns" /> columns keeps to the limits.</summary>
    public bool Allows(int rows, int columns) => rows <= Rows && (long)rows * columns <= Cells;
}
