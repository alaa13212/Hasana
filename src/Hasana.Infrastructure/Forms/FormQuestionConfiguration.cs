using Hasana.Domain.Forms;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Forms;

/// <summary>Stores <see cref="FormQuestion.Kind" /> and <see cref="FormQuestion.Fills" /> as their names, and lets go of a Custom field that is gone.</summary>
internal sealed class FormQuestionConfiguration : IEntityTypeConfiguration<FormQuestion>
{
    private const int MAX_NAME_LENGTH = 20;

    public void Configure(EntityTypeBuilder<FormQuestion> builder)
    {
        builder.Property(question => question.Kind).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.Property(question => question.Fills).HasConversion<string>().HasMaxLength(MAX_NAME_LENGTH);
        builder.HasOne(question => question.CustomField).WithMany().OnDelete(DeleteBehavior.SetNull);
    }
}
