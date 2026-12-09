namespace Hasana.Server;

/// <summary>What one Hasana process does.</summary>
internal enum ProcessRole
{
    /// <summary>Serves pages and the API and runs background jobs.</summary>
    All,

    /// <summary>Serves pages and the API; runs no background jobs.</summary>
    Web,

    /// <summary>Runs background jobs; serves no pages or API.</summary>
    Worker,
}

/// <summary>What each <see cref="ProcessRole" /> does.</summary>
internal static class ProcessRoleExtensions
{
    extension(ProcessRole role)
    {
        public bool ShouldRunJobs => role != ProcessRole.Web;

        public bool ShouldServePages => role != ProcessRole.Worker;
    }
}
