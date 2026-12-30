using Hasana.Application.Email;
using Hasana.Application.PasswordResets;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Organisations;
using Hasana.Domain.PasswordResets;
using Hasana.Domain.People;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.SignIn;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.PasswordResets;

internal sealed class PasswordResetService(HasanaDbContext db, IPasswordLinkCompletion completion, IEmailSender sender, IPasswordResetQueue requests, ICurrentPerson currentPerson, IChangeList changes, TimeProvider clock) : IPasswordResetService
{
    public async Task RequestAsync(PasswordResetRequest request, CancellationToken cancellationToken)
    {
        await db.RequirePasswordSignInOnAsync(cancellationToken);
        if (!sender.CanSend)
            throw new RefusedException(Refusal.EmailNotSetUp);

        RefusalRules.Enforce(request);
        DateTimeOffset now = clock.GetUtcNow();
        await requests.EnqueueAsync(new SendPasswordReset(EmailAddress.Normalise(request.Email), now), now, cancellationToken);
    }

    public async Task<CopiedPasswordResetLink> CopyLinkAsync(long personId, CancellationToken cancellationToken)
    {
        SecretToken token = SecretToken.Create();
        await db.ChangeTogetherAsync(async () =>
        {
            Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
            await db.RequirePasswordSignInOnAsync(cancellationToken);
            await db.HoldPeopleForAsync(admin.Id, [personId], cancellationToken);
            Person person = await db.People.SingleOrDefaultAsync(candidate => candidate.Id == personId, cancellationToken) ?? throw new RefusedException(Refusal.UnknownPerson);
            await RequireResettableAsync(person, cancellationToken);
            DateTimeOffset now = clock.GetUtcNow();
            RecordedPersonState before = await HasCopiedLinkAsync(personId, now, cancellationToken) ? RecordedPersonState.ResetLinkCopied : RecordedPersonState.NoResetLink;
            PasswordReset reset = await db.PasswordResets.SingleOrDefaultAsync(candidate => candidate.PersonId == personId, cancellationToken)
                                  ?? db.PasswordResets.Add(new PasswordReset { PersonId = personId }).Entity;
            reset.TokenHash = token.Hash;
            reset.EmailedAt = null;
            reset.IsHandedOver = false;
            reset.CopiedById = admin.Id;
            reset.ExpiresAt = now + PasswordResetLink.LIFETIME;
            changes.Add(admin, OrganisationSettingChange.OfPerson(OrganisationSetting.PasswordResetLink,
                new RecordedPersonChange(person.Name, before, RecordedPersonState.ResetLinkCopied)));
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });
        return new CopiedPasswordResetLink(token.Value);
    }

    public async Task<PasswordResetDetails> OpenAsync(string token, CancellationToken cancellationToken)
    {
        PasswordReset reset = await FindLiveAsync(token, cancellationToken);
        if (reset.Person.IsDeactivated)
            throw new RefusedException(Refusal.PersonDeactivated);

        IQueryable<PasswordReset> opened = db.PasswordResets.Where(candidate => candidate.Id == reset.Id);
        bool isUsable = reset.CopiedById is null
            ? !await opened.Select(candidate => candidate.Person).AnyAsync(Person.HAS_OUTDATED_EMAIL, cancellationToken)
            : await opened.Select(candidate => candidate.CopiedBy!).AnyAsync(Person.IS_ACTIVE_WORKSPACE_ADMIN, cancellationToken);
        return isUsable ? PasswordResetDetails.From(reset) : throw new RefusedException(Refusal.InvalidPasswordResetLink);
    }

    public async Task<SavedPassword> ResetAsync(PasswordResetForm form, CancellationToken cancellationToken)
    {
        PasswordReset reset = await FindLiveAsync(form.Token, cancellationToken);
        RefusalRules.Enforce(form);
        return await completion.TryCompleteAsync(reset, form.Password, cancellationToken)
               ?? throw new RefusedException(Refusal.InvalidPasswordResetLink);
    }

    /// <summary>The reset with <paramref name="token" />, with its person, while it is neither used nor expired.</summary>
    private async Task<PasswordReset> FindLiveAsync(string token, CancellationToken cancellationToken)
    {
        string hash = SecretToken.HashOf(token);
        PasswordReset? reset = await db.PasswordResets.Include(candidate => candidate.Person)
            .SingleOrDefaultAsync(candidate => candidate.TokenHash == hash, cancellationToken);
        return reset is null || reset.IsExpiredAt(clock.GetUtcNow()) ? throw new RefusedException(Refusal.InvalidPasswordResetLink) : reset;
    }

    /// <summary>Whether a link copied for the person with <paramref name="personId" /> still works at <paramref name="now" />.</summary>
    private Task<bool> HasCopiedLinkAsync(long personId, DateTimeOffset now, CancellationToken cancellationToken) => db.PasswordResets
        .Where(reset => reset.PersonId == personId && reset.CopiedById != null && reset.ExpiresAt > now)
        .Select(reset => reset.CopiedBy!)
        .Where(Person.IS_ACTIVE_WORKSPACE_ADMIN)
        .AnyAsync(cancellationToken);

    /// <summary>Refuses a reset link for <paramref name="person" /> when they are deactivated, have no password account or could not sign in with a password.</summary>
    private async Task RequireResettableAsync(Person person, CancellationToken cancellationToken)
    {
        if (person.IsDeactivated)
            throw new RefusedException(Refusal.PersonDeactivated);
        if (!person.HasPasswordAccount)
            throw new RefusedException(Refusal.NoPasswordAccount);
        if (!person.IsWorkspaceAdmin && await db.ReadTeamSourceAsync(cancellationToken) == TeamSource.ProviderGroups)
            throw new RefusedException(Refusal.ProviderSignInNeeded);
    }
}
