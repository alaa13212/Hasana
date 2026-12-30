using Hasana.Application.Agents;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Names;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Domain.Teams;
using Hasana.Infrastructure.Agents;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Hasana.Infrastructure.People;
using Hasana.Infrastructure.Teams;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Signs people in through the sign-in provider, joining each to the person with their verified email.</summary>
internal sealed class ProviderSignIns(
    HasanaDbContext db,
    IProviderConnections connections,
    IProviderClient client,
    IPendingProviderSignIn pending,
    ICurrentSession session,
    ICurrentPerson currentPerson,
    IGroupMemberships groupMemberships,
    IAgentApprovals approvals,
    IProviderPictures pictures,
    TimeProvider clock,
    ILogger<ProviderSignIns> logger) : IProviderSignIns
{
    public async Task<string> StartAsync(ProviderSignInStart start, AgentApproval? approval, CancellationToken cancellationToken)
    {
        OpenedProvider opened = await OpenForAskerAsync(() => connections.OpenForStartAsync(cancellationToken), cancellationToken);
        string callback = ProviderSignInStart.CallbackAddressFor(start.HasanaAddress) ?? throw new RefusedException(Refusal.ProviderSignInFailed);
        ProviderSignInTicket ticket = new()
        {
            Issuer = opened.Provider.Issuer,
            State = RandomTokens.Create(),
            Nonce = RandomTokens.Create(),
            CodeVerifier = RandomTokens.Create(),
            CallbackAddress = callback,
            StartedAt = clock.GetUtcNow(),
            ReturnPath = ReturnPath.Read(start.ReturnPath),
            Approval = approval,
        };
        pending.Keep(ticket);
        return ProviderClient.AuthorizeAddress(opened, ticket);
    }

    public async Task<FinishedProviderSignIn> FinishAsync(ProviderSignInFinish finish, CancellationToken cancellationToken)
    {
        ProviderSignInTicket ticket = TakeTicket(finish);
        OpenedProvider opened = await OpenAsync(ticket, cancellationToken);
        DateTimeOffset askedAt = clock.GetUtcNow();
        ProviderIdentity identity = await client.RedeemAsync(opened, new ProviderAnswer(ticket, finish.Code!), cancellationToken);
        if (!identity.HasVerifiedEmail)
            throw new RefusedException(Refusal.ProviderEmailNotVerified);

        await db.People.Where(person => person.ProviderSubject == identity.Subject).NoteProviderEmailAsync(identity.Email, cancellationToken);
        if (!opened.Provider.AllowsEmail(identity.Email))
            throw new RefusedException(Refusal.ProviderEmailNotAllowed);

        TeamSource source = await db.ReadTeamSourceAsync(cancellationToken);
        if (source == TeamSource.ProviderGroups && identity.Groups is null)
        {
            logger.LogWarning("Provider sign-in refused, the ID token has no groups claim while the Team source is the provider's groups");
            throw new RefusedException(Refusal.ProviderGroupsMissing);
        }

        Person person = await JoinAsync(identity, identity.Email, cancellationToken);
        if (person.IsDeactivated)
            throw new RefusedException(Refusal.PersonDeactivated);

        if (identity.Groups is { } groups && source == TeamSource.ProviderGroups)
            await groupMemberships.FollowAsync(person, groups, cancellationToken);
        else if (identity.Groups is { } seen)
            await groupMemberships.RecordSeenAsync(seen, cancellationToken);

        ProviderRefreshToken? refreshToken = identity.RefreshToken is { } given ? new ProviderRefreshToken(opened.Provider.Issuer, given) : null;
        SessionSignIn signIn = new(SignInMethod.Provider, person.SessionVersion, refreshToken, source == TeamSource.ProviderGroups ? identity.GroupsReadAt(askedAt) : null);
        if (ticket.Approval is { } asked && (asked.PersonId != person.Id || session.PersonId != person.Id))
            throw new RefusedException(Refusal.AgentSignInMismatch);

        await db.People.Where(candidate => candidate.Id == person.Id && candidate.ProviderSubject == identity.Subject)
            .NoteRefreshTokenAsync(identity.RefreshToken is not null, cancellationToken);
        await groupMemberships.RecordLastAsync(person, identity.Groups, cancellationToken);
        ProviderSignedIn signedIn = new(person.Id, opened, identity);
        if (ticket.Approval is not { } approval)
        {
            await session.StartAsync(SignedInPerson.From(person), signIn);
            await pictures.FollowAsync(signedIn);
            return FinishedProviderSignIn.WithSession(ticket);
        }

        FinishedProviderSignIn finished = FinishedProviderSignIn.ForAgent(await approvals.IssueAsync(approval, signIn, cancellationToken));
        await pictures.FollowAsync(signedIn);
        return finished;
    }

    /// <summary>The ticket this browser kept, when <paramref name="finish" /> answers it in time with a code.</summary>
    private ProviderSignInTicket TakeTicket(ProviderSignInFinish finish)
    {
        ProviderSignInTicket? ticket = pending.Take();
        if (ticket is not null && finish.Error is null && !string.IsNullOrEmpty(finish.Code) && finish.State == ticket.State &&
            clock.GetUtcNow() - ticket.StartedAt <= ProviderSignInTicket.LIFETIME)
            return ticket;

        logger.LogWarning("Provider sign-in came back unusable: HasTicket={HasTicket} ProviderError={ProviderError}", ticket is not null, finish.Error.AsLogText());
        throw new RefusedException(Refusal.ProviderSignInFailed);
    }

    /// <summary>
    ///     Opens the connected provider; refuses with <see cref="Refusal.ProviderSignInFailed" />, asking nobody, when
    ///     <paramref name="ticket" /> began with another issuer, and with <see cref="Refusal.NoSignInProvider" /> when none is connected.
    /// </summary>
    private async Task<OpenedProvider> OpenAsync(ProviderSignInTicket ticket, CancellationToken cancellationToken)
    {
        SignInProvider connected = await connections.FindAsync(cancellationToken) ?? throw new RefusedException(Refusal.NoSignInProvider);
        if (ticket.Issuer == connected.Issuer)
            return await OpenForAskerAsync(() => connections.OpenAsync(connected, cancellationToken), cancellationToken);

        logger.LogWarning("Provider sign-in refused, it began with another provider than the connected one: Issuer={Issuer} ConnectedIssuer={ConnectedIssuer}", ticket.Issuer, connected.Issuer);
        throw new RefusedException(Refusal.ProviderSignInFailed);
    }

    /// <summary>What <paramref name="open" /> opens; a provider that cannot be read refuses anyone but a signed-in workspace admin with <see cref="Refusal.ProviderNotAnswering" />.</summary>
    private async Task<OpenedProvider> OpenForAskerAsync(Func<Task<OpenedProvider>> open, CancellationToken cancellationToken)
    {
        try
        {
            return await open();
        }
        catch (RefusedException refused) when (refused.Reason == Refusal.ProviderUnreachable)
        {
            if (await currentPerson.IsWorkspaceAdminAsync(cancellationToken))
                throw;

            throw new RefusedException(Refusal.ProviderNotAnswering);
        }
    }

    /// <summary>
    ///     The person linked to <paramref name="identity" />'s subject, whose email becomes its verified <paramref name="email" />, or else
    ///     the person with that email, now linked, or else a new person.
    /// </summary>
    private async Task<Person> JoinAsync(ProviderIdentity identity, string email, CancellationToken cancellationToken)
    {
        string normalised = EmailAddress.Normalise(email);
        Person? joined = null;
        await db.ChangeTogetherAsync(async () =>
        {
            await db.HoldProviderAccountAsync(identity.Subject, normalised, cancellationToken);
            Person? linked = await db.People.SingleOrDefaultAsync(person => person.ProviderSubject == identity.Subject, cancellationToken);
            if (linked is null)
                joined = await LinkAsync(identity, normalised, cancellationToken);
            else
                await FollowEmailAsync(joined = linked, normalised, cancellationToken);
        });
        return joined!;
    }

    /// <summary>The person with <paramref name="email" />, whose invite is removed, or a new one, now linked to <paramref name="identity" />'s subject; refuses when they are linked to another.</summary>
    private async Task<Person> LinkAsync(ProviderIdentity identity, string email, CancellationToken cancellationToken)
    {
        Person? person = await db.People.SingleOrDefaultAsync(candidate => candidate.Email == email, cancellationToken);
        if (person?.ProviderSubject is not null)
            throw new RefusedException(Refusal.EmailLinkedToAnotherProviderAccount);

        if (person is null)
        {
            string name = identity.Name.AsPlainName(DisplayName.MAX_LENGTH);
            person = new Person { Name = name.Length == 0 ? email.CutTo(DisplayName.MAX_LENGTH) : name, Email = email, CreatedAt = clock.GetUtcNow() };
            db.People.Add(person);
        }
        else
            await db.Invites.Where(invite => invite.PersonId == person.Id).ExecuteDeleteAsync(cancellationToken);

        person.ProviderSubject = identity.Subject;
        person.ProviderEmail = email;
        await db.SaveChangesAsync(cancellationToken);
        return person;
    }

    /// <summary>
    ///     Makes <paramref name="email" /> the email of <paramref name="person" /> and removes the invite and password reset sent to the
    ///     one before; changes nothing for a deactivated person, or when another person has it, which it logs.
    /// </summary>
    private async Task FollowEmailAsync(Person person, string email, CancellationToken cancellationToken)
    {
        if (person.Email == email || person.IsDeactivated)
            return;

        long? holderId = await db.People.Where(candidate => candidate.Email == email).Select(candidate => (long?)candidate.Id).SingleOrDefaultAsync(cancellationToken);
        if (holderId is not null)
        {
            logger.LogWarning("Provider sign-in left the email of PersonId={PersonId} as it was, HolderId={HolderId} already has the one the provider gave", person.Id, holderId);
            return;
        }

        person.Email = email;
        await db.Invites.Where(invite => invite.PersonId == person.Id).ExecuteDeleteAsync(cancellationToken);
        await db.PasswordResets.Where(reset => reset.PersonId == person.Id).ExecuteDeleteAsync(cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}
