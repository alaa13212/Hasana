namespace Hasana.Infrastructure.Import;

/// <summary>The next thing a running load does, as its slice number <paramref name="Slice" />.</summary>
internal readonly record struct ImportStep(long LoadId, int Slice, ImportStepKind Kind)
{
    /// <summary>The id of the person who started the load.</summary>
    public required long StarterId { get; init; }

    /// <summary>The id of the crawled project, portfolio or goal the step brings in; 0 for a step that brings in none.</summary>
    public long SourceId { get; init; }
}
