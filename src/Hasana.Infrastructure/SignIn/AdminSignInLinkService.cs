using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Extensions;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Extensions;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.SignIn;

/// <summary>Issues one-time admin sign-in links and signs workspace admins in with them.</summary>
internal sealed class AdminSignInLinkService(HasanaDbContext db, ICurrentSession session, TimeProvider clock) : IAdminSignInLinkService
{
    /// <summary>How long an unused link works.</summary>
    private static readonly TimeSpan LIFETIME = TimeSpan.FromHours(1);

    public async Task<IssuedAdminSignInLink> IssueAsync(string? email, CancellationToken cancellationToken)
    {
        IQueryable<Person> admins = db.People.Where(Person.IS_ACTIVE_WORKSPACE_ADMIN);
        if (email is not null)
        {
            string normalised = EmailAddress.Normalise(email);
            admins = admins.Where(person => person.Email == normalised);
        }

        string token = RandomTokens.Create();
        AdminSignInLink link = null!;
        await db.ChangeTogetherAsync(async () =>
        {
            await db.HoldWorkspaceAdminsAsync(cancellationToken);
            Person admin = await admins.OrderBy(person => person.Id).FirstOrDefaultAsync(cancellationToken)
                           ?? throw new InvalidOperationException(email is null ? "The install has no active workspace admin." : $"No active workspace admin has the email {email}.");
            link = new AdminSignInLink { Person = admin, TokenHash = TokenHashes.Of(token), ExpiresAt = clock.GetUtcNow() + LIFETIME };
            db.AdminSignInLinks.Add(link);
            await db.SaveChangesAsync(cancellationToken);
        });
        return new IssuedAdminSignInLink($"/{OpenedAdminSignInLink.PATH}{token}", link.Person.Name, link.Person.Email, link.ExpiresAt);
    }

    /// <summary>
    ///     Uses the link with <paramref name="token" /> and starts a session for its workspace admin; refuses with
    ///     <see cref="Refusal.InvalidAdminSignInLink" /> when it is unknown, used, expired or its person is no longer an active admin.
    /// </summary>
    public async Task SignInAsync(string token, CancellationToken cancellationToken)
    {
        string hash = TokenHashes.Of(token);
        DateTimeOffset now = clock.GetUtcNow();
        int used = await db.AdminSignInLinks
            .Where(link => link.TokenHash == hash && link.UsedAt == null && link.ExpiresAt > now && link.Person.IsWorkspaceAdmin && link.Person.DeactivatedAt == null)
            .ExecuteUpdateAsync(setters => setters.SetProperty(link => link.UsedAt, now), cancellationToken);
        if (used == 0)
            throw new RefusedException(Refusal.InvalidAdminSignInLink);

        Person admin = await db.AdminSignInLinks.Where(link => link.TokenHash == hash).Select(link => link.Person).SingleAsync(cancellationToken);
        await session.StartAsync(SignedInPerson.From(admin), new SessionSignIn(SignInMethod.AdminSignInLink, admin.SessionVersion));
    }
}
