namespace Hasana.Application.Search;

/// <summary>What the tasks shown are when no task is what a search asked for.</summary>
public enum NearMatch
{
    /// <summary>They have every word the search looks for but are outside the place searched.</summary>
    Elsewhere,

    /// <summary>They have some of the words, or words spelled like them.</summary>
    Similar,
}
