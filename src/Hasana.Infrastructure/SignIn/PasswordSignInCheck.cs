using Hasana.Application.Refusals;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.SignIn;

internal sealed class PasswordSignInCheck(HasanaDbContext db) : IPasswordSignInCheck
{
    public async Task RequireOnAsync(CancellationToken cancellationToken)
    {
        if (await db.SignInProviders.AnyAsync(provider => provider.IsPasswordSignInOff, cancellationToken))
            throw new RefusedException(Refusal.PasswordSignInOff);
    }
}
