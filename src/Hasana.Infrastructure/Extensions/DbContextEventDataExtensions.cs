using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace Hasana.Infrastructure.Extensions;

internal static class DbContextEventDataExtensions
{
    /// <summary>The <typeparamref name="TService" /> of the scope that the context of <paramref name="eventData" /> is leased to.</summary>
    public static TService Scoped<TService>(this DbContextEventData eventData) where TService : notnull => ((HasanaDbContext)eventData.Context!).Scoped<TService>();
}
