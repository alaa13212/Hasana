namespace Hasana.Server;

/// <summary>What one Hasana process does, so a large install can run the same image as separate web and worker containers.</summary>
internal enum ProcessRole
{
    /// <summary>Serves pages and the API and runs background jobs.</summary>
    All,

    /// <summary>Serves pages and the API; runs no background jobs.</summary>
    Web,

    /// <summary>Runs background jobs; serves no pages.</summary>
    Worker,
}
