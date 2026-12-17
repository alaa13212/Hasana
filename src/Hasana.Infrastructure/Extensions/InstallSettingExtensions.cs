using Microsoft.Extensions.Configuration;

namespace Hasana.Infrastructure.Extensions;

internal static class InstallSettingExtensions
{
    /// <summary>The value of the setting <paramref name="key" />; null when it is not set or blank.</summary>
    public static string? FindSetting(this IConfiguration configuration, string key)
    {
        string? value = configuration[key];
        return string.IsNullOrWhiteSpace(value) ? null : value;
    }

    /// <summary>The value of the setting <paramref name="key" />, refused with its environment name when it is not set.</summary>
    public static string RequireSetting(this IConfiguration configuration, string key) =>
        configuration.FindSetting(key) ?? throw new InvalidOperationException($"Set {key.ToEnvironmentName()}.");

    /// <summary>The http or https address in the setting <paramref name="key" />; null when it is not set, refused when it is anything else.</summary>
    public static Uri? FindAddressSetting(this IConfiguration configuration, string key)
    {
        if (configuration.FindSetting(key) is not { } value)
            return null;

        return Uri.TryCreate(value, UriKind.Absolute, out Uri? address) && (address.Scheme == Uri.UriSchemeHttp || address.Scheme == Uri.UriSchemeHttps)
            ? address
            : throw new InvalidOperationException($"Set {key.ToEnvironmentName()} to an http or https address, not {value}.");
    }

    /// <summary>The environment variable that sets <paramref name="key" />, such as Hasana__Storage.</summary>
    public static string ToEnvironmentName(this string key) => key.Replace(":", "__", StringComparison.Ordinal);
}
