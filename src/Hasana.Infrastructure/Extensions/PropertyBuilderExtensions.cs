using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Ways to store a property that many tables share.</summary>
internal static class PropertyBuilderExtensions
{
    /// <summary>Stores the value whole as JSON; it is changed by setting another.</summary>
    public static void IsStoredAsJson<TValue>(this PropertyBuilder<TValue?> property) where TValue : class =>
        property.HasColumnType("jsonb").HasConversion(value => JsonSerializer.Serialize(value, JsonSerializerOptions.Web), json => JsonSerializer.Deserialize<TValue>(json, JsonSerializerOptions.Web));
}
