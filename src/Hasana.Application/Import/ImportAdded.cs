namespace Hasana.Application.Import;

/// <summary>How many rows of each kind a load has added to Hasana so far.</summary>
public readonly record struct ImportAdded(int Projects, int Tasks, int Comments, int Attachments)
{
    public int Portfolios { get; init; }

    public int Goals { get; init; }

    /// <summary>The rows <paramref name="readout" /> counts.</summary>
    public static ImportAdded From(ImportAddedReadout readout) =>
        new(readout.Projects, readout.Tasks, readout.Comments, readout.Attachments) { Portfolios = readout.Portfolios, Goals = readout.Goals };
}

/// <summary>The rows of each kind that came from one load, counted.</summary>
public readonly record struct ImportAddedReadout(int Projects, int Tasks, int Comments, int Attachments, int Portfolios, int Goals);
