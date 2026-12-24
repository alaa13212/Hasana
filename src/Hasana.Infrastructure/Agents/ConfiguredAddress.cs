using Hasana.Application.Agents;
using Microsoft.Extensions.Configuration;

namespace Hasana.Infrastructure.Agents;

/// <summary>The address set as <c>Hasana:PublicUrl</c>, else the one set for emails.</summary>
internal sealed class ConfiguredAddress(IConfiguration configuration) : IConfiguredAddress
{
    public const string PUBLIC_URL_KEY = "Hasana:PublicUrl";

    private static readonly string[] SETTINGS = [PUBLIC_URL_KEY, "Hasana:Email:PublicUrl"];

    public string? Root => SETTINGS.Select(key => configuration[key]).FirstOrDefault(value => !string.IsNullOrWhiteSpace(value))?.TrimEnd('/');

    public bool IsHttps => Uri.TryCreate(Root, UriKind.Absolute, out Uri? root) && root.Scheme == Uri.UriSchemeHttps;
}
