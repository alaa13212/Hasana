using Hasana.Application.Email;
using Hasana.Application.Invites;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Invites;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Email;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.SignIn;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Invites;

internal sealed class InviteService(
    HasanaDbContext db,
    IPasswordLinkCompletion completion,
    ICurrentSession session,
    IEmailSender sender,
    IEmailWriter writer,
    IEmailBranding branding,
    TimeProvider clock,
    ILogger<InviteService> logger) : IInviteService
{
    public async Task<IReadOnlyList<WaitingInvite>> ListAsync(CancellationToken cancellationToken)
    {
        await RequireWorkspaceAdminAsync(cancellationToken);
        DateTimeOffset now = clock.GetUtcNow();
        List<Invite> invites = await db.Invites.Include(invite => invite.Person)
            .OrderByDescending(invite => invite.SentAt).ThenByDescending(invite => invite.Id)
            .ToListAsync(cancellationToken);
        return invites.Select(invite => new WaitingInvite(invite.Id, invite.Person.Name, invite.Person.Email, invite.ExpiresAt, invite.IsExpiredAt(now)))
            .ToList();
    }

    public async Task<SentInvite> InviteAsync(InviteForm form, CancellationToken cancellationToken)
    {
        Person admin = await RequireWorkspaceAdminAsync(cancellationToken);
        await db.RequirePasswordSignInOnAsync(cancellationToken);
        RefusalRules.Enforce(form);
        Organisation organisation = await db.Organisations.SingleAsync(cancellationToken);
        string email = EmailAddress.Normalise(form.Email);
        Person? person = await db.People.SingleOrDefaultAsync(candidate => candidate.Email == email, cancellationToken);
        if (person is { HasPasswordAccount: true })
            throw new RefusedException(Refusal.AlreadyHasPasswordAccount);

        if (person is null)
        {
            person = new Person { Name = form.Name.Trim(), Email = email, Language = organisation.DefaultLanguage, CreatedAt = clock.GetUtcNow() };
            db.People.Add(person);
        }

        Invite invite = await db.Invites.SingleOrDefaultAsync(candidate => candidate.PersonId == person.Id, cancellationToken)
                        ?? db.Invites.Add(new Invite { Person = person }).Entity;
        invite.InvitedBy = admin;
        return await SendAsync(invite, organisation, cancellationToken);
    }

    public async Task<SentInvite> ResendAsync(long inviteId, CancellationToken cancellationToken)
    {
        Person admin = await RequireWorkspaceAdminAsync(cancellationToken);
        await db.RequirePasswordSignInOnAsync(cancellationToken);
        Invite invite = await db.Invites.Include(candidate => candidate.Person).SingleOrDefaultAsync(candidate => candidate.Id == inviteId, cancellationToken)
                        ?? throw new RefusedException(Refusal.UnknownInvite);
        invite.InvitedBy = admin;
        Organisation organisation = await db.Organisations.SingleAsync(cancellationToken);
        return await SendAsync(invite, organisation, cancellationToken);
    }

    public async Task<InviteDetails> OpenAsync(string token, CancellationToken cancellationToken)
    {
        Invite invite = await FindUsableAsync(token, cancellationToken);
        Organisation organisation = await db.Organisations.SingleAsync(cancellationToken);
        return new InviteDetails(organisation.Name, invite.Person.Name, invite.Person.Email);
    }

    public async Task AcceptAsync(AcceptInviteForm form, CancellationToken cancellationToken)
    {
        Invite invite = await FindUsableAsync(form.Token, cancellationToken);
        RefusalRules.Enforce(form);
        Person person = invite.Person;
        if (person.HasPasswordAccount)
            throw new RefusedException(Refusal.AlreadyHasPasswordAccount);

        person.Language = form.Language!;
        if (!await completion.TryCompleteAsync(invite, form.Password, cancellationToken))
            throw new RefusedException(Refusal.InvalidInviteLink);
    }

    private async Task<Person> RequireWorkspaceAdminAsync(CancellationToken cancellationToken)
    {
        Person? person = await db.People.SingleOrDefaultAsync(candidate => candidate.Id == session.PersonId, cancellationToken);
        return person is { IsWorkspaceAdmin: true } ? person : throw new RefusedException(Refusal.NotWorkspaceAdmin);
    }

    /// <summary>The invite behind <paramref name="token" />, with its person, while it can still be accepted.</summary>
    private async Task<Invite> FindUsableAsync(string token, CancellationToken cancellationToken)
    {
        string hash = SecretToken.HashOf(token);
        Invite invite = await db.Invites.Include(candidate => candidate.Person).SingleOrDefaultAsync(candidate => candidate.TokenHash == hash, cancellationToken)
                        ?? throw new RefusedException(Refusal.InvalidInviteLink);
        return invite.IsExpiredAt(clock.GetUtcNow()) ? throw new RefusedException(Refusal.InviteExpired) : invite;
    }

    /// <summary>
    ///     Gives <paramref name="invite" /> a fresh link good for <see cref="InviteLink.LIFETIME" />, saves it and emails the
    ///     link when the install sends email.
    /// </summary>
    private async Task<SentInvite> SendAsync(Invite invite, Organisation organisation, CancellationToken cancellationToken)
    {
        SecretToken token = SecretToken.Create();
        DateTimeOffset now = clock.GetUtcNow();
        invite.TokenHash = token.Hash;
        invite.SentAt = now;
        invite.ExpiresAt = now + InviteLink.LIFETIME;
        await db.SaveChangesAsync(cancellationToken);

        bool isEmailed = await TryEmailAsync(brand => new InviteEmail(invite.Person, brand, token.Value, organisation.DefaultLanguage), cancellationToken);
        return new SentInvite(invite.Id, token.Value, isEmailed);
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
