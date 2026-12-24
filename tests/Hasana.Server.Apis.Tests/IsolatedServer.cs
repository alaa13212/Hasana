namespace Hasana.Server.Apis.Tests;

/// <summary>What a pooled isolated test server runs.</summary>
internal enum IsolatedServer
{
    /// <summary>Pages and the API, without background workers.</summary>
    Web,

    /// <summary>Pages and the API of an install with an https address, without background workers.</summary>
    WebOnHttps,

    /// <summary>Pages, the API and every background worker, as the all-in-one role runs them.</summary>
    WebAndWorkers,

    /// <summary>Pages, the API and every background worker, with a malware scanner that finds every file clean.</summary>
    WebAndWorkersWithScanner,

    /// <summary>Pages and the API with the extra MCP test tools registered.</summary>
    AgentTools,
}
