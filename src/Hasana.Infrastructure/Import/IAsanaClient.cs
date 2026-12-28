using System.Text.Json.Nodes;

namespace Hasana.Infrastructure.Import;

/// <summary>Asana's REST API; every call throws <see cref="AsanaException" /> when Asana does not give what was asked for.</summary>
internal interface IAsanaClient
{
    /// <summary>Every record of the list the request names, across its pages, exactly as answered.</summary>
    Task<JsonArray> ReadListAsync(AsanaRequest request, CancellationToken cancellationToken);

    /// <summary>The page of that list at <paramref name="offset" />; the first page for null.</summary>
    Task<AsanaPage> ReadPageAsync(AsanaRequest request, string? offset, CancellationToken cancellationToken);

    /// <summary>The one record the request names.</summary>
    Task<JsonObject> ReadAsync(AsanaRequest request, CancellationToken cancellationToken);

    /// <summary>The content at a download address Asana handed out, which takes no token; also throws for an address that is not https, is not public or redirects too many times.</summary>
    Task<Stream> DownloadAsync(Uri address, CancellationToken cancellationToken);
}
