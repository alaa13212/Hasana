namespace Hasana.Infrastructure.Attachments;

/// <summary>How many rows a table may have, its header included, and how many cells when every row is as wide as its widest.</summary>
internal readonly record struct TableLimits(int Rows, int Cells);
