using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Infrastructure.Database;
using Hasana.Infrastructure.People;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.SignIn;

internal sealed class SignInService(HasanaDbContext db, IPasswordHasher<Person> hasher, ICurrentSession session) : ISignInService
{
    /// <summary>A hash checked when no password account has the email, so a wrong email takes as long as a wrong password.</summary>
    private static readonly string NOBODY_HASH = new PasswordHasher<Person>().HashPassword(new Person(), nameof(NOBODY_HASH));

    public async Task<SignInState> GetStateAsync(CancellationToken cancellationToken)
    {
        bool isSetUp = await db.Organisations.AnyAsync(cancellationToken);
        if (session.PersonId is not { } id)
            return new SignInState(isSetUp, null);

        Person? person = await db.People.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        return new SignInState(isSetUp, person?.ToSignedInPerson());
    }

    public async Task SignInAsync(PasswordSignIn signIn, CancellationToken cancellationToken)
    {
        string email = Person.NormaliseEmail(signIn.Email);
        Person? person = await db.People.SingleOrDefaultAsync(
            candidate => candidate.Email == email && candidate.PasswordHash != null, cancellationToken);
        PasswordVerificationResult result = hasher.VerifyHashedPassword(person ?? new Person(), person?.PasswordHash ?? NOBODY_HASH, signIn.Password);
        if (person is null || result == PasswordVerificationResult.Failed)
            throw new RefusedException(Refusal.WrongEmailOrPassword);

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            person.PasswordHash = hasher.HashPassword(person, signIn.Password);
            await db.SaveChangesAsync(cancellationToken);
        }

        await session.StartAsync(person.ToSignedInPerson());
    }

    public Task SignOutAsync(CancellationToken cancellationToken) => session.EndAsync();
}
