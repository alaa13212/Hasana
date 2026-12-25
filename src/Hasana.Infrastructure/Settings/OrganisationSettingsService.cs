using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Inbox;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Hasana.Infrastructure.Settings;

internal sealed class OrganisationSettingsService(
    HasanaDbContext db,
    ICurrentPerson currentPerson,
    UploadCeiling ceiling,
    TimeProvider clock) : IOrganisationSettingsService
{
    public async Task<OrganisationSettings> GetAsync(CancellationToken cancellationToken)
    {
        Organisation organisation = await db.Organisations.AsNoTracking().SingleAsync(cancellationToken);
        return OrganisationSettings.From(organisation, ceiling.Megabytes);
    }

    public async Task ChangeAsync(OrganisationSettingsForm form, CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        RefusalRules.Enforce(form);
        if (form.AttachmentSizeLimitMegabytes > ceiling.Megabytes)
            throw new RefusedException(Refusal.InvalidAttachmentSizeLimit);

        await using IDbContextTransaction transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        Organisation organisation = await db.Organisations.FromSql($"SELECT * FROM organisations FOR UPDATE").SingleAsync(cancellationToken);
        IReadOnlyList<OrganisationSettingChange> changes = organisation.Apply(form.ToValues(), ceiling.Megabytes);
        changes.RecordAuthor(admin, clock.GetUtcNow());
        db.OrganisationSettingChanges.AddRange(changes);

        await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        if (changes.Any(change => change.Setting == OrganisationSetting.GoalYearStart))
            await db.Goals.Where(goal => goal.ClosingUpdateId == null).ExecuteUpdateAsync(set => set.SetProperty(goal => goal.RemindersSetAt, clock.GetUtcNow()), cancellationToken);

        if (!organisation.IsPushOn)
            await db.DropDeliveriesAsync(delivery => delivery.Channel == NoticeChannel.Push, cancellationToken);
        if (!organisation.IsSlackOn)
            await db.DropDeliveriesAsync(delivery => delivery.Channel == NoticeChannel.Slack, cancellationToken);

        await transaction.CommitAsync(cancellationToken);
    }

    public async Task<int> CountFormsOpenToAnyoneAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await db.Forms.CountAsync(form => form.Audience == FormAudience.Anyone && form.Project.CompletedAt == null && !form.Project.IsArchived, cancellationToken);
    }

    public async Task<IReadOnlyList<SettingChange>> GetChangesAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await db.OrganisationSettingChanges
            .OrderByDescending(change => change.ChangedAt)
            .ThenByDescending(change => change.Id)
            .Select(change => new SettingChange
            {
                Setting = change.Setting,
                From = change.From,
                To = change.To,
                ChangedBy = change.ChangedByName,
                ChangedAt = change.ChangedAt,
            })
            .ToListAsync(cancellationToken);
    }
}
