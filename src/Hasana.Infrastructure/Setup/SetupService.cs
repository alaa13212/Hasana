using Hasana.Application.Refusals;
using Hasana.Application.Setup;
using Hasana.Application.SignIn;
using Hasana.Application.Validation;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.Organisations;
using Hasana.Infrastructure.People;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Hasana.Infrastructure.Setup;

internal sealed class SetupService(
    HasanaDbContext db,
    IPasswordHasher<Person> hasher,
    ICurrentSession session,
    TimeProvider clock) : ISetupService
{
    public async Task SetUpAsync(SetupForm form, CancellationToken cancellationToken)
    {
        IReadOnlyList<FieldRefusal> refusals = RefusalRules.Check(form);
        if (refusals.Count > 0)
            throw new RefusedException(refusals[0].Refusal);
        if (await db.IsSetUpAsync(cancellationToken))
            throw new RefusedException(Refusal.AlreadySetUp);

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
            CreatedAt = now,
        };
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

        await session.StartAsync(admin.ToSignedInPerson());
    }
}
