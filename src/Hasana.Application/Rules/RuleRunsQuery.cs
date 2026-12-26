namespace Hasana.Application.Rules;

/// <summary>Which runs of a Rule are asked for.</summary>
public sealed class RuleRunsQuery
{
    /// <summary>How many runs are shown at first, and how many more each time.</summary>
    public const int PAGE_SIZE = 50;

    /// <summary>The most pages one read may ask for.</summary>
    public const int MAX_PAGES = 20;

    /// <summary>The most runs that can be read.</summary>
    public const int MAX_RUNS = MAX_PAGES * PAGE_SIZE;

    public long RuleId { get; set; }

    /// <summary>How many pages of the newest runs to read.</summary>
    public int Pages { get; set; } = 1;
}
