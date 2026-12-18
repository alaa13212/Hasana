namespace Hasana.Infrastructure.Import;

/// <summary>A read of Asana's API: the token and the path below the API's root. Its text never holds the token.</summary>
internal readonly struct AsanaRequest(string token, string path)
{
    public string Token { get; init; } = token;

    public string Path { get; init; } = path;
}
