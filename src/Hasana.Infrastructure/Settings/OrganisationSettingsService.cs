using Hasana.Application.Refusals;
using Hasana.Application.Settings;
using Hasana.Application.Validation;
using Hasana.Domain.Extensions;
using Hasana.Domain.Forms;
using Hasana.Domain.Inbox;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.DailyChecks;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Settings;

internal sealed class OrganisationSettingsService(
    HasanaDbContext db,
    ICurrentPerson currentPerson,
    UploadCeiling ceiling,
    IDailyCheckDays dailyCheckDays,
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

        await db.ChangeHoldingSlackAsync(() => db.ChangeHoldingOrganisationAsync(async () =>
        {
            Organisation organisation = await db.Organisations.SingleAsync(cancellationToken);
            OrganisationSettingsEdit edit = form.ToEdit();
            if (edit.IsOvertakenBy(OrganisationSettingValues.Of(organisation, ceiling.Megabytes)))
                throw new RefusedException(Refusal.OrganisationSettingChangedMeanwhile);

            IReadOnlyList<OrganisationSettingChange> changes = organisation.Apply(edit, ceiling.Megabytes);
            if (organisation.IsAuthenticatorCodeRequired && changes.Any(change => change.Setting == OrganisationSetting.AuthenticatorCodeRequirement))
                await RequireOwnAuthenticatorCodeAsync(admin.Id, cancellationToken);

            changes.RecordAuthor(admin, clock.GetUtcNow());
            db.OrganisationSettingChanges.AddRange(changes);

            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
            if (changes.Any(change => change.Setting == OrganisationSetting.GoalYearStart))
                await db.Goals.Where(goal => goal.ClosingUpdateId == null).ExecuteUpdateAsync(set => set.SetProperty(goal => goal.RemindersSetAt, clock.GetUtcNow()), cancellationToken);

            if (changes.Any(change => change.Setting is OrganisationSetting.TimeZone or OrganisationSetting.WorkWeek or OrganisationSetting.SlackMessages))
                await dailyCheckDays.PassOverAsync(cancellationToken);
            if (!organisation.IsPushOn)
                await db.DropDeliveriesAsync(delivery => delivery.Channel == NoticeChannel.Push, cancellationToken);
            if (!organisation.IsSlackOn)
                await db.DropDeliveriesAsync(delivery => delivery.Channel == NoticeChannel.Slack, cancellationToken);
        }));
    }

    public async Task<int> CountFormsOpenToAnyoneAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await db.Forms.CountAsync(form => form.Audience == FormAudience.Anyone && form.Project.CompletedAt == null && !form.Project.IsArchived, cancellationToken);
    }

    public async Task<MissingAuthenticatorCodes> GetMissingAuthenticatorCodesAsync(CancellationToken cancellationToken)
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        SignInProvider? provider = await db.SignInProviders.AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        int heldBack = SignInProvider.IsPasswordSignInOn(provider)
            ? await db.People.Where(Person.IS_WITHOUT_AUTHENTICATOR_CODE).CountAsync(person => person.DeactivatedAt == null, cancellationToken)
            : 0;
        return MissingAuthenticatorCodes.From(admin, heldBack);
    }

    public async Task<IReadOnlyList<SettingChange>> GetChangesAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        return await db.OrganisationSettingChanges
            .OrderByDescending(change => change.ChangedAt)
            .ThenByDescending(change => change.Id)
            .Select(SettingChange.FROM_CHANGE)
            .ToListAsync(cancellationToken);
    }

    /// <summary>Holds the workspace admin with <paramref name="adminId" /> until the open transaction ends, and refuses when they have a password account without an authenticator code.</summary>
    private async Task RequireOwnAuthenticatorCodeAsync(long adminId, CancellationToken cancellationToken)
    {
        await db.HoldPersonSharedAsync(adminId, cancellationToken);
        if (await db.People.Where(Person.IS_WITHOUT_AUTHENTICATOR_CODE).AnyAsync(person => person.Id == adminId, cancellationToken))
            throw new RefusedException(Refusal.OwnAuthenticatorCodeMissing);
    }
}
