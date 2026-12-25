using System.Globalization;
using System.Security.Cryptography;
using Hasana.Application.Refusals;
using Hasana.Application.SignIn;
using Hasana.Domain.Extensions;
using Hasana.Infrastructure.Extensions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;

namespace Hasana.Infrastructure.Secrets;

internal sealed class PersonalStates(IDataProtectionProvider protection, ICurrentSession session, TimeProvider clock, ILogger<PersonalStates> logger) : IPersonalStates
{
    private const char SEPARATOR = '\n';
    private const int PART_COUNT = 3;

    public string Seal(StatePurpose purpose, string value)
    {
        string expiry = (clock.GetUtcNow() + purpose.Lifetime).ToString("O", CultureInfo.InvariantCulture);
        return protection.CreateProtector(purpose.Name).Protect(string.Join(SEPARATOR, session.RequirePersonId().ToInvariantString(), expiry, value));
    }

    public string Open(StatePurpose purpose, string state)
    {
        try
        {
            if (protection.CreateProtector(purpose.Name).Unprotect(state).Split(SEPARATOR, PART_COUNT) is [{ } person, { } expiry, { } value]
                && person.ParseInvariant<long>() == session.RequirePersonId()
                && DateTimeOffset.Parse(expiry, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind) > clock.GetUtcNow())
                return value;
        }
        catch (CryptographicException)
        {
            logger.LogWarning("A state that Hasana did not give came back for Purpose={Purpose}.", purpose.Name);
        }

        throw new RefusedException(purpose.Refusal);
    }
}
