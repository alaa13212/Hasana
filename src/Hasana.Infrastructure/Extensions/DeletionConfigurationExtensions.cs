using Hasana.Domain.Deletion;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Extensions;

internal static class DeletionConfigurationExtensions
{
    private const string DELETED_FILTER = "deleted_at IS NOT NULL";

    /// <summary>Indexes the deleted rows, and only them, by when they were deleted.</summary>
    public static void IndexDeleted<T>(this EntityTypeBuilder<T> builder) where T : DeletableBase =>
        builder.HasIndex(item => item.DeletedAt).HasFilter(DELETED_FILTER);
}
