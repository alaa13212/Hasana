using Hasana.Application.Email;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.People;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.SignIn;

internal sealed class SignInService(HasanaDbContext db, IPasswordHasher<Person> hasher, ICurrentSession session, IEmailSender sender)
    : ISignInService
{
    /// <summary>The hash a password is checked against when no password account has the email.</summary>
    private static readonly string NOBODY_HASH = new PasswordHasher<Person>().HashPassword(new Person(), nameof(NOBODY_HASH));

    public async Task<SignInState> GetStateAsync(CancellationToken cancellationToken)
    {
        bool isSetUp = await db.IsSetUpAsync(cancellationToken);
        if (session.PersonId is not { } id)
            return new SignInState(isSetUp, null, sender.CanSend);

        Person? person = await db.People.SingleOrDefaultAsync(candidate => candidate.Id == id, cancellationToken);
        return new SignInState(isSetUp, person is null ? null : SignedInPerson.From(person), sender.CanSend);
    }

    public async Task SignInAsync(PasswordSignIn signIn, CancellationToken cancellationToken)
    {
        string email = EmailAddress.Normalise(signIn.Email);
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

        await session.StartAsync(SignedInPerson.From(person));
    }

    public Task SignOutAsync(CancellationToken cancellationToken) => session.EndAsync();
}
