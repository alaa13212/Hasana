using System.Globalization;
using Hasana.Domain.Extensions;
using Hasana.Domain.Tasks;

namespace Hasana.Application.Filtering;

/// <summary>The values a condition takes that are not ids or typed words.</summary>
public static class FilterValues
{
    /// <summary>The person reading, or their teams where a team is asked.</summary>
    public const string ME = "me";

    private const string ROLE_PREFIX = "role:";

    /// <summary>The value that stands for whoever fills the Template role with <paramref name="roleId" />, which only the conditions of a Rule take.</summary>
    public static string OfRole(long roleId) => ROLE_PREFIX + roleId.ToString(CultureInfo.InvariantCulture);

    /// <summary>The id of the Template role <paramref name="value" /> stands for; null for any other value.</summary>
    public static long? RoleIdOf(string value) =>
        value.StartsWith(ROLE_PREFIX, StringComparison.Ordinal) && long.TryParse(value.AsSpan(ROLE_PREFIX.Length), NumberStyles.None, CultureInfo.InvariantCulture, out long id) ? id : null;

    /// <summary>The value a condition on a duration takes for <paramref name="typed" />, empty for a blank one; null for one that cannot be read.</summary>
    public static string? OfDuration(string typed) => Duration.TryRead(typed, out int? seconds) ? seconds?.ToInvariantString() ?? string.Empty : null;
}
