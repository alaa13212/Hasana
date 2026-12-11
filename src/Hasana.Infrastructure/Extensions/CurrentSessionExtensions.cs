using Hasana.Application.SignIn;

namespace Hasana.Infrastructure.Extensions;

/// <summary>Helpers for the current session.</summary>
internal static class CurrentSessionExtensions
{
    /// <summary>The id of the person the session belongs to; throws when the browser has no live session.</summary>
    public static long RequirePersonId(this ICurrentSession session) =>
        session.PersonId ?? throw new InvalidOperationException("The request needs a signed-in person.");
}
