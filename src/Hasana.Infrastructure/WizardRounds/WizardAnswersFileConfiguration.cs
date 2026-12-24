using Hasana.Domain.WizardRounds;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.WizardRounds;

/// <summary>Ties an answers file to the one attachment it is, and keeps it when its round is purged.</summary>
internal sealed class WizardAnswersFileConfiguration : IEntityTypeConfiguration<WizardAnswersFile>
{
    public void Configure(EntityTypeBuilder<WizardAnswersFile> builder)
    {
        builder.HasOne(file => file.Attachment).WithOne(attachment => attachment.Answers).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(file => file.Round).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
