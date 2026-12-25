using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.Organisations;
using Hasana.Domain.People;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.SignIn;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Hasana.Infrastructure.Setup;

internal sealed class SetupService(
    HasanaDbContext db,
    IPasswordHasher<Person> hasher,
    ICurrentSession session,
    IProviderConnections connections,
    TimeProvider clock) : ISetupService
{
    public async Task<SetupOutcome> SetUpAsync(SetupForm form, CancellationToken cancellationToken)
    {
        RefusalRules.Enforce(form);
        if (form.ShouldAdminUseProvider && !form.ShouldConnectProvider)
            throw new RefusedException(Refusal.NoSignInProvider);
        if (await db.IsSetUpAsync(cancellationToken))
            throw new RefusedException(Refusal.AlreadySetUp);

        SignInProvider? provider = form.ToProviderForm() is { } providerForm ? await connections.ConnectAsync(providerForm, cancellationToken) : null;
        if (provider is not null && form.ShouldAdminUseProvider && !provider.AllowsEmail(form.AdminEmail))
            throw new RefusedException(Refusal.ProviderEmailNotAllowed);

        DateTimeOffset now = clock.GetUtcNow();
        db.Organisations.Add(new Organisation
        {
            Name = form.OrganisationName.Trim(),
            TimeZone = form.TimeZone,
            WorkWeek = form.WorkWeek.Distinct().Order().ToArray(),
            DefaultLanguage = form.DefaultLanguage!,
            SetUpAt = now,
        });
        Person admin = new()
        {
            Name = form.AdminName.Trim(),
            Email = EmailAddress.Normalise(form.AdminEmail),
            IsWorkspaceAdmin = true,
            Language = form.AdminLanguage!,
            CreatedAt = now,
        };
        if (!form.ShouldAdminUseProvider)
            admin.PasswordHash = hasher.HashPassword(admin, form.Password);
        db.People.Add(admin);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            throw new RefusedException(Refusal.AlreadySetUp);
        }

        if (!form.ShouldAdminUseProvider)
            await session.StartAsync(SignedInPerson.From(admin), new SessionSignIn(SignInMethod.Password, admin.SessionVersion));

        return new SetupOutcome(provider is { HasListedRefreshTokens: false });
    }
}
