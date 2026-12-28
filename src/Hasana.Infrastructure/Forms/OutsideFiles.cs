using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using Hasana.Application.Attachments;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Domain.Attachments;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Infrastructure.Attachments;
using Hasana.Infrastructure.Changes;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.AspNetCore.DataProtection;

namespace Hasana.Infrastructure.Forms;

internal sealed class OutsideFiles(
    HasanaDbContext db,
    IWorkChanges changes,
    IAttachmentService attachments,
    IAttachmentStorage storage,
    IUploadIntake intake,
    IOutsideLimits limits,
    IDataProtectionProvider protection,
    MalwareScanSettings scanning,
    TimeProvider clock) : IOutsideFiles
{
    private const string PURPOSE = "Hasana.OutsideFile";

    public bool CanTake => scanning.IsEnabled;

    private IDataProtector Protector => protection.CreateProtector(PURPOSE);

    public async Task<long?> FindSizeLimitAsync(CancellationToken cancellationToken) =>
        CanTake ? Math.Min(OutsideSending.MAX_FILE_BYTES, await attachments.GetSizeLimitAsync(cancellationToken)) : null;

    public async Task<string> AddAsync(NewPublicFormFile file, CancellationToken cancellationToken)
    {
        limits.CountUpload();
        Form form = await RequireFormAsync(file.Key, cancellationToken);
        await limits.RequireNotFullAsync(form.Id, cancellationToken);
        long limit = await FindSizeLimitAsync(cancellationToken) ?? throw new RefusedException(Refusal.OutsideFilesNotTaken);
        return await intake.StoreAsync(new UploadBatch([new FileIntake(file.Name, file.Content, file.Length, limit)], PersonId: null), async stored =>
        {
            Attachment added = stored[0].Attachment;
            await changes.ChangeOnProjectAsync(form.ProjectId, async () =>
            {
                added = stored[0].Attachment.Copy();
                (added.FormId, added.IsDraft, added.Scan, added.AddedAt) = ((await RequireFormAsync(file.Key, cancellationToken)).Id, true, intake.FirstScanState, clock.GetUtcNow());
                db.Attachments.Add(added);
                await intake.FollowUpAsync(added, cancellationToken);
            }, cancellationToken);
            return Protector.Protect(added.Id.ToInvariantString());
        }, cancellationToken);
    }

    public async Task<AttachmentContent?> FindPictureAsync(PublicFormPicture picture, CancellationToken cancellationToken)
    {
        long formId;
        try
        {
            formId = (await db.FindPublicFormAsync(picture.Key, cancellationToken)).Id;
        }
        catch (RefusedException)
        {
            return null;
        }

        Attachment? file = await db.Attachments.AsNoTracking().Where(TextOwner.Form(formId).HasPicture)
            .SingleOrDefaultAsync(attachment => attachment.Id == picture.Id && attachment.LeftTextAt == null && attachment.Scan == ScanState.Ready, cancellationToken);
        return file is null ? null : await storage.FindContentAsync(file, AttachmentMedia.Of(file.Name), cancellationToken);
    }

    public long? FindIdOf(string? seal)
    {
        try
        {
            return seal is null ? null : Protector.Unprotect(seal).ParseInvariant<long>();
        }
        catch (CryptographicException)
        {
            return null;
        }
    }

    /// <summary>The Public form whose link has <paramref name="key" />; refuses unless it takes answers from outside and asks for files.</summary>
    private async Task<Form> RequireFormAsync(Guid key, CancellationToken cancellationToken)
    {
        Form form = await db.FindPublicFormAsync(key, cancellationToken);
        return form.Questions.Any(question => question.Kind == FormQuestionKind.Files) ? form : throw new RefusedException(Refusal.FormChanged);
    }
}
