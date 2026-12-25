namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for ids agents give.</summary>
internal static class AgentIdExtensions
{
    /// <summary>The id an agent gave; null for 0, by which it asks for none.</summary>
    public static long? UnlessNone(this long id) => id == 0 ? null : id;
}
