namespace Hasana.Server.Apis.Tests;

/// <summary>What a server that tests share runs.</summary>
internal enum ServerKind
{
    /// <summary>Pages and the API, without background workers.</summary>
    Web,

    /// <summary>Pages and the API of an install with an https address, without background workers.</summary>
    WebOnHttps,

    /// <summary>Pages and the API of an install that sends email, whose background workers do not run by themselves.</summary>
    WebWithEmail,

    /// <summary>Pages, the API and every background worker, as the all-in-one role runs them.</summary>
    WebAndWorkers,

    /// <summary>Pages, the API and every background worker, with a malware scanner of each test's own.</summary>
    WebAndWorkersWithScanner,

    /// <summary>Pages and the API with the extra MCP test tools registered.</summary>
    AgentTools,
}
