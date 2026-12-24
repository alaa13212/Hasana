using Microsoft.AspNetCore.Http;

namespace Hasana.RemoteService.Server;

/// <summary>One request for a remote method.</summary>
/// <param name="ArgumentCount">How many arguments the method takes.</param>
/// <param name="BodyLimit">The most bytes the request's body has.</param>
public readonly record struct RemoteCall(HttpContext Http, int ArgumentCount, int BodyLimit);
