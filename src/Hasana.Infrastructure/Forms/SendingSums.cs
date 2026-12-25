using System.Security.Cryptography;
using System.Text.Json;
using Hasana.Application.Forms;
using Hasana.Application.Refusals;
using Hasana.Infrastructure.Database;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Hasana.Infrastructure.Forms;

internal sealed class SendingSums(HasanaDbContext db, IDataProtectionProvider protection, TimeProvider clock) : ISendingSums
{
    private const string PURPOSE = "Hasana.SendingSum";

    /// <summary>The format of <see cref="Sealed.Id" /> in a sum's salt.</summary>
    private const string SALT_FORMAT = "N";

    /// <summary>How long a sum can be answered.</summary>
    private static readonly TimeSpan LIFETIME = TimeSpan.FromMinutes(10);

    private IDataProtector Protector => protection.CreateProtector(PURPOSE);

    public SendingSum Set()
    {
        Sealed made = new(Guid.NewGuid(), RandomNumberGenerator.GetInt32(SendingSum.NUMBERS), clock.GetUtcNow() + LIFETIME);
        return SendingSum.From(made.Id.ToString(SALT_FORMAT), new SumAnswer(Protector.Protect(JsonSerializer.Serialize(made)), made.Number));
    }

    public async Task UseAsync(SumAnswer? answer, CancellationToken cancellationToken)
    {
        if (answer is null || Open(answer.Seal) is not { } made || made.Number != answer.Number || made.ExpiresAt <= clock.GetUtcNow())
            throw new RefusedException(Refusal.SendingNotChecked);

        int added = await db.Database.ExecuteSqlAsync($"INSERT INTO used_sums (id, expires_at) VALUES ({made.Id}, {made.ExpiresAt}) ON CONFLICT DO NOTHING", cancellationToken);
        if (added == 0)
            throw new RefusedException(Refusal.SendingNotChecked);
    }

    /// <summary>What <paramref name="seal" /> holds; null when Hasana did not make it.</summary>
    private Sealed? Open(string? seal)
    {
        try
        {
            return seal is null ? null : JsonSerializer.Deserialize<Sealed>(Protector.Unprotect(seal));
        }
        catch (Exception exception) when (exception is CryptographicException or JsonException)
        {
            return null;
        }
    }

    /// <summary>The sum behind a seal: its id, its answer and when it is too old to be answered.</summary>
    private sealed record Sealed(Guid Id, int Number, DateTimeOffset ExpiresAt);
}
