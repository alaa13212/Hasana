namespace Hasana.Domain.Import;

/// <summary>Why a crawl failed.</summary>
public enum CrawlProblem
{
    /// <summary>Asana refused the token.</summary>
    TokenRefused,

    /// <summary>Asana kept not answering.</summary>
    AsanaUnreachable,

    /// <summary>A fetched item could not be kept.</summary>
    ItemNotKept,
}
