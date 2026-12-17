using Hasana.Application.Attachments;
using Hasana.Application.Branding;
using Hasana.Application.Jobs;
using Hasana.Application.Refusals;
using Hasana.Application.Validation;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Infrastructure.Branding;

internal sealed class OrganisationBrandingService(HasanaDbContext db, ICurrentPerson currentPerson, IAttachmentStorage storage, IJobQueue jobs, TimeProvider clock)
    : IOrganisationBrandingService, IBrandLogoContentService
{
    /// <summary>How long the files of an upload wait for their logo to be saved.</summary>
    private static readonly TimeSpan UPLOAD_LIFETIME = TimeSpan.FromHours(1);

    public async Task<OrganisationBranding> GetAsync(CancellationToken cancellationToken)
    {
        Organisation? organisation = await db.Organisations.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        return organisation is null ? new OrganisationBranding() : OrganisationBranding.From(organisation);
    }

    public async Task ChangeAsync(BrandingForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        string? colour = BrandColour.Parse(form.Colour)?.Hex;
        string? darkColour = BrandColour.Parse(form.DarkColour)?.Hex;
        if (colour is null != darkColour is null)
            throw new RefusedException(Refusal.IncompleteBrandColours);

        LogoUpload? upload = form.ShouldRemoveLogo ? null : form.Logo;
        LogoUpload? darkUpload = form.ShouldRemoveLogo || form.ShouldRemoveDarkLogo ? null : form.DarkLogo;
        RequirePictures(upload, darkUpload);
        BrandLogo? logo = upload is null ? null : await KeepAsync(upload, isMain: true, cancellationToken);
        BrandLogo? darkLogo = darkUpload is null ? null : await KeepAsync(darkUpload, isMain: false, cancellationToken);

        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        Organisation organisation = await db.Organisations.FromSql($"SELECT * FROM organisations FOR UPDATE").SingleAsync(cancellationToken);
        db.BrandLogos.AddRange(new[] { logo, darkLogo }.OfType<BrandLogo>());
        await db.SaveChangesAsync(cancellationToken);
        long? logoId = form.ShouldRemoveLogo ? null : logo?.Id ?? organisation.LogoId;
        long? darkLogoId = form.ShouldRemoveLogo || form.ShouldRemoveDarkLogo ? null : darkLogo?.Id ?? organisation.DarkLogoId;
        if (logoId is null && darkLogoId is not null)
            throw new RefusedException(Refusal.DarkLogoWithoutLogo);

        DateTimeOffset now = clock.GetUtcNow();
        BrandingValues values = new() { Name = form.Name, Colour = colour, DarkColour = darkColour, LogoId = logoId, DarkLogoId = darkLogoId };
        foreach (OrganisationSettingChange change in organisation.ApplyBranding(values))
        {
            change.ChangedById = admin.Id;
            change.ChangedByName = admin.Name;
            change.ChangedAt = now;
            db.OrganisationSettingChanges.Add(change);
        }

        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<LogoContent?> OpenAsync(long id, LogoImage image, CancellationToken cancellationToken)
    {
        BrandLogo? logo = await db.BrandLogos.AsNoTracking().SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        if (logo is null)
            return null;

        bool isPublic = await db.Organisations.AnyAsync(organisation => organisation.LogoId == id || organisation.DarkLogoId == id, cancellationToken);
        if (!isPublic && !await currentPerson.IsWorkspaceAdminAsync(cancellationToken))
            return null;

        string? key = image switch
        {
            LogoImage.Original => logo.Key,
            LogoImage.Favicon => logo.FaviconKey,
            LogoImage.HomeIcon => logo.HomeIconKey,
            _ => null,
        };
        if (key is null || await storage.OpenAsync(key, cancellationToken) is not { } content)
            return null;

        return new LogoContent(content, image == LogoImage.Original ? logo.ContentType : LogoFiles.PNG, isPublic);
    }

    /// <summary>Refuses either upload's files before any of them is stored.</summary>
    private static void RequirePictures(LogoUpload? upload, LogoUpload? darkUpload)
    {
        if (upload is not null)
        {
            LogoFiles.ContentTypeOf(upload.Content);
            LogoFiles.RequirePng(upload.EmailPng);
            LogoFiles.RequirePng(upload.Favicon);
            LogoFiles.RequirePng(upload.HomeIcon);
        }

        if (darkUpload is not null)
            LogoFiles.ContentTypeOf(darkUpload.Content);
    }

    /// <summary>Stores the files of <paramref name="upload" />: their logo, not yet added.</summary>
    private async Task<BrandLogo> KeepAsync(LogoUpload upload, bool isMain, CancellationToken cancellationToken)
    {
        BrandLogo logo = new() { ContentType = LogoFiles.ContentTypeOf(upload.Content) };
        if (isMain)
        {
            logo.EmailKey = await StoreAsync(upload.EmailPng, cancellationToken);
            logo.FaviconKey = await StoreAsync(upload.Favicon, cancellationToken);
            logo.HomeIconKey = await StoreAsync(upload.HomeIcon, cancellationToken);
        }

        logo.Key = await StoreAsync(upload.Content, cancellationToken);
        return logo;
    }

    private async Task<string> StoreAsync(byte[] content, CancellationToken cancellationToken)
    {
        string key = StorageKeyExtensions.NewStorageKey();
        await jobs.EnqueueAtAsync(new ReleaseLogoFile(key), clock.GetUtcNow() + UPLOAD_LIFETIME, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        await storage.SaveAsync(key, new MemoryStream(content, false), cancellationToken);
        return key;
    }
}
