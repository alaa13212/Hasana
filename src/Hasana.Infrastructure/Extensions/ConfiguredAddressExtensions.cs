using Hasana.Application.Agents;

namespace Hasana.Infrastructure.Extensions;

internal static class ConfiguredAddressExtensions
{
    /// <summary>Whom a push service writes to about this install's messages: its own address as set now; null when it is not an https one, and then the install sends no push.</summary>
    public static string? FindPushContact(this IConfiguredAddress address) => address.IsHttps ? address.Root : null;
}
