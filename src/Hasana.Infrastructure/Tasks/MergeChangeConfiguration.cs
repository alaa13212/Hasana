using Hasana.Domain.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Tasks;

/// <summary>Keeps what a merge moved within its record.</summary>
internal sealed class MergeChangeConfiguration : IEntityTypeConfiguration<MergeChange>
{
    public void Configure(EntityTypeBuilder<MergeChange> builder)
    {
        builder.Ignore(change => change.InvolvedTaskIds);
        builder.OwnsMany(change => change.RemovedDependencies, links => links.ToJson());
        builder.OwnsMany(change => change.AddedDependencies, links => links.ToJson());
        builder.OwnsMany(change => change.MovedPlaces, places => places.ToJson());
    }
}
