using Hasana.Application.Refusals;
using Hasana.Domain.Extensions;
using Hasana.Domain.SignIn;
using Hasana.Infrastructure.Database;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.SignIn;

internal sealed class PasswordAttempts(HasanaDbContext db, TimeProvider clock) : IPasswordAttempts
{
    public async Task TakeAsync(string email, CancellationToken cancellationToken)
    {
        DateTimeOffset now = clock.GetUtcNow();
        DateTimeOffset waitedSince = now - WrongPasswordCount.WAIT;
        int taken = await db.Database.ExecuteSqlAsync(
            $"""
             INSERT INTO wrong_password_counts AS held (email_hash, count, last_tried_at) VALUES ({TokenHashes.Of(email)}, 1, {now})
             ON CONFLICT (email_hash) DO UPDATE SET count = least(held.count + 1, {WrongPasswordCount.MAX_WITHOUT_WAIT}), last_tried_at = excluded.last_tried_at
             WHERE held.count < {WrongPasswordCount.MAX_WITHOUT_WAIT} OR held.last_tried_at <= {waitedSince}
             """,
            cancellationToken);
        if (taken == 0)
            throw new RefusedException(Refusal.TooManySignInAttempts);
    }

    public Task ForgetAsync(string email, CancellationToken cancellationToken)
    {
        string hash = TokenHashes.Of(email);
        return db.WrongPasswordCounts.Where(held => held.EmailHash == hash).ExecuteDeleteAsync(cancellationToken);
    }
}
