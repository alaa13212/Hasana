namespace Hasana.Application.Import;

/// <summary>How many rows of each kind a load has added to Hasana so far.</summary>
public readonly record struct ImportAdded(int Projects, int Tasks, int Comments, int Attachments)
{
    public int Portfolios { get; init; }

    public int Goals { get; init; }
}
