namespace Hasana.RemoteService;

/// <summary>Where the web app's own interface lives. A method's route is <c>{PREFIX}/{Interface without I}/{Method without Async}</c>.</summary>
public static class RemoteRoutes
{
    public const string PREFIX = "api/app";

    /// <summary>The route under <see cref="PREFIX" /> of <paramref name="method" /> of the interface named <paramref name="service" />.</summary>
    public static string RouteOf(string service, string method) => $"{service[1..]}/{method[..^"Async".Length]}";
}
