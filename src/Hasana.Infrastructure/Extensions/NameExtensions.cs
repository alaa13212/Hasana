namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for names people type.</summary>
internal static class NameExtensions
{
    /// <summary>Whether the two names are the same once trimmed, ignoring case.</summary>
    public static bool IsSameName(this string name, string other) => string.Equals(name.Trim(), other.Trim(), StringComparison.CurrentCultureIgnoreCase);
}
