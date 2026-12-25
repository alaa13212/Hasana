using Hasana.Domain.Attachments;
using Hasana.Domain.WizardRounds;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Extensions;

internal static class KeptWizardRoundExtensions
{
    /// <summary>What is kept of <paramref name="round" />, which <paramref name="attachment" /> holds, begun when nothing is yet.</summary>
    public static async Task<TaskWizardRound> KeepWizardRoundAsync(this HasanaDbContext db, Attachment attachment, WizardRound round, CancellationToken cancellationToken)
    {
        if (await db.TaskWizardRounds.SingleOrDefaultAsync(item => item.AttachmentId == attachment.Id, cancellationToken) is { } standing)
            return standing;

        TaskWizardRound kept = new() { AttachmentId = attachment.Id, TaskId = attachment.TaskId!.Value, Title = round.Title.AsPlainName(TaskWizardRound.MAX_TITLE_LENGTH) };
        db.TaskWizardRounds.Add(kept);
        return kept;
    }
}
