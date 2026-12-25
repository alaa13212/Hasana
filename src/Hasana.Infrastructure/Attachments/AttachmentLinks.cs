using System.Security.Cryptography;
using System.Text.Json;
using Hasana.Application.Agents;
using Hasana.Application.Attachments;
using Hasana.Application.Refusals;
using Hasana.Application.Visibility;
using Hasana.Domain.Attachments;
using Hasana.Domain.Visibility;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Attachments;

internal sealed class AttachmentLinks(HasanaDbContext db, IVisibility visibility, IAttachmentStorage storage, IHasanaAddress hasana, IDataProtectionProvider protection, TimeProvider clock) : IAttachmentLinkService
{
    private const string PURPOSE = "Hasana.AttachmentLink";

    private IDataProtector Protector => protection.CreateProtector(PURPOSE);

    public async Task<AttachmentLink> CreateAsync(long attachmentId, CancellationToken cancellationToken)
    {
        ReadScope scope = await visibility.GetScopeAsync(cancellationToken);
        Attachment file = await db.ReadableAttachments(scope).AsNoTracking()
                              .SingleOrDefaultAsync(attachment => attachment.Id == attachmentId && attachment.TaskId != null && !attachment.IsDraft && attachment.StorageKey != null, cancellationToken)
                          ?? throw new RefusedException(Refusal.UnknownAttachment);
        if (file.Scan != ScanState.Ready)
            throw new RefusedException(Refusal.AttachmentBlocked);

        DateTimeOffset expiresAt = clock.GetUtcNow() + AttachmentDownload.LINK_LIFETIME;
        AttachmentContent content = await storage.FindContentAsync(file, AttachmentMedia.SavedOf(file.Name), cancellationToken) ?? throw new RefusedException(Refusal.UnknownAttachment);
        if (content.Source is AttachmentSignedLink signed)
            return AttachmentLink.To(file, new AttachmentLinkTarget(signed.Address.AbsoluteUri, expiresAt));

        await ((AttachmentStream)content.Source).Content.DisposeAsync();
        string token = Protector.Protect(JsonSerializer.Serialize(new Sealed(file.Id, expiresAt)));
        return AttachmentLink.To(file, new AttachmentLinkTarget(hasana.Root + AttachmentRoutes.LinkPathOf(token), expiresAt));
    }

    public async Task<AttachmentContent?> OpenAsync(string token, CancellationToken cancellationToken)
    {
        if (Open(token) is not { } made || made.ExpiresAt <= clock.GetUtcNow())
            return null;

        Attachment? file = await db.Attachments.AsNoTracking().OnStandingTasks(db)
            .SingleOrDefaultAsync(attachment => attachment.Id == made.AttachmentId && attachment.StorageKey != null && attachment.Scan == ScanState.Ready, cancellationToken);
        return file is null ? null : await storage.FindContentAsync(file, AttachmentMedia.SavedOf(file.Name), cancellationToken);
    }

    /// <summary>What <paramref name="token" /> holds; null when Hasana did not make it.</summary>
    private Sealed? Open(string token)
    {
        try
        {
            return JsonSerializer.Deserialize<Sealed>(Protector.Unprotect(token));
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return null;
        }
    }

    /// <summary>What a token holds: the file it gives and when it stops.</summary>
    private sealed record Sealed(long AttachmentId, DateTimeOffset ExpiresAt);
}
