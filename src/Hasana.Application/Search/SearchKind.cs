namespace Hasana.Application.Search;

/// <summary>What a search result is.</summary>
public enum SearchKind
{
    Task,

    Project,

    Team,

    Person,

    RecordedDecision,

    Goal,

    /// <summary>A Form that takes answers.</summary>
    Form,
}
