using Hasana.Application.Email;
using Hasana.Application.Invites;
using Hasana.Application.People;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Invites;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Email;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.SignIn;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Invites;

internal sealed class InviteService(
    HasanaDbContext db,
    IPasswordLinkCompletion completion,
    ICurrentPerson currentPerson,
    ICurrentSession session,
    IEmailSender sender,
    IEmailWriter writer,
    IEmailBranding branding,
    TimeProvider clock,
    ILogger<InviteService> logger) : IInviteService
{
    public async Task<IReadOnlyList<WaitingInvite>> ListAsync(CancellationToken cancellationToken)
    {
        await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        List<Invite> invites = await db.Invites.Include(invite => invite.Person).Include(invite => invite.InvitedBy)
            .OrderByDescending(invite => invite.SentAt).ThenByDescending(invite => invite.Id)
            .ToListAsync(cancellationToken);
        return invites.Select(invite => WaitingInvite.From(invite, now)).ToList();
    }

    public Task<SentInvite> InviteAsync(InviteForm form, CancellationToken cancellationToken) => SendAsync(async admin =>
    {
        RefusalRules.Enforce(form);
        string email = EmailAddress.Normalise(form.Email);
        await db.HoldEmailForAsync(admin.Id, email, cancellationToken);
        Person? person = await db.People.SingleOrDefaultAsync(candidate => candidate.Email == email, cancellationToken);
        RequireActive(person);
        if (person is { HasPasswordAccount: true })
            throw new RefusedException(Refusal.AlreadyHasPasswordAccount);

        RequireConfirmed(form, person);

        if (person is null)
        {
            Organisation organisation = await db.Organisations.SingleAsync(cancellationToken);
            person = new Person { Name = form.Name.Trim(), Email = email, Language = organisation.DefaultLanguage, CreatedAt = clock.GetUtcNow() };
            db.People.Add(person);
        }
        else if (!person.HasJoined)
            person.Name = form.Name.Trim();

        Invite invite = await db.Invites.SingleOrDefaultAsync(candidate => candidate.PersonId == person.Id, cancellationToken)
                        ?? db.Invites.Add(new Invite { Person = person }).Entity;
        invite.InvitedBy = admin;
        return invite;
    }, cancellationToken);

    public Task<SentInvite> ResendAsync(long inviteId, CancellationToken cancellationToken) => SendAsync(async admin =>
    {
        Invite invite = await db.Invites.Include(candidate => candidate.Person).SingleOrDefaultAsync(candidate => candidate.Id == inviteId, cancellationToken)
                        ?? throw new RefusedException(Refusal.UnknownInvite);
        RequireActive(invite.Person);
        invite.InvitedBy = admin;
        return invite;
    }, cancellationToken);

    public Task CancelAsync(long inviteId, CancellationToken cancellationToken) => db.ChangeTogetherAsync(async () =>
    {
        Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
        long personId = await db.Invites.Where(candidate => candidate.Id == inviteId).Select(candidate => (long?)candidate.PersonId).SingleOrDefaultAsync(cancellationToken)
                        ?? throw new RefusedException(Refusal.UnknownInvite);
        await db.HoldPersonAloneForAsync(admin.Id, personId, cancellationToken);
        Invite invite = await db.Invites.Include(candidate => candidate.Person).SingleOrDefaultAsync(candidate => candidate.Id == inviteId, cancellationToken)
                        ?? throw new RefusedException(Refusal.UnknownInvite);
        db.Invites.Remove(invite);
        if (!invite.Person.HasJoined && !await db.IsReferredToAsync(personId, cancellationToken))
            db.People.Remove(invite.Person);

        await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
    });

    public async Task<InviteDetails> OpenAsync(string token, CancellationToken cancellationToken)
    {
        Invite invite = await FindUsableAsync(token, cancellationToken);
        Organisation organisation = await db.Organisations.SingleAsync(cancellationToken);
        return InviteDetails.From(invite, new InviteOpening(organisation.Name, session.PersonId));
    }

    public async Task<SavedPassword> AcceptAsync(AcceptInviteForm form, CancellationToken cancellationToken)
    {
        Invite invite = await FindUsableAsync(form.Token, cancellationToken);
        RefusalRules.Enforce(form);
        Person person = invite.Person;
        if (person.HasPasswordAccount)
            throw new RefusedException(Refusal.AlreadyHasPasswordAccount);

        person.Language = form.Language!;
        return await completion.TryCompleteAsync(invite, form.Password, cancellationToken)
               ?? throw new RefusedException(Refusal.InvalidInviteLink);
    }

    /// <summary>The invite behind <paramref name="token" />, with its person, while it can still be accepted.</summary>
    private async Task<Invite> FindUsableAsync(string token, CancellationToken cancellationToken)
    {
        string hash = SecretToken.HashOf(token);
        Invite? invite = await db.Invites.Include(candidate => candidate.Person).Include(candidate => candidate.InvitedBy)
            .SingleOrDefaultAsync(candidate => candidate.TokenHash == hash, cancellationToken);
        if (invite is not { IsSenderAdmin: true })
            throw new RefusedException(Refusal.InvalidInviteLink);

        return invite.IsExpiredAt(clock.GetUtcNow()) ? throw new RefusedException(Refusal.InviteExpired) : invite;
    }

    /// <summary>Refuses to invite <paramref name="person" />, if there is one, when they are deactivated.</summary>
    private static void RequireActive(Person? person)
    {
        if (person is { IsDeactivated: true })
            throw new RefusedException(Refusal.InvitedPersonDeactivated);
    }

    /// <summary>
    ///     Refuses to invite <paramref name="person" />, who has the email of <paramref name="form" />, when the workspace admin confirmed the invite for
    ///     somebody else, or when they are linked to an account at the sign-in provider and the admin confirmed it for nobody.
    /// </summary>
    private static void RequireConfirmed(InviteForm form, Person? person)
    {
        if (form.ConfirmedPersonId is { } confirmed && confirmed != person?.Id)
            throw new RefusedException(Refusal.InvitedPersonChanged);

        if (form.ConfirmedPersonId is null && person is { ProviderSubject: not null })
            throw new UnconfirmedInviteException(PersonSummary.From(person));
    }

    /// <summary>
    ///     Gives the invite <paramref name="prepare" /> makes ready for the workspace admin asking a fresh link good for
    ///     <see cref="InviteLink.LIFETIME" />, saves it and emails the link when the install sends email.
    /// </summary>
    private async Task<SentInvite> SendAsync(Func<Person, Task<Invite>> prepare, CancellationToken cancellationToken)
    {
        SecretToken token = SecretToken.Create();
        Invite invite = null!;
        await db.ChangeTogetherAsync(async () =>
        {
            Person admin = await currentPerson.GetWorkspaceAdminAsync(cancellationToken);
            await db.RequirePasswordSignInOnAsync(cancellationToken);
            invite = await prepare(admin);
            DateTimeOffset now = clock.GetUtcNow();
            invite.TokenHash = token.Hash;
            invite.SentAt = now;
            invite.ExpiresAt = now + InviteLink.LIFETIME;
            await currentPerson.SaveAsWorkspaceAdminAsync(cancellationToken);
        });

        Organisation organisation = await db.Organisations.SingleAsync(cancellationToken);
        bool isEmailed = await TryEmailAsync(brand => new InviteEmail(invite.Person, brand, token.Value, organisation.DefaultLanguage), cancellationToken);
        return SentInvite.From(invite, new SentInviteLink(token.Value, isEmailed));
    }

    /// <summary>Emails the invite <paramref name="compose" /> makes with the branding, when the install sends email; whether it went.</summary>
    private async Task<bool> TryEmailAsync(Func<EmailBrand, InviteEmail> compose, CancellationToken cancellationToken)
    {
        if (!sender.CanSend)
            return false;

        InviteEmail email = compose(await branding.ReadAsync(cancellationToken));
        try
        {
            await sender.SendAsync(writer.Invite(email), cancellationToken);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Invite email to PersonId={PersonId} failed; the workspace admin can copy the link instead", email.To.Id);
            return false;
        }
    }
}
