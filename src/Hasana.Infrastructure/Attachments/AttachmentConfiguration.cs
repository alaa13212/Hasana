using Hasana.Domain.Attachments;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace Hasana.Infrastructure.Attachments;

/// <summary>Ties an attachment to the one task, project, Form, Task template, Private note, goal or project template it belongs to and the comment, round or Recorded decision it is on, keeps whoever added it, and hides attachments taken off.</summary>
internal sealed class AttachmentConfiguration : IEntityTypeConfiguration<Attachment>
{
    private const string ONE_OWNER_CONSTRAINT = "ck_attachments_one_owner";

    public void Configure(EntityTypeBuilder<Attachment> builder)
    {
        builder.HasQueryFilter(attachment => attachment.DeletedAt == null);
        builder.ToTable(table => table.HasCheckConstraint(ONE_OWNER_CONSTRAINT, "num_nonnulls(task_id, project_id, form_id, task_template_id, private_note_id, goal_id, project_template_id) = 1"));
        builder.HasOne(attachment => attachment.Task).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.Project).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.Form).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.TaskTemplate).WithMany(template => template.Attachments).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.TaskTemplateTask).WithMany(task => task.Attachments).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.PrivateNote).WithMany(note => note.Attachments).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.Goal).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.ProjectTemplate).WithMany().OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.AddedBy).WithMany().OnDelete(DeleteBehavior.Restrict);
        builder.HasOne(attachment => attachment.Comment).WithMany(comment => comment.Attachments).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.ReviewRound).WithMany(round => round.Attachments).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.DecisionRound).WithMany(round => round.Attachments).OnDelete(DeleteBehavior.Cascade);
        builder.HasOne(attachment => attachment.RecordedDecision).WithMany().OnDelete(DeleteBehavior.Cascade);
    }
}
