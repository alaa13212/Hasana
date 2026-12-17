namespace Hasana.Infrastructure.Import;

/// <summary>A read of Asana's API: the token and the path below the API's root.</summary>
internal readonly record struct AsanaRequest(string Token, string Path);
