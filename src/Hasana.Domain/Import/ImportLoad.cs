using Hasana.Domain.People;

namespace Hasana.Domain.Import;

/// <summary>One load of crawled Asana projects into Hasana; what it adds carries its id, so removing the load removes exactly that.</summary>
public sealed class ImportLoad
{
    public long Id { get; set; }

    public ImportLoadKind Kind { get; set; }

    public ImportLoadState State { get; set; }

    public long StartedById { get; set; }

    public DateTimeOffset StartedAt { get; set; }

    /// <summary>When the load finished, failed or was stopped; null while it runs.</summary>
    public DateTimeOffset? EndedAt { get; set; }

    /// <summary>Counts the slices queued; only the job of the latest one goes on.</summary>
    public int Slice { get; set; }

    public Person StartedBy { get; set; } = null!;

    /// <summary>The projects the load brings in, in the order it brings them.</summary>
    public List<ImportLoadProject> Projects { get; set; } = new();

    /// <summary>Ends the running load in <paramref name="state" />.</summary>
    public void End(ImportLoadState state, DateTimeOffset now)
    {
        State = state;
        EndedAt = now;
    }
}
