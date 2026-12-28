using Hasana.Domain.People;

namespace Hasana.Domain.Import;

/// <summary>One load of crawled Asana projects, and of the portfolios and goals that go with them, into Hasana; what it adds carries its id, so removing the load removes exactly that.</summary>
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

    /// <summary>Whether what the load added stays in Hasana: once it finished, or failed only in its link step.</summary>
    public bool IsKept { get; set; }

    /// <summary>Whether the milestones, dependencies and task templates across its projects are settled, and the project templates reported.</summary>
    public bool IsJoined { get; set; }

    /// <summary>How many times the step that joins its projects failed.</summary>
    public int JoinFailures { get; set; }

    /// <summary>How many times its link step failed.</summary>
    public int LinkFailures { get; set; }

    public Person StartedBy { get; set; } = null!;

    /// <summary>The projects the load brings in, in the order it brings them.</summary>
    public List<ImportLoadProject> Projects { get; set; } = new();

    /// <summary>The portfolios the load brings in after its projects, in the order it brings them.</summary>
    public List<ImportLoadPortfolio> Portfolios { get; set; } = new();

    /// <summary>The goals the load brings in after its portfolios, in the order it brings them: each after its sub-goals among them.</summary>
    public List<ImportLoadGoal> Goals { get; set; } = new();

    /// <summary>Ends the running load in <paramref name="state" />, keeping what it added only when it finished.</summary>
    public void End(ImportLoadState state, DateTimeOffset now)
    {
        State = state;
        EndedAt = now;
        IsKept = state == ImportLoadState.Finished;
    }

    /// <summary>Ends the running load failed, keeping what it added, after its link step failed every try.</summary>
    public void FailKeeping(DateTimeOffset now)
    {
        End(ImportLoadState.Failed, now);
        IsKept = true;
    }
}
